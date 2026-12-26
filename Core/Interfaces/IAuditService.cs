using Wacloud.Core.Models;

namespace Wacloud.Core.Interfaces;

public sealed class AuditLogItemDto
{
    public long Id { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string? PerformedByUserId { get; set; }
    public string PerformedByName { get; set; } = "System";
    public string PerformedByRole { get; set; } = string.Empty;
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public DateTime TimestampUtc { get; set; }
}

public interface IAuditService
{
    void StageAuditEntry(
        string entityType,
        string entityId,
        string action,
        string? actorId,
        string actorRole,
        string? oldValue,
        string? newValue,
        DateTime? timestampUtc = null);

    Task<PagedResult<AuditLogItemDto>> GetAuditLogsAsync(
        AuditLogFilterParams filter,
        CancellationToken cancellationToken = default);
}
