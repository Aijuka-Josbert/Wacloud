
using System.ComponentModel.DataAnnotations;
using Wacloud.Core.Enums;

namespace Wacloud.Models.ViewModels;

public class CreateTicketViewModel
{
    [Required]
    [StringLength(200, MinimumLength = 5)]
    [Display(Name = "Subject")]
    public string Subject { get; set; } = string.Empty;

    [Required]
    [StringLength(4000, MinimumLength = 10)]
    [Display(Name = "Describe your issue")]
    public string Description { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    [Display(Name = "Category")]
    public string Category { get; set; } = string.Empty;

    [Required]
    [EnumDataType(typeof(TicketPriority))]
    [Display(Name = "Priority")]
    public TicketPriority Priority { get; set; }
        = TicketPriority.Medium;

    [StringLength(100)]
    [Display(Name = "Customer reference")]
    public string? CustomerReference { get; set; }

    [Phone]
    [StringLength(30)]
    [Display(Name = "Contact phone")]
    public string? CustomerPhone { get; set; }
}
