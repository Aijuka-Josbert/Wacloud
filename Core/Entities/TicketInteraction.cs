namespace Wacloud.Core.Entities;

public class TicketInteraction
{
    public int Id { get; set; }

    public int TicketId { get; set; }

    public Ticket Ticket { get; set; } = null!;

    public string AgentId { get; set; } = string.Empty;

    public ApplicationUser Agent { get; set; } = null!;

    public string Channel { get; set; } = string.Empty;

    public string Notes { get; set; } = string.Empty;

    public int? DurationMinutes { get; set; }

    public string Outcome { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }
}