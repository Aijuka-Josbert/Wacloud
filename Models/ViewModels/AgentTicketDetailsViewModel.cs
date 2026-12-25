using Wacloud.Core.Enums;

namespace Wacloud.Models.ViewModels;

public class AgentTicketDetailsViewModel
{
    public int Id { get; set; }
    public string TicketNumber { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;

    public TicketPriority Priority { get; set; }
    public TicketStatus Status { get; set; }

    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string CustomerReference { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }
    public DateTime ResponseDueAtUtc { get; set; }
    public DateTime ResolutionDueAtUtc { get; set; }

    public List<AgentTicketHistoryItemViewModel> History { get; set; } = new();
    public List<AgentTicketInteractionItemViewModel> Interactions { get; set; } = new();
}

public class AgentTicketHistoryItemViewModel
{
    public TicketStatus? OldStatus { get; set; }
    public TicketStatus NewStatus { get; set; }
    public string ChangedBy { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public DateTime ChangedAtUtc { get; set; }
}