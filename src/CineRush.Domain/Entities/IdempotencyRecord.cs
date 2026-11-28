namespace CineRush.Domain.Entities;

public class IdempotencyRecord
{
    public string Key { get; private set; } = string.Empty;
    public Guid? UserId { get; private set; }
    public string RequestHash { get; private set; } = string.Empty;
    public int ResponseStatus { get; private set; }
    public string ResponseBody { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    private IdempotencyRecord() { }

    public IdempotencyRecord(
        string key,
        Guid? userId,
        string requestHash,
        int responseStatus,
        string responseBody,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        Key = key;
        UserId = userId;
        RequestHash = requestHash;
        ResponseStatus = responseStatus;
        ResponseBody = responseBody;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public void Complete(int responseStatus, string responseBody)
    {
        ResponseStatus = responseStatus;
        ResponseBody = responseBody;
    }
}
