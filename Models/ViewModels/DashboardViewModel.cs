using Wacloud.Core.Interfaces;

namespace Wacloud.Models.ViewModels;

public class DashboardViewModel
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string WelcomeMessage { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DashboardMetricsDto Metrics { get; set; } = new();
}
