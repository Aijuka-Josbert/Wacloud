using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wacloud.Core.Enums;
using Wacloud.Core.Interfaces;
using Wacloud.Core.Models;
using Wacloud.Models.ViewModels;

namespace Wacloud.Controllers;

[Authorize(Policy = "AgentOnly")]
public class AgentsController : Controller
{
    private readonly ITicketService _ticketService;
    private readonly ITicketWorkflowValidator _workflowValidator;

    public AgentsController(
        ITicketService ticketService,
        ITicketWorkflowValidator workflowValidator)
    {
        _ticketService = ticketService;
        _workflowValidator = workflowValidator;
    }

    [HttpGet]
    public async Task<IActionResult> Queue(
        [FromQuery] TicketFilterParams filter,
        CancellationToken cancellationToken)
    {
        var paged = await _ticketService.GetUnassignedQueueAsync(filter, cancellationToken);

        var model = new PagedTicketsViewModel
        {
            Tickets = paged,
            Filter = filter
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Claim(
        int id,
        CancellationToken cancellationToken)
    {
        var agentId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var result = await _ticketService.ClaimTicketAsync(id, agentId, cancellationToken);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.Message;
            return RedirectToAction(nameof(Queue));
        }

        TempData["SuccessMessage"] = result.Message;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> MyTickets(
        [FromQuery] TicketFilterParams filter,
        CancellationToken cancellationToken)
    {
        var agentId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var paged = await _ticketService.GetAgentTicketsAsync(agentId, filter, cancellationToken);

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
        var agentId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var result = await _ticketService.GetAgentTicketDetailsAsync(id, agentId, cancellationToken);
        if (result.Status == ServiceStatus.Forbidden)
            return Forbid();

        if (!result.Succeeded || result.Data is null)
            return NotFound();

        ViewData["AllowedTransitions"] = _workflowValidator.GetAllowedAgentTransitions(result.Data.Status);
        return View(result.Data);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(
        UpdateTicketStatusViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Please provide a valid status and reason (at least 5 characters).";
            return RedirectToAction(nameof(Details), new { id = model.TicketId });
        }

        var agentId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var result = await _ticketService.UpdateTicketStatusAsync(
            model.TicketId,
            agentId,
            UserRole.Agent.ToString(),
            model.NewStatus,
            model.Reason,
            cancellationToken);

        if (result.Succeeded)
            TempData["SuccessMessage"] = result.Message;
        else
            TempData["ErrorMessage"] = result.Message;

        return RedirectToAction(nameof(Details), new { id = model.TicketId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EscalatePriority(
        EscalatePriorityViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Please select a higher priority and provide a reason (at least 5 characters).";
            return RedirectToAction(nameof(Details), new { id = model.TicketId });
        }

        var agentId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var result = await _ticketService.EscalatePriorityAsync(
            model.TicketId,
            agentId,
            UserRole.Agent.ToString(),
            model.NewPriority,
            model.Reason,
            cancellationToken);

        if (result.Succeeded)
            TempData["SuccessMessage"] = result.Message;
        else
            TempData["ErrorMessage"] = result.Message;

        return RedirectToAction(nameof(Details), new { id = model.TicketId });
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
        if (string.IsNullOrWhiteSpace(agentId))
            return Forbid();

        var result = await _ticketService.LogInteractionAsync(
            model.TicketId,
            agentId,
            UserRole.Agent.ToString(),
            new LogInteractionInput
            {
                Channel = model.Channel,
                Notes = model.Notes,
                Outcome = model.Outcome,
                DurationMinutes = model.DurationMinutes
            },
            cancellationToken);

        if (result.Succeeded)
            TempData["SuccessMessage"] = result.Message;
        else
            TempData["ErrorMessage"] = result.Message;

        return RedirectToAction(nameof(Details), new { id = model.TicketId });
    }
}
