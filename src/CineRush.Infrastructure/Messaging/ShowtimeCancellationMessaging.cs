using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Notifications;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace CineRush.Infrastructure.Messaging;

public sealed class InProcessShowtimeCancellationChannel
{
    private readonly Channel<ShowtimeCancelledMessage> _channel = Channel.CreateBounded<ShowtimeCancelledMessage>(
        new BoundedChannelOptions(200)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public ChannelWriter<ShowtimeCancelledMessage> Writer => _channel.Writer;
    public ChannelReader<ShowtimeCancelledMessage> Reader => _channel.Reader;
}

public sealed class ShowtimeCancellationProcessor : IShowtimeCancellationProcessor
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IRealtimeSeatNotifier _realtimeNotifier;
    private readonly INotificationService _notificationService;
    private readonly ILogger<ShowtimeCancellationProcessor> _logger;

    public ShowtimeCancellationProcessor(
        CineRushDbContext db,
        IDateTimeProvider clock,
        IRealtimeSeatNotifier realtimeNotifier,
        INotificationService notificationService,
        ILogger<ShowtimeCancellationProcessor> logger)
    {
        _db = db;
        _clock = clock;
        _realtimeNotifier = realtimeNotifier;
        _notificationService = notificationService;
        _logger = logger;
    }

    public async Task<ShowtimeCancellationResult> ProcessAsync(
        ShowtimeCancelledMessage message,
        CancellationToken cancellationToken = default)
    {
        var alreadyProcessed = await _db.ProcessedMessages
            .AsNoTracking()
            .AnyAsync(p => p.MessageId == message.MessageId, cancellationToken);

        if (alreadyProcessed)
        {
            _logger.LogInformation("Skipping duplicate ShowtimeCancelled message {MessageId}", message.MessageId);
            return new ShowtimeCancellationResult(message.ShowtimeId, 0, 0m, 0, AlreadyProcessed: true);
        }

        var now = _clock.UtcNow;
        var showtime = await _db.Showtimes
            .Include(s => s.Movie)
            .Include(s => s.Auditorium).ThenInclude(a => a.Cinema)
            .FirstOrDefaultAsync(s => s.Id == message.ShowtimeId, cancellationToken);

        if (showtime is null)
            throw new DomainException("SHOWTIME_NOT_FOUND", "Không tìm thấy suất chiếu cần hủy.");

        if (showtime.Status != ShowtimeStatus.Cancelled)
        {
            showtime.Cancel(now);
        }

        var bookings = await _db.Bookings
            .Include(b => b.Payments)
            .Include(b => b.Tickets)
            .Include(b => b.ShowtimeSeats)
            .Where(b =>
                b.ShowtimeId == message.ShowtimeId &&
                (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Pending))
            .ToListAsync(cancellationToken);

        var alternativeShowtime = await _db.Showtimes
            .AsNoTracking()
            .Where(s =>
                s.MovieId == showtime.MovieId &&
                s.Id != showtime.Id &&
                s.Status == ShowtimeStatus.Scheduled &&
                s.StartsAt > now)
            .OrderBy(s => s.StartsAt)
            .FirstOrDefaultAsync(cancellationToken);

        var reasonText = string.IsNullOrWhiteSpace(message.Reason)
            ? "Rạp hủy suất chiếu vì lý do vận hành (hoàn 100%)."
            : message.Reason.Trim();

        var cancelledCount = 0;
        var totalRefunded = 0m;
        var notificationsToSend = new List<(Guid UserId, Guid BookingId, string BookingCode, decimal Refund)>();
        var releasedSeatIds = new List<Guid>();

        foreach (var booking in bookings)
        {
            var refundAmount = booking.Status == BookingStatus.Confirmed ? booking.TotalAmount : 0m;
            booking.CancelWithRefund(now, refundAmount, reasonText);

            foreach (var payment in booking.Payments.Where(p => p.Status == PaymentStatus.Succeeded))
            {
                payment.MarkRefunded(now);
            }

            foreach (var ticket in booking.Tickets.Where(t => t.Status == TicketStatus.Issued))
            {
                ticket.Cancel(now);
            }

            foreach (var seat in booking.ShowtimeSeats)
            {
                seat.ReleaseFromBooking(now);
                releasedSeatIds.Add(seat.Id);
            }

            cancelledCount++;
            totalRefunded += refundAmount;
            notificationsToSend.Add((booking.UserId, booking.Id, booking.BookingCode, refundAmount));
        }

        if (releasedSeatIds.Count > 0)
        {
            await _db.ActiveSeatHolds
                .Where(h => releasedSeatIds.Contains(h.ShowtimeSeatId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        _db.ProcessedMessages.Add(new ProcessedMessage(
            message.MessageId,
            nameof(ShowtimeCancellationProcessor),
            now));

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return new ShowtimeCancellationResult(message.ShowtimeId, 0, 0m, 0, AlreadyProcessed: true);
        }

        var altHint = alternativeShowtime is not null
            ? $" Suất thay thế gần nhất: {alternativeShowtime.StartsAt.ToOffset(TimeSpan.FromHours(7)):HH:mm dd/MM}."
            : string.Empty;

        var notifiedUsers = 0;
        foreach (var item in notificationsToSend)
        {
            try
            {
                var body = $"Suất chiếu \"{showtime.Movie.Title}\" ({showtime.StartsAt.ToOffset(TimeSpan.FromHours(7)):HH:mm dd/MM}) đã bị hủy ({reasonText}). " +
                           $"Đơn {item.BookingCode} được hoàn 100% ({item.Refund:N0} đ).{altHint}";

                await _notificationService.CreateAsync(
                    item.UserId,
                    "ShowtimeCancelled",
                    "Thông báo hủy suất chiếu & hoàn tiền 100%",
                    body,
                    alternativeShowtime is not null ? $"/Bookings/SelectSeats/{alternativeShowtime.Id}" : "/Bookings/MyBookings",
                    cancellationToken);

                await _realtimeNotifier.NotifyUserBookingAsync(
                    item.UserId,
                    new BookingRealtimeNotification(item.BookingId, item.BookingCode, "ShowtimeCancelled", body, now),
                    cancellationToken);

                notifiedUsers++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to notify user {UserId} for cancelled showtime {ShowtimeId}", item.UserId, message.ShowtimeId);
            }
        }

        _logger.LogInformation(
            "Bulk cancelled ShowtimeId={ShowtimeId}: {Count} bookings cancelled, TotalRefunded={Refund}, NotifiedUsers={Notified}",
            message.ShowtimeId, cancelledCount, totalRefunded, notifiedUsers);

        return new ShowtimeCancellationResult(message.ShowtimeId, cancelledCount, totalRefunded, notifiedUsers, AlreadyProcessed: false);
    }
}

public sealed class RabbitMqShowtimeCancelledPublisher : IShowtimeCancelledPublisher
{
    public const string QueueName = "cinerush.showtime.cancelled";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly RabbitMqOptions _options;
    private readonly InProcessShowtimeCancellationChannel _fallbackChannel;
    private readonly ILogger<RabbitMqShowtimeCancelledPublisher> _logger;

    public RabbitMqShowtimeCancelledPublisher(
        IOptions<RabbitMqOptions> options,
        InProcessShowtimeCancellationChannel fallbackChannel,
        ILogger<RabbitMqShowtimeCancelledPublisher> logger)
    {
        _options = options.Value;
        _fallbackChannel = fallbackChannel;
        _logger = logger;
    }

    public async Task PublishShowtimeCancelledAsync(ShowtimeCancelledMessage message, CancellationToken cancellationToken = default)
    {
        if (_options.IsRabbitMqEnabled)
        {
            try
            {
                var factory = new ConnectionFactory { Uri = new Uri(_options.ConnectionString) };
                await using var connection = await factory.CreateConnectionAsync(cancellationToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
                await channel.QueueDeclareAsync(QueueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);

                var payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message, JsonOptions));
                var props = new BasicProperties
                {
                    Persistent = true,
                    MessageId = message.MessageId.ToString("N"),
                    ContentType = "application/json"
                };

                await channel.BasicPublishAsync(string.Empty, QueueName, mandatory: false, basicProperties: props, body: payload, cancellationToken: cancellationToken);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "RabbitMQ publish failed for ShowtimeCancelled {ShowtimeId}; falling back to in-process channel.", message.ShowtimeId);
            }
        }

        await _fallbackChannel.Writer.WriteAsync(message, cancellationToken);
    }
}

