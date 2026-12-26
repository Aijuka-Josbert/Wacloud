using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Wacloud.Core.Entities;
using Wacloud.Core.Interfaces;
using Wacloud.Models.ViewModels;

namespace Wacloud.Controllers;

[Authorize]
public class DashboardController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ITicketService _ticketService;

    public DashboardController(
        UserManager<ApplicationUser> userManager,
        ITicketService ticketService)
    {
        _userManager = userManager;
        _ticketService = ticketService;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null || !user.IsActive)
            return Forbid();

        var roles = await _userManager.GetRolesAsync(user);
        var role = roles.FirstOrDefault() ?? "Customer";

        var description = role switch
        {
            "Admin" => "Full governance over tickets, SLA compliance, user accounts, and immutable audit trails.",
            "Supervisor" => "Monitor call center operations, ticket assignments, escalations, and SLA health.",
            "Agent" => "Claim tickets from the live queue, log customer interactions, and resolve issues within SLA.",
            "Customer" => "Submit new support requests and track real-time ticket status history.",
            _ => "Welcome to the WACLOUD support portal."
        };

        var metrics = await _ticketService.GetDashboardMetricsAsync(
            user.Id,
            role,
            cancellationToken);

        var model = new DashboardViewModel
        {
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            Role = role,
            WelcomeMessage = $"Welcome back, {user.FullName}",
            Description = description,
            Metrics = metrics
        };

        return View(model);
    }
}
