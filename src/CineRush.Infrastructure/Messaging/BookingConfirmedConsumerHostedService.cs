using System.Text;
using System.Text.Json;
using CineRush.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace CineRush.Infrastructure.Messaging;

/// <summary>
/// In-process BackgroundService consumer (required on Render Free where standalone worker services are paid).
/// Runs both the RabbitMQ durable consumer (with exponential retry + DLQ + cold-start recovery)
/// and the in-process Channel fallback consumer.
/// </summary>
public sealed class BookingConfirmedConsumerHostedService : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqOptions _options;
    private readonly InProcessBookingChannel _fallbackChannel;
    private readonly IQueueMetricsTracker _metrics;
    private readonly ILogger<BookingConfirmedConsumerHostedService> _logger;

    public BookingConfirmedConsumerHostedService(
        IServiceScopeFactory scopeFactory,
        IOptions<RabbitMqOptions> options,
        InProcessBookingChannel fallbackChannel,
        IQueueMetricsTracker metrics,
        ILogger<BookingConfirmedConsumerHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _fallbackChannel = fallbackChannel;
        _metrics = metrics;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tasks = new List<Task>
        {
            ConsumeInProcessChannelAsync(stoppingToken)
        };

        if (_options.IsRabbitMqEnabled)
        {
            tasks.Add(ConsumeRabbitMqWithRecoveryAsync(stoppingToken));
        }
        else
        {
            _metrics.UpdateBrokerState("InProcessChannel", connected: true, mainDepth: 0, dlqDepth: 0);
            _logger.LogInformation("RabbitMQ connection string not set; running in-process Channel consumer mode.");
        }

        await Task.WhenAll(tasks);
    }

    private async Task ConsumeInProcessChannelAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in _fallbackChannel.Reader.ReadAllAsync(stoppingToken))
        {
            var attempt = 0;
            while (attempt <= _options.MaxRetries && !stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var processor = scope.ServiceProvider.GetRequiredService<IBookingPostConfirmationProcessor>();
                    var processed = await processor.ProcessAsync(message, stoppingToken);
                    if (processed)
                    {
                        _metrics.RecordProcessed();
                    }
                    break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (attempt < _options.MaxRetries)
                    {
                        attempt++;
                        _metrics.RecordRetry();
                        var delayMs = Math.Min(5000, _options.RetryBaseDelayMs * (1 << (attempt - 1)));
                        _logger.LogWarning(ex, "In-process consumer failed for MessageId={MessageId}; retrying ({Attempt}/{Max}) in {Delay}ms.",
                            message.MessageId, attempt, _options.MaxRetries, delayMs);
                        await Task.Delay(delayMs, stoppingToken);
                    }
                    else
                    {
                        _metrics.RecordDeadLettered();
                        _logger.LogError(ex, "In-process consumer exhausted retries for MessageId={MessageId}; dropping to error log.", message.MessageId);
                        break;
                    }
                }
            }
        }
    }

    private async Task ConsumeRabbitMqWithRecoveryAsync(CancellationToken stoppingToken)
    {
        // Brief startup pause so migrations finish cleanly before consuming messages
        try { await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken); }
        catch (OperationCanceledException) { return; }

        var reconnectAttempt = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            IConnection? connection = null;
            IChannel? channel = null;

            try
            {
                var factory = new ConnectionFactory
                {
                    Uri = new Uri(_options.ConnectionString),
                    AutomaticRecoveryEnabled = true,
                    TopologyRecoveryEnabled = true
                };

                connection = await factory.CreateConnectionAsync(stoppingToken);
                channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                await RabbitMqBookingConfirmedPublisher.DeclareTopologyAsync(channel, stoppingToken);
                await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: _options.PrefetchCount, global: false, cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    await HandleRabbitMqDeliveryAsync(channel, ea, stoppingToken);
                };

                await channel.BasicConsumeAsync(
                    queue: RabbitMqTopology.MainQueueName,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                reconnectAttempt = 0;
                _logger.LogInformation("RabbitMQ consumer attached to queue '{Queue}' (MaxRetries={MaxRetries}).",
                    RabbitMqTopology.MainQueueName, _options.MaxRetries);

                // Poll queue depths periodically while connected for System/Performance dashboard & Prometheus
                await using var metricsChannel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
                do
                {
                    if (!connection.IsOpen || !channel.IsOpen)
                        break;

                    var mainInfo = await metricsChannel.QueueDeclarePassiveAsync(RabbitMqTopology.MainQueueName, stoppingToken);
                    var dlqInfo = await metricsChannel.QueueDeclarePassiveAsync(RabbitMqTopology.DeadLetterQueueName, stoppingToken);
                    _metrics.UpdateBrokerState("RabbitMQ", connected: true, mainInfo.MessageCount, dlqInfo.MessageCount);
                } while (await timer.WaitForNextTickAsync(stoppingToken));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                reconnectAttempt++;
                var backoffSec = Math.Min(5, reconnectAttempt);
                _metrics.UpdateBrokerState("RabbitMQ", connected: false, mainDepth: 0, dlqDepth: 0);
                _logger.LogWarning(ex, "RabbitMQ consumer disconnected or broker unavailable; retrying in {Backoff}s...", backoffSec);
                try { await Task.Delay(TimeSpan.FromSeconds(backoffSec), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
            finally
            {
                if (channel is not null) await channel.DisposeAsync();
                if (connection is not null) await connection.DisposeAsync();
            }
        }
    }

    private async Task HandleRabbitMqDeliveryAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        // Copy body buffer before any async delay to avoid pooled memory reuse in RabbitMQ.Client v7
        var bodyCopy = ea.Body.ToArray();
        var rawJson = Encoding.UTF8.GetString(bodyCopy);
        BookingConfirmedMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<BookingConfirmedMessage>(rawJson, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Poison JSON payload received; routing directly to DLQ.");
            _metrics.RecordDeadLettered();
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            return;
        }

        if (message is null)
        {
            _metrics.RecordDeadLettered();
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            return;
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var processor = scope.ServiceProvider.GetRequiredService<IBookingPostConfirmationProcessor>();
            var processed = await processor.ProcessAsync(message, stoppingToken);
            if (processed)
            {
                _metrics.RecordProcessed();
            }

            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful host shutdown: leave message unacked so RabbitMQ redelivers after restart
        }
        catch (Exception ex)
        {
            var retryCount = ReadRetryCount(ea.BasicProperties?.Headers);
            if (retryCount < _options.MaxRetries)
            {
                var nextRetry = retryCount + 1;
                _metrics.RecordRetry();
                var delayMs = Math.Min(5000, _options.RetryBaseDelayMs * (1 << retryCount));
                _logger.LogWarning(ex, "Consumer error for MessageId={MessageId}; retrying ({Attempt}/{Max}) after {Delay}ms.",
                    message.MessageId, nextRetry, _options.MaxRetries, delayMs);

                await Task.Delay(delayMs, stoppingToken);

                var retryProps = new BasicProperties
                {
                    Persistent = true,
                    DeliveryMode = DeliveryModes.Persistent,
                    MessageId = message.MessageId.ToString(),
                    ContentType = "application/json",
                    Headers = new Dictionary<string, object?>
                    {
                        [RabbitMqTopology.RetryHeaderName] = nextRetry
                    }
                };

                await channel.BasicPublishAsync(
                    exchange: RabbitMqTopology.ExchangeName,
                    routingKey: RabbitMqTopology.MainRoutingKey,
                    mandatory: false,
                    basicProperties: retryProps,
                    body: bodyCopy,
                    cancellationToken: stoppingToken);

                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            }
            else
            {
                _metrics.RecordDeadLettered();
                _logger.LogError(ex, "MessageId={MessageId} exhausted {MaxRetries} retries; NACKing to DLQ '{Dlq}'.",
                    message.MessageId, _options.MaxRetries, RabbitMqTopology.DeadLetterQueueName);

                // requeue=false triggers RabbitMQ x-dead-letter-exchange -> DLQ
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            }
        }
    }

    private static int ReadRetryCount(IDictionary<string, object?>? headers)
    {
        if (headers is null || !headers.TryGetValue(RabbitMqTopology.RetryHeaderName, out var raw) || raw is null)
            return 0;

        return raw switch
        {
            int i => i,
            long l => (int)l,
            byte b => b,
            byte[] bytes when int.TryParse(Encoding.UTF8.GetString(bytes), out var parsed) => parsed,
            _ => 0
        };
    }
}
