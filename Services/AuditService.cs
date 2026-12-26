using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Interfaces;
using Wacloud.Core.Models;
using Wacloud.Data;

namespace Wacloud.Services;

public partial class AuditService : IAuditService
{
    private readonly ApplicationDbContext _db;

    public AuditService(ApplicationDbContext db)
    {
        _db = db;
    }

    public void StageAuditEntry(
        string entityType,
        string entityId,
        string action,
        string? actorId,
        string actorRole,
        string? oldValue,
        string? newValue,
        DateTime? timestampUtc = null)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            EntityType = entityType.Trim(),
            EntityId = entityId.Trim(),
            Action = action.Trim(),
            ActorId = actorId,
            ActorRole = string.IsNullOrWhiteSpace(actorRole) ? "System" : actorRole.Trim(),
            OldValue = SanitizeAuditValue(oldValue),
            NewValue = SanitizeAuditValue(newValue),
            CreatedAtUtc = timestampUtc ?? DateTime.UtcNow
        });
    }

    public async Task<PagedResult<AuditLogItemDto>> GetAuditLogsAsync(
        AuditLogFilterParams filter,
        CancellationToken cancellationToken = default)
    {
        filter.Normalize();

        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.EntityType))
        {
            var entityType = filter.EntityType.Trim();
            query = query.Where(a => a.EntityType == entityType);
        }

        if (!string.IsNullOrWhiteSpace(filter.Action))
        {
            var action = filter.Action.Trim();
            query = query.Where(a => a.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(filter.ActorRole))
        {
            var role = filter.ActorRole.Trim();
            query = query.Where(a => a.ActorRole == role);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(a =>
                a.EntityId.Contains(search) ||
                a.Action.Contains(search) ||
                (a.OldValue != null && a.OldValue.Contains(search)) ||
                (a.NewValue != null && a.NewValue.Contains(search)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenByDescending(a => a.Id)
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync(cancellationToken);

        var actorIds = rows
            .Where(r => !string.IsNullOrWhiteSpace(r.ActorId))
            .Select(r => r.ActorId!)
            .Distinct()
            .ToList();

        var actorMap = actorIds.Count == 0
            ? new Dictionary<string, string>()
            : await _db.Users
                .AsNoTracking()
                .Where(u => actorIds.Contains(u.Id))
                .ToDictionaryAsync(
                    u => u.Id,
                    u => $"{u.FullName} ({u.Email})",
                    cancellationToken);

        var items = rows.Select(a => new AuditLogItemDto
        {
            Id = a.Id,
            EntityType = a.EntityType,
            EntityId = a.EntityId,
            Action = a.Action,
            PerformedByUserId = a.ActorId,
            PerformedByName = a.ActorId is not null && actorMap.TryGetValue(a.ActorId, out var name)
                ? name
                : "System",
            PerformedByRole = a.ActorRole,
            OldValue = a.OldValue,
            NewValue = a.NewValue,
            TimestampUtc = a.CreatedAtUtc
        }).ToList();

        return new PagedResult<AuditLogItemDto>
        {
            Items = items,
            Page = filter.Page,
            PageSize = filter.PageSize,
            TotalCount = totalCount
        };
    }

    private static string? SanitizeAuditValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value;

        var sanitized = SensitiveFieldRegex().Replace(value.Trim(), "$1=[REDACTED]");
        return sanitized.Length > 1000 ? sanitized[..1000] : sanitized;
    }

    [GeneratedRegex(@"(?i)(password|token|secret|apikey|api_key|authorization|bearer|credential)\s*[:=]\s*[^\s,;]+", RegexOptions.Compiled)]
    private static partial Regex SensitiveFieldRegex();
}
