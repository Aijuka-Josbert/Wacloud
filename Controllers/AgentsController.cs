using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Data;
using Wacloud.Models.ViewModels;
using System.Security.Claims;

namespace Wacloud.Controllers;

[Authorize(Policy = "AgentOnly")]
public class AgentsController : Controller
{
    private readonly ApplicationDbContext _db;

    public AgentsController(ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Queue(
        CancellationToken cancellationToken)
    {
        var tickets = await _db.Tickets
            .AsNoTracking()
            .Where(t =>
                t.Status == TicketStatus.Open &&
                t.AssignedAgentId == null)
            .OrderByDescending(t => t.Priority)
            .ThenBy(t => t.CreatedAtUtc)
            .Select(t => new AgentTicketQueueItemViewModel
            {
                Id = t.Id,
                TicketNumber = t.TicketNumber,
                Subject = t.Subject,
                Category = t.Category,
                Priority = t.Priority,
                CreatedAtUtc = t.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);

        return View(tickets);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Claim(
        int id,
        CancellationToken cancellationToken)
    {
        var agentId = User.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (ticket is null)
            return NotFound();

        if (ticket.Status != TicketStatus.Open ||
            ticket.AssignedAgentId is not null)
        {
            TempData["ErrorMessage"] =
                "This ticket is no longer available to claim.";

            return RedirectToAction(nameof(Queue));
        }

        var now = DateTime.UtcNow;

        ticket.AssignedAgentId = agentId;
        ticket.Status = TicketStatus.InProgress;
        ticket.UpdatedAtUtc = now;
        ticket.FirstRespondedAtUtc ??= now;

        _db.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            OldStatus = TicketStatus.Open,
            NewStatus = TicketStatus.InProgress,
            ChangedById = agentId,
            Reason = "Ticket claimed by an agent.",
            ChangedAtUtc = now
        });

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["ErrorMessage"] =
                "Another agent claimed this ticket first.";

            return RedirectToAction(nameof(Queue));
        }

        TempData["SuccessMessage"] =
            $"You successfully claimed ticket {ticket.TicketNumber}.";

        return RedirectToAction(nameof(Queue));
    }

