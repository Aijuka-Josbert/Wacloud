
using Wacloud.Core.Enums;

namespace Wacloud.Models.ViewModels;

public class CustomerTicketListItemViewModel
{
    public int Id { get; set; }

    public string TicketNumber { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public TicketPriority Priority { get; set; }

    public TicketStatus Status { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
