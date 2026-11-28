using System.Threading.Channels;
using CineRush.Application.Common.Interfaces;

namespace CineRush.Infrastructure.Messaging;

public sealed class QueueMetricsTracker : IQueueMetricsTracker
{
    private long _published;
    private long _processed;
    private long _retries;
    private long _deadLettered;
    private long _duplicateSkipped;
    private long _mainDepth;
    private long _dlqDepth;
    private volatile string _transportMode = "InProcessChannel";
    private int _brokerConnected;

    public void RecordPublished() => Interlocked.Increment(ref _published);
    public void RecordProcessed() => Interlocked.Increment(ref _processed);
    public void RecordRetry() => Interlocked.Increment(ref _retries);
    public void RecordDeadLettered() => Interlocked.Increment(ref _deadLettered);
    public void RecordDuplicateSkipped() => Interlocked.Increment(ref _duplicateSkipped);

    public void UpdateBrokerState(string mode, bool connected, long mainDepth, long dlqDepth)
    {
        _transportMode = mode;
        Volatile.Write(ref _brokerConnected, connected ? 1 : 0);
        Volatile.Write(ref _mainDepth, mainDepth);
        Volatile.Write(ref _dlqDepth, dlqDepth);
    }

    public QueueMetricsSnapshot GetSnapshot() => new(
        _transportMode,
        Volatile.Read(ref _brokerConnected) == 1,
        Volatile.Read(ref _mainDepth),
        Volatile.Read(ref _dlqDepth),
        Volatile.Read(ref _published),
        Volatile.Read(ref _processed),
        Volatile.Read(ref _retries),
        Volatile.Read(ref _deadLettered),
        Volatile.Read(ref _duplicateSkipped));
}

/// <summary>
/// In-process bounded Channel used automatically when RabbitMQ is not configured (dev) or temporarily unreachable.
/// </summary>
public sealed class InProcessBookingChannel
{
    private readonly Channel<BookingConfirmedMessage> _channel = Channel.CreateBounded<BookingConfirmedMessage>(
        new BoundedChannelOptions(1000)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public ChannelWriter<BookingConfirmedMessage> Writer => _channel.Writer;
    public ChannelReader<BookingConfirmedMessage> Reader => _channel.Reader;
}
