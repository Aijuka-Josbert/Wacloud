
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Enums;
using Wacloud.Data;
using System.Security.Claims;
using Wacloud.Core.Entities;
using Wacloud.Models.ViewModels;

namespace Wacloud.Controllers;

[Authorize(Policy = "AdminOnly")]
public class AdminController : Controller
{
    private readonly ApplicationDbContext _db;

    public AdminController(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> AuditLogs(
        CancellationToken cancellationToken)
    {
        var logs = await _db.AuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(200)
            .Select(a => new AuditLogViewModel
            {
                Id = a.Id,
                EntityType = a.EntityType,
                EntityId = a.EntityId,
                Action = a.Action,
                ActorRole = a.ActorRole,
                ActorId = a.ActorId,
                OldValue = a.OldValue,
                NewValue = a.NewValue,
                CreatedAtUtc = a.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);

        return View(logs);
    }


public async Task<IActionResult> Tickets(
    CancellationToken cancellationToken)
{
    var tickets = await _db.Tickets
        .AsNoTracking()
        .OrderByDescending(t => t.UpdatedAtUtc)
        .Select(t => new AdminTicketListItemViewModel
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
            UpdatedAtUtc = t.UpdatedAtUtc
        })
        .ToListAsync(cancellationToken);

    return View(tickets);
}


[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> CloseTicket(
    AdminTicketActionViewModel model,
    CancellationToken cancellationToken)
{
    if (!ModelState.IsValid)
    {
        TempData["Error"] = "Please provide a valid reason for closure.";
        return RedirectToAction(nameof(Tickets));
    }

    var ticket = await _db.Tickets
        .FirstOrDefaultAsync(t => t.Id == model.TicketId, cancellationToken);

    if (ticket == null)
        return NotFound();

    if (ticket.Status != TicketStatus.Resolved)
    {
        TempData["Error"] = "Only resolved tickets can be closed.";
        return RedirectToAction(nameof(Tickets));
    }

    var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);

    if (string.IsNullOrEmpty(adminId))
        return Forbid();

    var now = DateTime.UtcNow;

    ticket.Status = TicketStatus.Closed;
    ticket.UpdatedAtUtc = now;

    _db.TicketStatusHistories.Add(new TicketStatusHistory
    {
        TicketId = ticket.Id,
        OldStatus = TicketStatus.Resolved,
        NewStatus = TicketStatus.Closed,
        ChangedById = adminId,
        Reason = model.Reason.Trim(),
        ChangedAtUtc = now
    });

    _db.AuditLogs.Add(new AuditLog
    {
        EntityType = "Ticket",
        EntityId = ticket.Id.ToString(),
        Action = "TicketClosed",
        ActorId = adminId,
        ActorRole = UserRole.Admin.ToString(),
        OldValue = "Resolved",
        NewValue = $"Closed - {model.Reason.Trim()}",
        CreatedAtUtc = now
    });

    try
    {
        await _db.SaveChangesAsync(cancellationToken);
        TempData["Success"] = $"{ticket.TicketNumber} closed successfully.";
    }
    catch (DbUpdateConcurrencyException)
    {
        TempData["Error"] = "The ticket changed before closure. Refresh and try again.";
    }

    return RedirectToAction(nameof(Tickets));
}

[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> ReopenTicket(
    AdminTicketActionViewModel model,
    CancellationToken cancellationToken)
{
    if (!ModelState.IsValid)
    {
        TempData["Error"] = "Please provide a valid reason for reopening.";
        return RedirectToAction(nameof(Tickets));
    }

    var ticket = await _db.Tickets
        .FirstOrDefaultAsync(t => t.Id == model.TicketId, cancellationToken);

    if (ticket == null)
        return NotFound();

    if (ticket.Status != TicketStatus.Closed)
    {
        TempData["Error"] = "Only closed tickets can be reopened.";
        return RedirectToAction(nameof(Tickets));
    }

    var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);

    if (string.IsNullOrEmpty(adminId))
        return Forbid();

    var now = DateTime.UtcNow;

    ticket.Status = TicketStatus.InProgress;
    ticket.ResolvedAtUtc = null;
    ticket.UpdatedAtUtc = now;

    _db.TicketStatusHistories.Add(new TicketStatusHistory
    {
        TicketId = ticket.Id,
        OldStatus = TicketStatus.Closed,
        NewStatus = TicketStatus.InProgress,
        ChangedById = adminId,
        Reason = model.Reason.Trim(),
        ChangedAtUtc = now
    });

    _db.AuditLogs.Add(new AuditLog
    {
        EntityType = "Ticket",
        EntityId = ticket.Id.ToString(),
        Action = "TicketReopened",
        ActorId = adminId,
        ActorRole = UserRole.Admin.ToString(),
        OldValue = "Closed",
        NewValue = $"InProgress - {model.Reason.Trim()}",
        CreatedAtUtc = now
    });

    try
    {
        await _db.SaveChangesAsync(cancellationToken);
        TempData["Success"] = $"{ticket.TicketNumber} reopened successfully.";
    }
    catch (DbUpdateConcurrencyException)
    {
        TempData["Error"] = "The ticket changed before reopening. Refresh and try again.";
    }

    return RedirectToAction(nameof(Tickets));
}


}

public class AuditLogViewModel
{
    public long Id { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string ActorRole { get; set; } = string.Empty;
    public string? ActorId { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
