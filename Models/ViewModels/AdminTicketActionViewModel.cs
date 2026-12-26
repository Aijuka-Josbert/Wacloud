using System.ComponentModel.DataAnnotations;

namespace Wacloud.Models.ViewModels;

public class AdminTicketActionViewModel
{
    public int TicketId { get; set; }

    [Required(ErrorMessage = "A reason is required.")]
    [StringLength(500, MinimumLength = 5,
        ErrorMessage = "The reason must be between 5 and 500 characters.")]
    public string Reason { get; set; } = string.Empty;
}