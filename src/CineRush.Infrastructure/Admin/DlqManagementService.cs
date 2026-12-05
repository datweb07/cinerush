using System.Text;
using CineRush.Application.Admin;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Infrastructure.Messaging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace CineRush.Infrastructure.Admin;

public sealed class DlqManagementService : IDlqManagementService
{
    private readonly RabbitMqOptions _options;
    private readonly IQueueMetricsTracker _queueMetrics;
    private readonly ILogger<DlqManagementService> _logger;

    public DlqManagementService(
        IOptions<RabbitMqOptions> options,
        IQueueMetricsTracker queueMetrics,
        ILogger<DlqManagementService> logger)
    {
        _options = options.Value;
        _queueMetrics = queueMetrics;
        _logger = logger;
    }

    public async Task<DlqSnapshotDto> PeekDlqAsync(int maxCount = 20, CancellationToken ct = default)
    {
        maxCount = Math.Clamp(maxCount, 1, 50);
        var snapshot = _queueMetrics.GetSnapshot();

        if (!_options.IsRabbitMqEnabled)
        {
            return new DlqSnapshotDto(false, snapshot.TransportMode, 0, Array.Empty<DlqMessageDto>());
        }

        try
        {
            var factory = new ConnectionFactory { Uri = new Uri(_options.ConnectionString) };
            await using var conn = await factory.CreateConnectionAsync(ct);
            await using var channel = await conn.CreateChannelAsync(cancellationToken: ct);

            var queueInfo = await channel.QueueDeclarePassiveAsync(RabbitMqTopology.DeadLetterQueueName, ct);
            var messages = new List<DlqMessageDto>();
            var deliveriesToRequeue = new List<ulong>();

            for (var i = 0; i < maxCount; i++)
            {
                var result = await channel.BasicGetAsync(RabbitMqTopology.DeadLetterQueueName, autoAck: false, ct);
                if (result is null)
                    break;

                deliveriesToRequeue.Add(result.DeliveryTag);
                var body = Encoding.UTF8.GetString(result.Body.ToArray());
                var preview = body.Length > 240 ? body[..240] + "…" : body;
                var retryCount = 0;
                if (result.BasicProperties.Headers is not null &&
                    result.BasicProperties.Headers.TryGetValue(RabbitMqTopology.RetryHeaderName, out var rawRetry) &&
                    rawRetry is not null)
                {
                    int.TryParse(rawRetry.ToString(), out retryCount);
                }

                DateTimeOffset? enqueuedAt = result.BasicProperties.Timestamp.UnixTime > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(result.BasicProperties.Timestamp.UnixTime)
                    : null;

                messages.Add(new DlqMessageDto(
                    result.BasicProperties.MessageId ?? result.DeliveryTag.ToString(),
                    result.RoutingKey,
                    retryCount,
                    preview,
                    enqueuedAt));
            }

            // Nack with requeue=true so peek is non-destructive
            foreach (var tag in deliveriesToRequeue)
            {
                await channel.BasicNackAsync(tag, multiple: false, requeue: true, ct);
            }

            return new DlqSnapshotDto(true, "RabbitMQ", (int)queueInfo.MessageCount, messages);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unable to peek RabbitMQ DLQ");
            return new DlqSnapshotDto(false, snapshot.TransportMode, (int)snapshot.DeadLetterQueueDepth, Array.Empty<DlqMessageDto>());
        }
    }

    public async Task<DlqReplayResultDto> ReplayDlqAsync(int maxCount = 20, CancellationToken ct = default)
    {
        maxCount = Math.Clamp(maxCount, 1, 100);
        if (!_options.IsRabbitMqEnabled)
        {
            return new DlqReplayResultDto(0, "Hệ thống đang chạy chế độ hàng đợi nội bộ (không có RabbitMQ DLQ để replay).");
        }

        try
        {
            var factory = new ConnectionFactory { Uri = new Uri(_options.ConnectionString) };
            await using var conn = await factory.CreateConnectionAsync(ct);
            await using var channel = await conn.CreateChannelAsync(cancellationToken: ct);

            var replayed = 0;
            for (var i = 0; i < maxCount; i++)
            {
                var result = await channel.BasicGetAsync(RabbitMqTopology.DeadLetterQueueName, autoAck: false, ct);
                if (result is null)
                    break;

                var props = new BasicProperties
                {
                    Persistent = true,
                    ContentType = result.BasicProperties.ContentType ?? "application/json",
                    MessageId = result.BasicProperties.MessageId ?? Guid.NewGuid().ToString("N"),
                    Headers = new Dictionary<string, object?> { [RabbitMqTopology.RetryHeaderName] = 0 }
                };

                await channel.BasicPublishAsync(
                    exchange: RabbitMqTopology.ExchangeName,
                    routingKey: RabbitMqTopology.MainRoutingKey,
                    mandatory: false,
                    basicProperties: props,
                    body: result.Body,
                    cancellationToken: ct);

                await channel.BasicAckAsync(result.DeliveryTag, multiple: false, ct);
                replayed++;
            }

            return new DlqReplayResultDto(replayed,
                replayed == 0 ? "Không có bản tin nào trong DLQ." : $"Đã đẩy lại {replayed} bản tin từ DLQ về hàng đợi chính.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to replay RabbitMQ DLQ");
            return new DlqReplayResultDto(0, $"Không thể kết nối RabbitMQ để replay DLQ: {ex.Message}");
        }
    }
}
