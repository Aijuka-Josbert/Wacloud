using Wacloud.Models.ViewModels;

namespace Wacloud.Models.ViewModels;

public class SupervisorDashboardViewModel
{
    public int TotalTickets { get; set; }
    public int UnassignedTickets { get; set; }
    public int ResponseBreaches { get; set; }
    public int ResolutionBreaches { get; set; }

    public string Filter { get; set; } = "All";

    public List<SupervisorTicketListItemViewModel> Tickets { get; set; } = new();
}