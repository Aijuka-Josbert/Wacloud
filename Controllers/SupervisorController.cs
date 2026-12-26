using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Core.Interfaces;
using Wacloud.Core.Models;
using Wacloud.Data;
using Wacloud.Models.ViewModels;

namespace Wacloud.Controllers;

[Authorize(Policy = "SupervisorOrAdmin")]
public class SupervisorController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ITicketService _ticketService;

    public SupervisorController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        ITicketService ticketService)
    {
        _db = db;
        _userManager = userManager;
        _ticketService = ticketService;
    }

    public async Task<IActionResult> Index(
        [FromQuery] TicketFilterParams filter,
        CancellationToken cancellationToken)
    {
        var paged = await _ticketService.GetAllTicketsAsync(filter, cancellationToken);
        var metrics = await _ticketService.GetDashboardMetricsAsync(
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
            UserRole.Supervisor.ToString(),
            cancellationToken);

        var agents = await GetAgentSelectListAsync(includeUnassignedOption: true);

        var model = new PagedTicketsViewModel
        {
            Tickets = paged,
            Filter = filter,
            Agents = agents,
            TotalCount = metrics.TotalTickets,
            UnassignedCount = metrics.UnassignedTickets,
            OverdueCount = metrics.OverdueTickets,
            ApproachingSlaCount = metrics.ApproachingSlaTickets
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _ticketService.GetTicketDetailsForManagementAsync(id, cancellationToken);
        if (!result.Succeeded || result.Data is null)
            return NotFound();

        return View(result.Data);
    }

    [HttpGet]
    public async Task<IActionResult> Assign(
        int id,
        CancellationToken cancellationToken)
    {
        var ticket = await _db.Tickets
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (ticket is null)
            return NotFound();

        var model = new AssignTicketViewModel
        {
            TicketId = ticket.Id,
            AssignedAgentId = ticket.AssignedAgentId,
            AvailableAgents = await GetAgentSelectListAsync(includeUnassignedOption: true)
        };

        ViewData["TicketNumber"] = ticket.TicketNumber;
        ViewData["TicketSubject"] = ticket.Subject;

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(
        AssignTicketViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            model.AvailableAgents = await GetAgentSelectListAsync(includeUnassignedOption: true);
            return View(model);
        }

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actorId))
            return Forbid();

        var actorRole = User.IsInRole(UserRole.Admin.ToString())
            ? UserRole.Admin.ToString()
            : UserRole.Supervisor.ToString();

        var result = await _ticketService.AssignTicketAsync(
            model.TicketId,
            actorId,
            actorRole,
            model.AssignedAgentId,
            cancellationToken);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EscalatePriority(
        EscalatePriorityViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Select a higher priority and provide a reason (min 5 characters).";
            return RedirectToAction(nameof(Details), new { id = model.TicketId });
        }

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actorId))
            return Forbid();

        var actorRole = User.IsInRole(UserRole.Admin.ToString())
            ? UserRole.Admin.ToString()
            : UserRole.Supervisor.ToString();

        var result = await _ticketService.EscalatePriorityAsync(
            model.TicketId,
            actorId,
            actorRole,
            model.NewPriority,
            model.Reason,
            cancellationToken);

        if (result.Succeeded)
            TempData["SuccessMessage"] = result.Message;
        else
            TempData["ErrorMessage"] = result.Message;

        return RedirectToAction(nameof(Details), new { id = model.TicketId });
    }

    private async Task<List<SelectListItem>> GetAgentSelectListAsync(bool includeUnassignedOption)
    {
        var agents = await _userManager.GetUsersInRoleAsync(UserRole.Agent.ToString());

        var items = agents
            .Where(a => a.IsActive)
            .OrderBy(a => a.FullName)
            .Select(a => new SelectListItem
            {
                Value = a.Id,
                Text = a.FullName
            })
            .ToList();

        if (includeUnassignedOption)
        {
            items.Insert(0, new SelectListItem
            {
                Value = "",
                Text = "-- Unassigned --"
            });
        }

        return items;
    }
}
