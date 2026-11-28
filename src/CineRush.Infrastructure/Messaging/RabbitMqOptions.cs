namespace CineRush.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";

    public string ConnectionString { get; set; } = string.Empty;
    public bool UseInProcessFallback { get; set; } = false;
    public int MaxRetries { get; set; } = 3;
    public int RetryBaseDelayMs { get; set; } = 300;
    public ushort PrefetchCount { get; set; } = 5;

    public bool IsRabbitMqEnabled => !UseInProcessFallback && !string.IsNullOrWhiteSpace(ConnectionString);
}

public static class RabbitMqTopology
{
    public const string ExchangeName = "cinerush.events";
    public const string DeadLetterExchangeName = "cinerush.dlx";
    public const string MainQueueName = "cinerush.booking.confirmed";
    public const string DeadLetterQueueName = "cinerush.booking.confirmed.dlq";
    public const string MainRoutingKey = "booking.confirmed";
    public const string DeadLetterRoutingKey = "booking.confirmed.dlq";
    public const string RetryHeaderName = "x-retry-count";
}
