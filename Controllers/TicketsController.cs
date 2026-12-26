using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wacloud.Core.Interfaces;
using Wacloud.Core.Models;
using Wacloud.Models.ViewModels;

namespace Wacloud.Controllers;

[Authorize(Policy = "CustomerOnly")]
public class TicketsController : Controller
{
    private readonly ITicketService _ticketService;

    public TicketsController(ITicketService ticketService)
    {
        _ticketService = ticketService;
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

        var customerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(customerId))
            return Forbid();

        var result = await _ticketService.CreateTicketAsync(
            customerId,
            new CreateTicketInput
            {
                Subject = model.Subject,
                Description = model.Description,
                Category = model.Category,
                Priority = model.Priority,
                CustomerReference = model.CustomerReference,
                CustomerPhone = model.CustomerPhone
            },
            cancellationToken);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Could not create ticket.");
            return View(model);
        }

        TempData["SuccessMessage"] = result.Message;
        return RedirectToAction(nameof(MyTickets));
    }

    [HttpGet]
    public async Task<IActionResult> MyTickets(
        [FromQuery] TicketFilterParams filter,
        CancellationToken cancellationToken)
    {
        var customerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(customerId))
            return Forbid();

        var paged = await _ticketService.GetCustomerTicketsAsync(
            customerId,
            filter,
            cancellationToken);

        var model = new PagedTicketsViewModel
        {
            Tickets = paged,
            Filter = filter
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(
        int id,
        CancellationToken cancellationToken)
    {
        var customerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(customerId))
            return Forbid();

        var result = await _ticketService.GetCustomerTicketDetailsAsync(
            id,
            customerId,
            cancellationToken);

        if (!result.Succeeded || result.Data is null)
            return NotFound();

        return View(result.Data);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(
        int id,
        CancellationToken cancellationToken)
    {
        var customerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(customerId))
            return Forbid();

        var result = await _ticketService.DeleteTicketAsync(
            id,
            customerId,
            Wacloud.Core.Enums.UserRole.Customer.ToString(),
            cancellationToken);

        if (result.Succeeded)
            TempData["SuccessMessage"] = result.Message;
        else
            TempData["ErrorMessage"] = result.Message;

        return RedirectToAction(nameof(MyTickets));
    }
}
