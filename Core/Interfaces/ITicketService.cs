using Wacloud.Core.Enums;
using Wacloud.Core.Models;

namespace Wacloud.Core.Interfaces;

public sealed class TicketSummaryDto
{
    public int Id { get; set; }
    public string TicketNumber { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public TicketPriority Priority { get; set; }
    public TicketStatus Status { get; set; }
    public string CustomerId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? AssignedAgentId { get; set; }
    public string? AssignedAgentName { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public DateTime ResponseDueAtUtc { get; set; }
    public DateTime ResolutionDueAtUtc { get; set; }
    public DateTime? FirstRespondedAtUtc { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
    public bool IsResponseOverdue { get; set; }
    public bool IsResolutionOverdue { get; set; }
    public bool IsOverdue { get; set; }
    public bool IsApproachingSla { get; set; }
}

public sealed class TicketStatusHistoryDto
{
    public int Id { get; set; }
    public TicketStatus? OldStatus { get; set; }
    public TicketStatus NewStatus { get; set; }
    public string ChangedByName { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public DateTime ChangedAtUtc { get; set; }
}

public sealed class TicketInteractionDto
{
    public int Id { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public int? DurationMinutes { get; set; }
    public string AgentName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class TicketDetailDto
{
    public int Id { get; set; }
    public string TicketNumber { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public TicketPriority Priority { get; set; }
    public TicketStatus Status { get; set; }
    public string CustomerId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string CustomerReference { get; set; } = string.Empty;
    public string? AssignedAgentId { get; set; }
    public string? AssignedAgentName { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public DateTime ResponseDueAtUtc { get; set; }
    public DateTime ResolutionDueAtUtc { get; set; }
    public DateTime? FirstRespondedAtUtc { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
    public bool IsResponseOverdue { get; set; }
    public bool IsResolutionOverdue { get; set; }
    public bool IsOverdue { get; set; }
    public bool IsApproachingSla { get; set; }
    public List<TicketStatusHistoryDto> History { get; set; } = new();
    public List<TicketInteractionDto> Interactions { get; set; } = new();
}

public sealed class CreateTicketInput
{
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public TicketPriority Priority { get; set; } = TicketPriority.Medium;
    public string? CustomerReference { get; set; }
    public string? CustomerPhone { get; set; }
}

public sealed class LogInteractionInput
{
    public string Channel { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public int? DurationMinutes { get; set; }
}

public sealed class DashboardMetricsDto
{
    public int TotalTickets { get; set; }
    public int OpenTickets { get; set; }
    public int InProgressTickets { get; set; }
    public int EscalatedTickets { get; set; }
    public int ResolvedTickets { get; set; }
    public int ClosedTickets { get; set; }
    public int UnassignedTickets { get; set; }
    public int OverdueTickets { get; set; }
    public int ApproachingSlaTickets { get; set; }
    public int RecentAuditCount { get; set; }
    public List<TicketSummaryDto> RecentTickets { get; set; } = new();
}

public interface ITicketService
{
    Task<ServiceResult<TicketDetailDto>> CreateTicketAsync(
        string customerId,
        CreateTicketInput input,
        CancellationToken cancellationToken = default);

    Task<PagedResult<TicketSummaryDto>> GetCustomerTicketsAsync(
        string customerId,
        TicketFilterParams filter,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TicketDetailDto>> GetCustomerTicketDetailsAsync(
        int ticketId,
        string customerId,
        CancellationToken cancellationToken = default);

    Task<PagedResult<TicketSummaryDto>> GetUnassignedQueueAsync(
        TicketFilterParams filter,
        CancellationToken cancellationToken = default);

    Task<PagedResult<TicketSummaryDto>> GetAgentTicketsAsync(
        string agentId,
        TicketFilterParams filter,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TicketDetailDto>> GetAgentTicketDetailsAsync(
        int ticketId,
        string agentId,
        CancellationToken cancellationToken = default);

    Task<PagedResult<TicketSummaryDto>> GetAllTicketsAsync(
        TicketFilterParams filter,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TicketDetailDto>> GetTicketDetailsForManagementAsync(
        int ticketId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TicketSummaryDto>> ClaimTicketAsync(
        int ticketId,
        string agentId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TicketSummaryDto>> UpdateTicketStatusAsync(
        int ticketId,
        string actorId,
        string actorRole,
        TicketStatus newStatus,
        string reason,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TicketSummaryDto>> EscalatePriorityAsync(
        int ticketId,
        string actorId,
        string actorRole,
        TicketPriority newPriority,
        string reason,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TicketInteractionDto>> LogInteractionAsync(
        int ticketId,
        string agentId,
        string actorRole,
        LogInteractionInput input,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TicketSummaryDto>> AssignTicketAsync(
        int ticketId,
        string actorId,
        string actorRole,
        string? targetAgentId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TicketSummaryDto>> CloseTicketAsync(
        int ticketId,
        string adminId,
        string reason,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TicketSummaryDto>> ReopenTicketAsync(
        int ticketId,
        string adminId,
        string reason,
        CancellationToken cancellationToken = default);

    Task<ServiceResult> DeleteTicketAsync(
        int ticketId,
        string actorId,
        string actorRole,
        CancellationToken cancellationToken = default);

    Task<DashboardMetricsDto> GetDashboardMetricsAsync(
        string userId,
        string role,
        CancellationToken cancellationToken = default);
}
