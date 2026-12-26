using Microsoft.AspNetCore.Mvc.Rendering;
using Wacloud.Core.Interfaces;
using Wacloud.Core.Models;

namespace Wacloud.Models.ViewModels;

public class PagedTicketsViewModel
{
    public PagedResult<TicketSummaryDto> Tickets { get; set; } = new();
    public TicketFilterParams Filter { get; set; } = new();
    public List<SelectListItem> Agents { get; set; } = new();
    public List<string> Categories { get; set; } = new()
    {
        "Billing",
        "Technical",
        "General Inquiry",
        "Account Access",
        "Payments",
        "Account Management"
    };

    public int TotalCount { get; set; }
    public int UnassignedCount { get; set; }
    public int OverdueCount { get; set; }
    public int ApproachingSlaCount { get; set; }
}
