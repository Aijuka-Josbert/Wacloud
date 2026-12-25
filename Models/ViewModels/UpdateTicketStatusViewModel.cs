using System.ComponentModel.DataAnnotations;
using Wacloud.Core.Enums;

namespace Wacloud.Models.ViewModels;

public class UpdateTicketStatusViewModel
{
    public int TicketId { get; set; }

    [Required]
    [EnumDataType(typeof(TicketStatus))]
    public TicketStatus NewStatus { get; set; }

    [Required]
    [StringLength(500, MinimumLength = 5)]
    public string Reason { get; set; } = string.Empty;
}