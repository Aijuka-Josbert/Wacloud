using System.ComponentModel.DataAnnotations;
using Wacloud.Core.Enums;

namespace Wacloud.Controllers.Api;

public sealed class LoginTokenRequest
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public sealed class CreateTicketApiRequest
{
    [Required]
    [StringLength(200, MinimumLength = 5)]
    public string Subject { get; set; } = string.Empty;

    [Required]
    [StringLength(4000, MinimumLength = 10)]
    public string Description { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string Category { get; set; } = string.Empty;

    [Required]
    [EnumDataType(typeof(TicketPriority))]
    public TicketPriority Priority { get; set; } = TicketPriority.Medium;

    [StringLength(100)]
    public string? CustomerReference { get; set; }

    [Phone]
    [StringLength(30)]
    public string? CustomerPhone { get; set; }
}

public sealed class UpdateStatusApiRequest
{
    [Required]
    [EnumDataType(typeof(TicketStatus))]
    public TicketStatus NewStatus { get; set; }

    [Required]
    [StringLength(500, MinimumLength = 5)]
    public string Reason { get; set; } = string.Empty;
}

public sealed class EscalatePriorityApiRequest
{
    [Required]
    [EnumDataType(typeof(TicketPriority))]
    public TicketPriority NewPriority { get; set; }

    [Required]
    [StringLength(500, MinimumLength = 5)]
    public string Reason { get; set; } = string.Empty;
}

public sealed class AssignTicketApiRequest
{
    public string? AssignedAgentId { get; set; }
}

public sealed class TicketReasonApiRequest
{
    [Required]
    [StringLength(500, MinimumLength = 5)]
    public string Reason { get; set; } = string.Empty;
}

public sealed class CreateInteractionApiRequest
{
    [Required]
    [RegularExpression("^(Inbound Call|Outbound Callback|Email|Chat|Phone)$",
        ErrorMessage = "Channel must be Inbound Call, Outbound Callback, Email, Chat, or Phone.")]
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
