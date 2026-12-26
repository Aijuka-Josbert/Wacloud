using System.ComponentModel.DataAnnotations;

namespace Wacloud.Models.ViewModels;

public class CreateInteractionViewModel
{
    public int TicketId { get; set; }

    [Required]
    [RegularExpression("^(Inbound Call|Outbound Callback|Email|Chat|Phone)$",
        ErrorMessage = "Select a valid interaction channel.")]
    public string Channel { get; set; } = string.Empty;

    [Required]
    [StringLength(2000, MinimumLength = 5)]
    public string Notes { get; set; } = string.Empty;

    [Required]
    [StringLength(500, MinimumLength = 2)]
    public string Outcome { get; set; } = string.Empty;

    [Range(0, 1440)]
    public int? DurationMinutes { get; set; }
}