public sealed class ShowtimeCancelledConsumerHostedService : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqOptions _options;
    private readonly InProcessShowtimeCancellationChannel _fallbackChannel;
    private readonly ILogger<ShowtimeCancelledConsumerHostedService> _logger;

    public ShowtimeCancelledConsumerHostedService(
        IServiceScopeFactory scopeFactory,
        IOptions<RabbitMqOptions> options,
        InProcessShowtimeCancellationChannel fallbackChannel,
        ILogger<ShowtimeCancelledConsumerHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _fallbackChannel = fallbackChannel;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tasks = new List<Task> { ConsumeInProcessAsync(stoppingToken) };
        if (_options.IsRabbitMqEnabled)
        {
            tasks.Add(ConsumeRabbitMqAsync(stoppingToken));
        }

        await Task.WhenAll(tasks);
    }

    private async Task ConsumeInProcessAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in _fallbackChannel.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var processor = scope.ServiceProvider.GetRequiredService<IShowtimeCancellationProcessor>();
                    await processor.ProcessAsync(message, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to process ShowtimeCancelled in-process message {MessageId}", message.MessageId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Clean shutdown
        }
    }

    private async Task ConsumeRabbitMqAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var factory = new ConnectionFactory
                {
                    Uri = new Uri(_options.ConnectionString),
                    AutomaticRecoveryEnabled = true,
                    TopologyRecoveryEnabled = true
                };

                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await channel.QueueDeclareAsync(RabbitMqShowtimeCancelledPublisher.QueueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    try
                    {
                        var json = Encoding.UTF8.GetString(ea.Body.Span);
                        var msg = JsonSerializer.Deserialize<ShowtimeCancelledMessage>(json, JsonOptions);
                        if (msg is not null)
                        {
                            using var scope = _scopeFactory.CreateScope();
                            var processor = scope.ServiceProvider.GetRequiredService<IShowtimeCancellationProcessor>();
                            await processor.ProcessAsync(msg, stoppingToken);
                        }
                        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error consuming ShowtimeCancelled RabbitMQ message.");
                        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, stoppingToken);
                    }
                };

                await channel.BasicConsumeAsync(RabbitMqShowtimeCancelledPublisher.QueueName, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "ShowtimeCancelled RabbitMQ consumer disconnected; retrying in 5s.");
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
                catch (OperationCanceledException) { return; }
            }
        }
    }
}
