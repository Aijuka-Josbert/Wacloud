using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wacloud.Core.Enums;
using Wacloud.Core.Interfaces;
using Wacloud.Core.Models;

namespace Wacloud.Controllers.Api;

[Route("api/tickets")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = $"{JwtBearerDefaults.AuthenticationScheme},Identity.Application")]
public class TicketsApiController : ApiControllerBase
{
    private const string ApiAuthSchemes = $"{JwtBearerDefaults.AuthenticationScheme},Identity.Application";
    private readonly ITicketService _ticketService;

    public TicketsApiController(ITicketService ticketService)
    {
        _ticketService = ticketService;
    }

    /// <summary>
    /// Returns paginated and filtered tickets scoped to the caller's role.
    /// Agents may pass scope=queue to view unassigned open tickets.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetTickets(
        [FromQuery] TicketFilterParams filter,
        [FromQuery] string? scope = null,
        CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();

        if (User.IsInRole(UserRole.Admin.ToString()) || User.IsInRole(UserRole.Supervisor.ToString()))
        {
            var all = await _ticketService.GetAllTicketsAsync(filter, cancellationToken);
            return Ok(all);
        }

        if (User.IsInRole(UserRole.Agent.ToString()))
        {
            var agentResult = string.Equals(scope, "queue", StringComparison.OrdinalIgnoreCase)
                ? await _ticketService.GetUnassignedQueueAsync(filter, cancellationToken)
                : await _ticketService.GetAgentTicketsAsync(userId, filter, cancellationToken);

            return Ok(agentResult);
        }

