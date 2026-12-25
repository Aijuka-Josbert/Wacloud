using Wacloud.Core.Enums;

namespace Wacloud.Models.ViewModels;

public class SupervisorTicketListItemViewModel
{
    public int Id { get; set; }
    public string TicketNumber { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? AssignedAgentName { get; set; }
    public TicketPriority Priority { get; set; }
    public TicketStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ResponseDueAtUtc { get; set; }
    public DateTime ResolutionDueAtUtc { get; set; }
    public bool IsResponseOverdue { get; set; }
    public bool IsResolutionOverdue { get; set; }
}