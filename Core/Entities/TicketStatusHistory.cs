
using Wacloud.Core.Enums;

namespace Wacloud.Core.Entities;

public class TicketStatusHistory
{
    public int Id { get; set; }

    public int TicketId { get; set; }

    public Ticket Ticket { get; set; } = null!;

    public TicketStatus? OldStatus { get; set; }

    public TicketStatus NewStatus { get; set; }

    public string ChangedById { get; set; } = string.Empty;

    public ApplicationUser ChangedBy { get; set; } = null!;

    public string? Reason { get; set; }

    public DateTime ChangedAtUtc { get; set; }
}
