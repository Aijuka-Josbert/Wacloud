
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Wacloud.Core.Entities;
using Wacloud.Models.ViewModels;

namespace Wacloud.Controllers;

[Authorize]
public class DashboardController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;

    public DashboardController(UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        var user = await _userManager.GetUserAsync(User);

        if (user is null || !user.IsActive)
            return Forbid();

        var roles = await _userManager.GetRolesAsync(user);

        var role = roles.FirstOrDefault() ?? "Customer";

        var description = role switch
        {
            "Admin" => "Manage users, system settings, tickets and audit records.",
            "Supervisor" => "Monitor support operations, assignments and SLA performance.",
            "Agent" => "Manage assigned tickets and record customer interactions.",
            "Customer" => "Create support tickets and track their progress.",
            _ => "Welcome to the WACLOUD support portal."
        };

        var model = new DashboardViewModel
        {
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            Role = role,
            WelcomeMessage = $"Welcome back, {user.FullName}!",
            Description = description
        };

        return View(model);
    }
}