        var customerTickets = await _ticketService.GetCustomerTicketsAsync(userId, filter, cancellationToken);
        return Ok(customerTickets);
    }

    /// <summary>
    /// Returns detailed ticket information including status history (and call logs for staff).
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTicketById(int id, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();

        if (User.IsInRole(UserRole.Admin.ToString()) || User.IsInRole(UserRole.Supervisor.ToString()))
        {
            return FromResult(await _ticketService.GetTicketDetailsForManagementAsync(id, cancellationToken));
        }

        if (User.IsInRole(UserRole.Agent.ToString()))
        {
            return FromResult(await _ticketService.GetAgentTicketDetailsAsync(id, userId, cancellationToken));
        }

        return FromResult(await _ticketService.GetCustomerTicketDetailsAsync(id, userId, cancellationToken));
    }

    /// <summary>
    /// Creates a new support ticket (Customer role).
    /// </summary>
    [HttpPost]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes, Policy = "CustomerOnly")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateTicket(
        [FromBody] CreateTicketApiRequest request,
        CancellationToken cancellationToken)
    {
        var customerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(customerId))
            return Unauthorized();

        var result = await _ticketService.CreateTicketAsync(
            customerId,
            new CreateTicketInput
            {
                Subject = request.Subject,
                Description = request.Description,
                Category = request.Category,
                Priority = request.Priority,
                CustomerReference = request.CustomerReference,
                CustomerPhone = request.CustomerPhone
            },
            cancellationToken);

        return FromResult(result, nameof(GetTicketById), new { id = result.Data?.Id });
    }

    /// <summary>
    /// Claims an unassigned Open ticket from the queue (Agent role).
    /// </summary>
    [HttpPost("{id:int}/claim")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes, Policy = "AgentOnly")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ClaimTicket(int id, CancellationToken cancellationToken)
    {
        var agentId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var result = await _ticketService.ClaimTicketAsync(id, agentId, cancellationToken);
        return FromResult(result);
    }

    /// <summary>
    /// Updates ticket status following enforced server-side workflow transitions (Agent role).
    /// </summary>
    [HttpPatch("{id:int}/status")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes, Policy = "AgentOnly")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateStatus(
        int id,
        [FromBody] UpdateStatusApiRequest request,
        CancellationToken cancellationToken)
    {
        var agentId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var result = await _ticketService.UpdateTicketStatusAsync(
            id,
            agentId,
            UserRole.Agent.ToString(),
            request.NewStatus,
            request.Reason,
            cancellationToken);

        return FromResult(result);
    }

    /// <summary>
    /// Escalates ticket priority, recalculates SLA targets, and writes a PriorityEscalated audit entry.
    /// </summary>
    [HttpPatch("{id:int}/escalate-priority")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes, Roles = "Agent,Supervisor,Admin")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> EscalatePriority(
        int id,
        [FromBody] EscalatePriorityApiRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actorId))
            return Unauthorized();

        var actorRole = User.IsInRole(UserRole.Admin.ToString())
            ? UserRole.Admin.ToString()
            : User.IsInRole(UserRole.Supervisor.ToString())
                ? UserRole.Supervisor.ToString()
                : UserRole.Agent.ToString();

        var result = await _ticketService.EscalatePriorityAsync(
            id,
            actorId,
            actorRole,
            request.NewPriority,
            request.Reason,
            cancellationToken);

        return FromResult(result);
    }

    /// <summary>
    /// Logs a timestamped call/interaction note against an assigned ticket (Agent role).
    /// </summary>
    [HttpPost("{id:int}/interactions")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes, Policy = "AgentOnly")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> LogInteraction(
        int id,
        [FromBody] CreateInteractionApiRequest request,
        CancellationToken cancellationToken)
    {
        var agentId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(agentId))
            return Unauthorized();

        var result = await _ticketService.LogInteractionAsync(
            id,
            agentId,
            UserRole.Agent.ToString(),
            new LogInteractionInput
            {
                Channel = request.Channel,
                Notes = request.Notes,
                Outcome = request.Outcome,
                DurationMinutes = request.DurationMinutes
            },
            cancellationToken);

        return FromResult(result);
    }

    /// <summary>
    /// Assigns, reassigns, or unassigns a ticket (Supervisor or Admin role).
    /// </summary>
    [HttpPut("{id:int}/assign")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes, Policy = "SupervisorOrAdmin")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AssignTicket(
        int id,
        [FromBody] AssignTicketApiRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actorId))
            return Unauthorized();

        var actorRole = User.IsInRole(UserRole.Admin.ToString())
            ? UserRole.Admin.ToString()
            : UserRole.Supervisor.ToString();

        var result = await _ticketService.AssignTicketAsync(
            id,
            actorId,
            actorRole,
            request.AssignedAgentId,
            cancellationToken);

        return FromResult(result);
    }

    /// <summary>
    /// Closes a Resolved ticket (Admin role).
    /// </summary>
    [HttpPost("{id:int}/close")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes, Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CloseTicket(
        int id,
        [FromBody] TicketReasonApiRequest request,
        CancellationToken cancellationToken)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(adminId))
            return Unauthorized();

        var result = await _ticketService.CloseTicketAsync(id, adminId, request.Reason, cancellationToken);
        return FromResult(result);
    }

    /// <summary>
    /// Explicitly reopens a Closed ticket back to InProgress (Admin role).
    /// </summary>
    [HttpPost("{id:int}/reopen")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes, Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReopenTicket(
        int id,
        [FromBody] TicketReasonApiRequest request,
        CancellationToken cancellationToken)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(adminId))
            return Unauthorized();

        var result = await _ticketService.ReopenTicketAsync(id, adminId, request.Reason, cancellationToken);
        return FromResult(result);
    }

    /// <summary>
    /// Deletes a ticket (Admin can delete any ticket; Customer can delete only their own unassigned Open ticket).
    /// Always records a TicketDeleted entry in the immutable audit log.
    /// </summary>
    [HttpDelete("{id:int}")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes, Roles = "Customer,Admin")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteTicket(
        int id,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actorId))
            return Unauthorized();

        var actorRole = User.IsInRole(UserRole.Admin.ToString())
            ? UserRole.Admin.ToString()
            : UserRole.Customer.ToString();

        var result = await _ticketService.DeleteTicketAsync(id, actorId, actorRole, cancellationToken);
        return FromResult(result);
    }
}
