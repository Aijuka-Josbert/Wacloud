using System.ComponentModel.DataAnnotations;
using Wacloud.Core.Enums;

namespace Wacloud.Models.ViewModels;

public class EscalatePriorityViewModel
{
    public int TicketId { get; set; }

    [Required]
    [EnumDataType(typeof(TicketPriority))]
    public TicketPriority NewPriority { get; set; }

    [Required]
    [StringLength(500, MinimumLength = 5)]
    public string Reason { get; set; } = string.Empty;
}
