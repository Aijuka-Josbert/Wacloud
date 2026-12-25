
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Data;
using Wacloud.Models.ViewModels;
using Wacloud.Services;

namespace Wacloud.Controllers;

[Authorize(Policy = "CustomerOnly")]
public class TicketsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly TicketNumberGenerator _ticketNumberGenerator;
    private readonly SlaCalculator _slaCalculator;

    public TicketsController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        TicketNumberGenerator ticketNumberGenerator,
        SlaCalculator slaCalculator)
    {
        _db = db;
        _userManager = userManager;
        _ticketNumberGenerator = ticketNumberGenerator;
        _slaCalculator = slaCalculator;
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new CreateTicketViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        CreateTicketViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View(model);

        var customer = await _userManager.GetUserAsync(User);

        if (customer is null || !customer.IsActive)
            return Forbid();

        var now = DateTime.UtcNow;

        var (responseDueAtUtc, resolutionDueAtUtc) =
            _slaCalculator.Calculate(model.Priority, now);

        var ticket = new Ticket
        {
            TicketNumber = await _ticketNumberGenerator.GenerateAsync(
                cancellationToken),

            Subject = model.Subject.Trim(),
            Description = model.Description.Trim(),
            Category = model.Category.Trim(),
            CustomerReference = model.CustomerReference?.Trim() ?? string.Empty,
            CustomerPhone = model.CustomerPhone?.Trim() ?? string.Empty,

            Priority = model.Priority,
            Status = TicketStatus.Open,

            CustomerId = customer.Id,

            ResponseDueAtUtc = responseDueAtUtc,
            ResolutionDueAtUtc = resolutionDueAtUtc,

            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var history = new TicketStatusHistory
        {
            Ticket = ticket,
            OldStatus = null,
            NewStatus = TicketStatus.Open,
            ChangedById = customer.Id,
            Reason = "Ticket created by customer.",
            ChangedAtUtc = now
        };

        await using var transaction =
            await _db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            await _db.Tickets.AddAsync(ticket, cancellationToken);
            await _db.TicketStatusHistories.AddAsync(
                history, cancellationToken);

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);

            ModelState.AddModelError(
                string.Empty,
                "We could not create your ticket. Please try again.");

            return View(model);
        }

        TempData["SuccessMessage"] =
            $"Ticket {ticket.TicketNumber} was created successfully.";

        return RedirectToAction(nameof(MyTickets));
    }

    [HttpGet]
    public async Task<IActionResult> MyTickets(
        CancellationToken cancellationToken)
    {
        var customer = await _userManager.GetUserAsync(User);

        if (customer is null || !customer.IsActive)
            return Forbid();

        var tickets = await _db.Tickets
            .AsNoTracking()
            .Where(t => t.CustomerId == customer.Id)
            .OrderByDescending(t => t.CreatedAtUtc)
            .Select(t => new CustomerTicketListItemViewModel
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
}
