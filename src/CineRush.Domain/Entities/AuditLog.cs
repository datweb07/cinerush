using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class AuditLog : BaseEntity
{
    public Guid? ActorUserId { get; private set; }
    public string ActorEmail { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string EntityType { get; private set; } = string.Empty;
    public string? EntityId { get; private set; }
    public string Summary { get; private set; } = string.Empty;
    public string? MetadataJson { get; private set; }
    public string? IpAddress { get; private set; }

    private AuditLog() { }

    public AuditLog(
        Guid? actorUserId,
        string actorEmail,
        string action,
        string entityType,
        string? entityId,
        string summary,
        string? metadataJson = null,
        string? ipAddress = null)
    {
        if (string.IsNullOrWhiteSpace(action))
            throw new DomainException("AUDIT_ACTION_REQUIRED", "Audit action is required.");
        if (string.IsNullOrWhiteSpace(entityType))
            throw new DomainException("AUDIT_ENTITY_REQUIRED", "Audit entity type is required.");
        if (string.IsNullOrWhiteSpace(summary))
            throw new DomainException("AUDIT_SUMMARY_REQUIRED", "Audit summary is required.");

        ActorUserId = actorUserId;
        ActorEmail = string.IsNullOrWhiteSpace(actorEmail) ? "system" : actorEmail.Trim();
        Action = action.Trim();
        EntityType = entityType.Trim();
        EntityId = string.IsNullOrWhiteSpace(entityId) ? null : entityId.Trim();
        Summary = summary.Trim();
        MetadataJson = string.IsNullOrWhiteSpace(metadataJson) ? null : metadataJson.Trim();
        IpAddress = string.IsNullOrWhiteSpace(ipAddress) ? null : ipAddress.Trim();
    }
}
