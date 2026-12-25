namespace Wacloud.Models.ViewModels;

public class AgentTicketInteractionItemViewModel
{
    public string Channel { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public int? DurationMinutes { get; set; }
    public string AgentName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
}