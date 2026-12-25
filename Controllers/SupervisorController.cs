using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wacloud.Data;
using Wacloud.Models.ViewModels;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;

namespace Wacloud.Controllers;

[Authorize(Policy = "SupervisorOrAdmin")]
public class SupervisorController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public SupervisorController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(
        CancellationToken cancellationToken)
    {
        var tickets = await _db.Tickets
            .OrderByDescending(t => t.CreatedAtUtc)
            .Select(t => new SupervisorTicketListItemViewModel
            {
                Id = t.Id,
                TicketNumber = t.TicketNumber,
                Subject = t.Subject,
                CustomerName = t.Customer.FullName,
                AssignedAgentName = t.AssignedAgent != null
                    ? t.AssignedAgent.FullName
                    : null,
                Priority = t.Priority,
                Status = t.Status,
                CreatedAtUtc = t.CreatedAtUtc,
                ResponseDueAtUtc = t.ResponseDueAtUtc,
                ResolutionDueAtUtc = t.ResolutionDueAtUtc,
                IsResponseOverdue = t.IsResponseOverdue,
                IsResolutionOverdue = t.IsResolutionOverdue
            })
            .ToListAsync(cancellationToken);

        return View(tickets);
    }
    [HttpGet]
public async Task<IActionResult> Assign(
    int id,
    CancellationToken cancellationToken)
{
    var ticket = await _db.Tickets
        .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    if (ticket is null)
        return NotFound();

    var model = new AssignTicketViewModel
    {
        TicketId = ticket.Id,
        AssignedAgentId = ticket.AssignedAgentId
    };

    await PopulateAgentsAsync(model);

    return View(model);
}

[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> Assign(
    AssignTicketViewModel model,
    CancellationToken cancellationToken)
{
    var ticket = await _db.Tickets
        .FirstOrDefaultAsync(
            t => t.Id == model.TicketId,
            cancellationToken);

    if (ticket is null)
        return NotFound();

    if (ticket.Status == TicketStatus.Closed)
    {
        TempData["ErrorMessage"] =
            "Closed tickets cannot be reassigned.";

        return RedirectToAction(nameof(Index));
    }

    if (!ModelState.IsValid)
    {
        await PopulateAgentsAsync(model);
        return View(model);
    }

    var agents = await _userManager.GetUsersInRoleAsync(
        UserRole.Agent.ToString());

    var selectedAgent = string.IsNullOrWhiteSpace(model.AssignedAgentId)
        ? null
        : agents.FirstOrDefault(a =>
            a.Id == model.AssignedAgentId && a.IsActive);

    if (!string.IsNullOrWhiteSpace(model.AssignedAgentId) &&
        selectedAgent is null)
    {
        ModelState.AddModelError(
            nameof(model.AssignedAgentId),
            "Select a valid active agent.");

        await PopulateAgentsAsync(model);
        return View(model);
    }

    var oldAgent = ticket.AssignedAgentId is null
        ? null
        : await _userManager.FindByIdAsync(ticket.AssignedAgentId);

    // Avoid creating audit entries for unchanged assignments.
    if (ticket.AssignedAgentId == selectedAgent?.Id)
    {
        TempData["SuccessMessage"] = "No assignment changes were needed.";
        return RedirectToAction(nameof(Index));
    }

    var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);

    if (actorId is null)
        return Forbid();

    var actorRole = User.IsInRole(UserRole.Admin.ToString())
        ? UserRole.Admin.ToString()
        : UserRole.Supervisor.ToString();

    var oldValue = oldAgent?.FullName ?? "Unassigned";
    var newValue = selectedAgent?.FullName ?? "Unassigned";

    ticket.AssignedAgentId = selectedAgent?.Id;
    ticket.UpdatedAtUtc = DateTime.UtcNow;

    _db.AuditLogs.Add(new AuditLog
    {
        EntityType = "Ticket",
        EntityId = ticket.Id.ToString(),
        Action = selectedAgent is null
            ? "TicketUnassigned"
            : oldAgent is null
                ? "TicketAssigned"
                : "TicketReassigned",
        ActorId = actorId,
        ActorRole = actorRole,
        OldValue = oldValue,
        NewValue = newValue,
        CreatedAtUtc = DateTime.UtcNow
    });

    try
    {
        await _db.SaveChangesAsync(cancellationToken);

        TempData["SuccessMessage"] =
            $"Ticket {ticket.TicketNumber} assignment updated successfully.";
    }
    catch (DbUpdateConcurrencyException)
    {
        TempData["ErrorMessage"] =
            "This ticket was changed by another user. Refresh and try again.";
    }

    return RedirectToAction(nameof(Index));
}

private async Task PopulateAgentsAsync(AssignTicketViewModel model)
{
    var agents = await _userManager.GetUsersInRoleAsync(
        UserRole.Agent.ToString());

    model.AvailableAgents = agents
        .Where(a => a.IsActive)
        .OrderBy(a => a.FullName)
        .Select(a => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
        {
            Value = a.Id,
            Text = a.FullName
        })
        .ToList();

    model.AvailableAgents.Insert(
        0,
        new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
        {
            Value = "",
            Text = "-- Unassigned --"
        });
}
}