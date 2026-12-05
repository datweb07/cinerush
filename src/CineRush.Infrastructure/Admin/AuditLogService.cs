using CineRush.Application.Admin;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Admin;

public sealed class AuditLogService : IAuditLogService
{
    private readonly CineRushDbContext _db;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AuditLogService(CineRushDbContext db, IHttpContextAccessor httpContextAccessor)
    {
        _db = db;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task LogAsync(
        Guid? actorUserId,
        string actorEmail,
        string action,
        string entityType,
        string? entityId,
        string summary,
        string? metadataJson = null,
        CancellationToken cancellationToken = default)
    {
        var ip = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
        var log = new AuditLog(actorUserId, actorEmail, action, entityType, entityId, summary, metadataJson, ip);
        _db.AuditLogs.Add(log);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<AuditLogDto>> GetLogsAsync(
        string? entityType = null,
        string? search = null,
        int take = 100,
        CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 300);

        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            var normalized = entityType.Trim();
            query = query.Where(l => l.EntityType == normalized);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(l =>
                l.ActorEmail.ToLower().Contains(term) ||
                l.Action.ToLower().Contains(term) ||
                l.Summary.ToLower().Contains(term));
        }

        return await query
            .OrderByDescending(l => l.CreatedAt)
            .Take(take)
            .Select(l => new AuditLogDto(
                l.Id,
                l.ActorUserId,
                l.ActorEmail,
                l.Action,
                l.EntityType,
                l.EntityId,
                l.Summary,
                l.IpAddress,
                l.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}