    [HttpGet]
    public async Task<IActionResult> MyTickets(
    CancellationToken cancellationToken)
    {
        var agentId = User.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var tickets = await _db.Tickets
            .AsNoTracking()
            .Where(t => t.AssignedAgentId == agentId)
            .OrderByDescending(t => t.UpdatedAtUtc)
            .Select(t => new AgentTicketQueueItemViewModel
            {
                Id = t.Id,
                TicketNumber = t.TicketNumber,
                Subject = t.Subject,
                Category = t.Category,
                Priority = t.Priority,
                Status = t.Status,
                CreatedAtUtc = t.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);

        return View(tickets);
    }
    [HttpGet]
    public async Task<IActionResult> Details(
        int id,
        CancellationToken cancellationToken)
    {
        var agentId = User.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var ticket = await _db.Tickets
            .AsNoTracking()
            .Where(t => t.Id == id && t.AssignedAgentId == agentId) // Ensure that only the assigned agent can view the ticket
                                                                    // If Agent Two manually enters Agent One's ticket ID, they cannot access that ticket.
            .Select(t => new AgentTicketDetailsViewModel
            {
                Id = t.Id,
                TicketNumber = t.TicketNumber,
                Subject = t.Subject,
                Description = t.Description,
                Category = t.Category,

                Priority = t.Priority,
                Status = t.Status,

                CustomerName = t.Customer.FullName,
                CustomerEmail = t.Customer.Email ?? string.Empty,
                CustomerPhone = t.CustomerPhone,
                CustomerReference = t.CustomerReference,

                CreatedAtUtc = t.CreatedAtUtc,
                ResponseDueAtUtc = t.ResponseDueAtUtc,
                ResolutionDueAtUtc = t.ResolutionDueAtUtc,

                History = _db.TicketStatusHistories
        .Where(h => h.TicketId == t.Id)
        .OrderByDescending(h => h.ChangedAtUtc)
        .Select(h => new AgentTicketHistoryItemViewModel
        {
            OldStatus = h.OldStatus,
            NewStatus = h.NewStatus,
            ChangedBy = h.ChangedBy.FullName,
            Reason = h.Reason,
            ChangedAtUtc = h.ChangedAtUtc
        })
        .ToList(),
        Interactions = _db.TicketInteractions
    .Where(i => i.TicketId == t.Id)
    .OrderByDescending(i => i.CreatedAtUtc)
    .Select(i => new AgentTicketInteractionItemViewModel
    {
        Channel = i.Channel,
        Notes = i.Notes,
        Outcome = i.Outcome,
        DurationMinutes = i.DurationMinutes,
        AgentName = i.Agent.FullName,
        CreatedAtUtc = i.CreatedAtUtc
    })
    .ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (ticket is null)
            return NotFound();

        return View(ticket);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(
    UpdateTicketStatusViewModel model,
    CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Please provide a valid status and reason.";
            return RedirectToAction(nameof(Details), new { id = model.TicketId });
        }

        var agentId = User.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(
                t => t.Id == model.TicketId &&
                     t.AssignedAgentId == agentId,
                cancellationToken);

        if (ticket is null)
            return NotFound();

        var allowedTransition = ticket.Status switch
        {
            TicketStatus.InProgress =>
                model.NewStatus == TicketStatus.Pending ||
                model.NewStatus == TicketStatus.Resolved,

            TicketStatus.Pending =>
                model.NewStatus == TicketStatus.InProgress ||
                model.NewStatus == TicketStatus.Resolved,

            _ => false
        };

        if (!allowedTransition)
        {
            TempData["ErrorMessage"] =
                "This status transition is not permitted.";

            return RedirectToAction(nameof(Details), new { id = ticket.Id });
        }

        var now = DateTime.UtcNow;
        var oldStatus = ticket.Status;

        ticket.Status = model.NewStatus;
        ticket.UpdatedAtUtc = now;

        if (model.NewStatus == TicketStatus.Resolved)
            ticket.ResolvedAtUtc = now;

        _db.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            OldStatus = oldStatus,
            NewStatus = model.NewStatus,
            ChangedById = agentId,
            Reason = model.Reason.Trim(),
            ChangedAtUtc = now
        });

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["ErrorMessage"] =
                "This ticket was modified by another user. Refresh and try again.";

            return RedirectToAction(nameof(Details), new { id = ticket.Id });
        }

        TempData["SuccessMessage"] =
            $"Ticket status changed from {oldStatus} to {model.NewStatus}.";

        return RedirectToAction(nameof(Details), new { id = ticket.Id });
    }

    [HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> LogInteraction(
    CreateInteractionViewModel model,
    CancellationToken cancellationToken)
{
    if (!ModelState.IsValid)
    {
        TempData["ErrorMessage"] = "Please provide valid interaction details.";
        return RedirectToAction(nameof(Details), new { id = model.TicketId });
    }

    var agentId = User.FindFirstValue(ClaimTypes.NameIdentifier);

    if (agentId is null)
        return Forbid();

    var ticket = await _db.Tickets.FirstOrDefaultAsync(
        t => t.Id == model.TicketId &&
             t.AssignedAgentId == agentId &&
             t.Status != TicketStatus.Closed,
        cancellationToken);

    if (ticket is null)
        return NotFound();

    var interaction = new TicketInteraction
    {
        TicketId = ticket.Id,
        AgentId = agentId,
        Channel = model.Channel,
        Notes = model.Notes.Trim(),
        Outcome = model.Outcome.Trim(),
        DurationMinutes = model.DurationMinutes,
        CreatedAtUtc = DateTime.UtcNow
    };

    _db.TicketInteractions.Add(interaction);

    ticket.UpdatedAtUtc = DateTime.UtcNow;

    try
    {
        await _db.SaveChangesAsync(cancellationToken);
        TempData["SuccessMessage"] = "Interaction logged successfully.";
    }
    catch (DbUpdateConcurrencyException)
    {
        TempData["ErrorMessage"] =
            "The ticket changed while you were logging this interaction. Please try again.";
    }

    return RedirectToAction(nameof(Details), new { id = ticket.Id });
}
}