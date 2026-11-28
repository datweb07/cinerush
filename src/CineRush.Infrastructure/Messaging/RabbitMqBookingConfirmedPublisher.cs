using System.Text;
using System.Text.Json;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace CineRush.Infrastructure.Messaging;

public interface IRabbitMqMessagePublisher
{
    Task PublishRawAsync(BookingConfirmedMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// Publishes BookingConfirmed events to RabbitMQ (durable exchange + persistent delivery).
/// Automatically falls back to the in-process Channel when RabbitMQ is unconfigured or unreachable.
/// </summary>
public sealed class RabbitMqBookingConfirmedPublisher : IBookingConfirmedPublisher, IRabbitMqMessagePublisher, IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly RabbitMqOptions _options;
    private readonly InProcessBookingChannel _fallbackChannel;
    private readonly IQueueMetricsTracker _metrics;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<RabbitMqBookingConfirmedPublisher> _logger;
    private readonly SemaphoreSlim _connLock = new(1, 1);

    private IConnection? _connection;
    private IChannel? _channel;
    private bool _topologyDeclared;

    public RabbitMqBookingConfirmedPublisher(
        IOptions<RabbitMqOptions> options,
        InProcessBookingChannel fallbackChannel,
        IQueueMetricsTracker metrics,
        IDateTimeProvider clock,
        ILogger<RabbitMqBookingConfirmedPublisher> logger)
    {
        _options = options.Value;
        _fallbackChannel = fallbackChannel;
        _metrics = metrics;
        _clock = clock;
        _logger = logger;
    }

    public Task PublishBookingConfirmedAsync(Guid bookingId, Guid userId, CancellationToken cancellationToken = default)
    {
        var message = new BookingConfirmedMessage(Guid.NewGuid(), bookingId, userId, _clock.UtcNow);
        return PublishRawAsync(message, cancellationToken);
    }

    public async Task PublishRawAsync(BookingConfirmedMessage message, CancellationToken cancellationToken = default)
    {
        if (!_options.IsRabbitMqEnabled)
        {
            await _fallbackChannel.Writer.WriteAsync(message, cancellationToken);
            _metrics.RecordPublished();
            return;
        }

        try
        {
            await EnsureConnectedAsync(cancellationToken);

            var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message, JsonOptions));
            var props = new BasicProperties
            {
                Persistent = true,
                DeliveryMode = DeliveryModes.Persistent,
                MessageId = message.MessageId.ToString(),
                ContentType = "application/json",
                Headers = new Dictionary<string, object?>
                {
                    [RabbitMqTopology.RetryHeaderName] = 0
                }
            };

            await _channel!.BasicPublishAsync(
                exchange: RabbitMqTopology.ExchangeName,
                routingKey: RabbitMqTopology.MainRoutingKey,
                mandatory: false,
                basicProperties: props,
                body: body,
                cancellationToken: cancellationToken);

            _metrics.RecordPublished();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "RabbitMQ publish failed for MessageId={MessageId}; routing to in-process Channel fallback.", message.MessageId);
            await _fallbackChannel.Writer.WriteAsync(message, cancellationToken);
            _metrics.RecordPublished();
        }
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true } && _channel is { IsOpen: true } && _topologyDeclared)
            return;

        await _connLock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is { IsOpen: true } && _channel is { IsOpen: true } && _topologyDeclared)
                return;

            var factory = new ConnectionFactory
            {
                Uri = new Uri(_options.ConnectionString),
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true
            };

            _connection = await factory.CreateConnectionAsync(cancellationToken);
            _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

            await DeclareTopologyAsync(_channel, cancellationToken);
            _topologyDeclared = true;
        }
        finally
        {
            _connLock.Release();
        }
    }

    public static async Task DeclareTopologyAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(RabbitMqTopology.ExchangeName, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(RabbitMqTopology.DeadLetterExchangeName, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(RabbitMqTopology.DeadLetterQueueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(RabbitMqTopology.DeadLetterQueueName, RabbitMqTopology.DeadLetterExchangeName, RabbitMqTopology.DeadLetterRoutingKey, cancellationToken: cancellationToken);

        var mainArgs = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = RabbitMqTopology.DeadLetterExchangeName,
            ["x-dead-letter-routing-key"] = RabbitMqTopology.DeadLetterRoutingKey
        };

        await channel.QueueDeclareAsync(RabbitMqTopology.MainQueueName, durable: true, exclusive: false, autoDelete: false, arguments: mainArgs, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(RabbitMqTopology.MainQueueName, RabbitMqTopology.ExchangeName, RabbitMqTopology.MainRoutingKey, cancellationToken: cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null) await _channel.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
        _connLock.Dispose();
    }
}
