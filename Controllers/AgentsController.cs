using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Data;
using Wacloud.Models.ViewModels;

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
}