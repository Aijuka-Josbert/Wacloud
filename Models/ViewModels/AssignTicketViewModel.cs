using System.ComponentModel.DataAnnotations;

namespace Wacloud.Models.ViewModels;

public class AssignTicketViewModel
{
    [Required]
    public int TicketId { get; set; }

    public string? AssignedAgentId { get; set; }

    public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>
        AvailableAgents { get; set; } = new();
}