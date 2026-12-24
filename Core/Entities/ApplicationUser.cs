using Microsoft.AspNetCore.Identity;

namespace Wacloud.Core.Entities;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; }

    // Tickets submitted by this customer
    public ICollection<Ticket> CreatedTickets { get; set; }
        = new List<Ticket>();

    // Tickets currently assigned to this agent
    public ICollection<Ticket> AssignedTickets { get; set; }
        = new List<Ticket>();

        public ICollection<TicketInteraction> Interactions { get; set; }
    = new List<TicketInteraction>();

public ICollection<TicketStatusHistory> StatusChanges { get; set; }
    = new List<TicketStatusHistory>();
    
}