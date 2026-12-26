using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Core.Interfaces;
using Wacloud.Core.Models;
using Wacloud.Data;

namespace Wacloud.Services;

public class TicketService : ITicketService
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly TicketNumberGenerator _ticketNumberGenerator;
    private readonly SlaCalculator _slaCalculator;
    private readonly ITicketWorkflowValidator _workflowValidator;
    private readonly IAuditService _auditService;
    private readonly ILogger<TicketService> _logger;

    public TicketService(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        TicketNumberGenerator ticketNumberGenerator,
        SlaCalculator slaCalculator,
        ITicketWorkflowValidator workflowValidator,
        IAuditService auditService,
        ILogger<TicketService> logger)
    {
        _db = db;
        _userManager = userManager;
        _ticketNumberGenerator = ticketNumberGenerator;
        _slaCalculator = slaCalculator;
        _workflowValidator = workflowValidator;
        _auditService = auditService;
        _logger = logger;
    }

    public async Task<ServiceResult<TicketDetailDto>> CreateTicketAsync(
        string customerId,
        CreateTicketInput input,
        CancellationToken cancellationToken = default)
    {
        var customer = await _userManager.FindByIdAsync(customerId);
        if (customer is null || !customer.IsActive)
            return ServiceResult<TicketDetailDto>.Forbidden("Customer account is inactive or unavailable.");

        var now = DateTime.UtcNow;
        var (responseDueAtUtc, resolutionDueAtUtc) = _slaCalculator.Calculate(input.Priority, now);

        var ticket = new Ticket
        {
            TicketNumber = await _ticketNumberGenerator.GenerateAsync(cancellationToken),
            Subject = input.Subject.Trim(),
            Description = input.Description.Trim(),
            Category = input.Category.Trim(),
            CustomerReference = input.CustomerReference?.Trim() ?? string.Empty,
            CustomerPhone = input.CustomerPhone?.Trim() ?? string.Empty,
            Priority = input.Priority,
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

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            await _db.Tickets.AddAsync(ticket, cancellationToken);
            await _db.TicketStatusHistories.AddAsync(history, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);

            _auditService.StageAuditEntry(
                "Ticket",
                ticket.Id.ToString(),
                "TicketCreated",
                customer.Id,
                UserRole.Customer.ToString(),
                null,
                $"{ticket.TicketNumber} | Priority={ticket.Priority} | Category={ticket.Category}",
                now);

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogError(ex, "Failed to create ticket for customer {CustomerId}", customerId);
            return ServiceResult<TicketDetailDto>.Conflict(
                "We could not create your ticket due to a database conflict. Please try again.");
        }

        _logger.LogInformation(
            "Ticket {TicketNumber} (Id={TicketId}) created by Customer {CustomerId} with Priority {Priority}",
            ticket.TicketNumber, ticket.Id, customer.Id, ticket.Priority);

        var detail = await BuildTicketDetailAsync(ticket.Id, cancellationToken);
        return ServiceResult<TicketDetailDto>.Created(
            detail!,
            $"Ticket {ticket.TicketNumber} was created successfully.");
    }

    public Task<PagedResult<TicketSummaryDto>> GetCustomerTicketsAsync(
        string customerId,
        TicketFilterParams filter,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Tickets
            .AsNoTracking()
            .Where(t => t.CustomerId == customerId);

        return ExecutePagedTicketQueryAsync(
            query,
            filter,
            q => q.OrderByDescending(t => t.CreatedAtUtc),
            cancellationToken);
    }

    public async Task<ServiceResult<TicketDetailDto>> GetCustomerTicketDetailsAsync(
        int ticketId,
        string customerId,
        CancellationToken cancellationToken = default)
    {
        var existsForCustomer = await _db.Tickets
            .AsNoTracking()
            .AnyAsync(t => t.Id == ticketId && t.CustomerId == customerId, cancellationToken);

        if (!existsForCustomer)
            return ServiceResult<TicketDetailDto>.NotFound("Ticket not found.");

        var detail = await BuildTicketDetailAsync(ticketId, cancellationToken, includeInteractions: false);
        return detail is null
            ? ServiceResult<TicketDetailDto>.NotFound("Ticket not found.")
            : ServiceResult<TicketDetailDto>.Ok(detail);
    }

    public Task<PagedResult<TicketSummaryDto>> GetUnassignedQueueAsync(
        TicketFilterParams filter,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Tickets
            .AsNoTracking()
            .Where(t => t.Status == TicketStatus.Open && t.AssignedAgentId == null);

        return ExecutePagedTicketQueryAsync(
            query,
            filter,
            q => q.OrderByDescending(t => t.Priority).ThenBy(t => t.CreatedAtUtc),
            cancellationToken);
    }

    public Task<PagedResult<TicketSummaryDto>> GetAgentTicketsAsync(
        string agentId,
        TicketFilterParams filter,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Tickets
            .AsNoTracking()
            .Where(t => t.AssignedAgentId == agentId);

        return ExecutePagedTicketQueryAsync(
            query,
            filter,
            q => q.OrderByDescending(t => t.UpdatedAtUtc),
            cancellationToken);
    }

    public async Task<ServiceResult<TicketDetailDto>> GetAgentTicketDetailsAsync(
        int ticketId,
        string agentId,
        CancellationToken cancellationToken = default)
    {
        var ticket = await _db.Tickets
            .AsNoTracking()
            .Where(t => t.Id == ticketId)
            .Select(t => new { t.Id, t.AssignedAgentId })
            .FirstOrDefaultAsync(cancellationToken);

        if (ticket is null)
            return ServiceResult<TicketDetailDto>.NotFound("Ticket not found.");

        if (ticket.AssignedAgentId != agentId)
            return ServiceResult<TicketDetailDto>.Forbidden("You can only view tickets assigned to you.");

        var detail = await BuildTicketDetailAsync(ticketId, cancellationToken);
        return detail is null
            ? ServiceResult<TicketDetailDto>.NotFound("Ticket not found.")
            : ServiceResult<TicketDetailDto>.Ok(detail);
    }

    public Task<PagedResult<TicketSummaryDto>> GetAllTicketsAsync(
        TicketFilterParams filter,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Tickets.AsNoTracking().AsQueryable();

        return ExecutePagedTicketQueryAsync(
            query,
            filter,
            q => q.OrderByDescending(t => t.IsOverdue)
                  .ThenByDescending(t => t.Priority)
                  .ThenByDescending(t => t.UpdatedAtUtc),
            cancellationToken);
    }

    public async Task<ServiceResult<TicketDetailDto>> GetTicketDetailsForManagementAsync(
        int ticketId,
        CancellationToken cancellationToken = default)
    {
        var detail = await BuildTicketDetailAsync(ticketId, cancellationToken);
        return detail is null
            ? ServiceResult<TicketDetailDto>.NotFound("Ticket not found.")
            : ServiceResult<TicketDetailDto>.Ok(detail);
    }

    public async Task<ServiceResult<TicketSummaryDto>> ClaimTicketAsync(
        int ticketId,
        string agentId,
        CancellationToken cancellationToken = default)
    {
        var agent = await _userManager.FindByIdAsync(agentId);
        if (agent is null || !agent.IsActive)
            return ServiceResult<TicketSummaryDto>.Forbidden("Agent account is inactive.");

        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
            return ServiceResult<TicketSummaryDto>.NotFound("Ticket not found.");

        if (ticket.Status != TicketStatus.Open || ticket.AssignedAgentId is not null)
            return ServiceResult<TicketSummaryDto>.Conflict(
                "This ticket is no longer available to claim.");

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

        _auditService.StageAuditEntry(
            "Ticket",
            ticket.Id.ToString(),
            "TicketClaimed",
            agentId,
            UserRole.Agent.ToString(),
            "AssignedAgent=Unassigned; Status=Open",
            $"AssignedAgent={agent.FullName}; Status=InProgress",
            now);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<TicketSummaryDto>.Conflict(
                "Another agent claimed this ticket first.");
        }

        _logger.LogInformation(
            "Ticket {TicketNumber} claimed by Agent {AgentId}",
            ticket.TicketNumber, agentId);

        var summary = await GetSummaryByIdAsync(ticket.Id, cancellationToken);
        return ServiceResult<TicketSummaryDto>.Ok(
            summary!,
            $"You successfully claimed ticket {ticket.TicketNumber}.");
    }

    public async Task<ServiceResult<TicketSummaryDto>> UpdateTicketStatusAsync(
        int ticketId,
        string actorId,
        string actorRole,
        TicketStatus newStatus,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5)
            return ServiceResult<TicketSummaryDto>.BadRequest(
                "Please provide a reason of at least 5 characters.");

        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
            return ServiceResult<TicketSummaryDto>.NotFound("Ticket not found.");

        if (actorRole == UserRole.Agent.ToString() && ticket.AssignedAgentId != actorId)
            return ServiceResult<TicketSummaryDto>.Forbidden(
                "You can only update tickets assigned to you.");

        if (!_workflowValidator.CanAgentTransition(ticket.Status, newStatus))
            return ServiceResult<TicketSummaryDto>.BadRequest(
                $"Invalid status transition from {ticket.Status} to {newStatus}.");

        var now = DateTime.UtcNow;
        var oldStatus = ticket.Status;
        var cleanReason = reason.Trim();

        ticket.Status = newStatus;
        ticket.UpdatedAtUtc = now;

        if (newStatus == TicketStatus.Resolved)
            ticket.ResolvedAtUtc = now;

        _db.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            OldStatus = oldStatus,
            NewStatus = newStatus,
            ChangedById = actorId,
            Reason = cleanReason,
            ChangedAtUtc = now
        });

        var auditAction = newStatus == TicketStatus.Escalated
            ? "TicketEscalated"
            : "StatusChanged";

        _auditService.StageAuditEntry(
            "Ticket",
            ticket.Id.ToString(),
            auditAction,
            actorId,
            actorRole,
            oldStatus.ToString(),
            $"{newStatus} - {cleanReason}",
            now);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<TicketSummaryDto>.Conflict(
                "This ticket was modified by another user. Refresh and try again.");
        }

        _logger.LogInformation(
            "Ticket {TicketNumber} status changed {OldStatus} -> {NewStatus} by {ActorRole} ({ActorId})",
            ticket.TicketNumber, oldStatus, newStatus, actorRole, actorId);

        var summary = await GetSummaryByIdAsync(ticket.Id, cancellationToken);
        return ServiceResult<TicketSummaryDto>.Ok(
            summary!,
            $"Ticket status changed from {oldStatus} to {newStatus}.");
    }

    public async Task<ServiceResult<TicketSummaryDto>> EscalatePriorityAsync(
        int ticketId,
        string actorId,
        string actorRole,
        TicketPriority newPriority,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5)
            return ServiceResult<TicketSummaryDto>.BadRequest(
                "Please provide an escalation reason of at least 5 characters.");

        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
            return ServiceResult<TicketSummaryDto>.NotFound("Ticket not found.");

        if (ticket.Status == TicketStatus.Closed)
            return ServiceResult<TicketSummaryDto>.BadRequest(
                "Closed tickets cannot have their priority escalated.");

        if (actorRole == UserRole.Agent.ToString() && ticket.AssignedAgentId != actorId)
            return ServiceResult<TicketSummaryDto>.Forbidden(
                "You can only escalate tickets assigned to you.");

        if (newPriority <= ticket.Priority)
            return ServiceResult<TicketSummaryDto>.BadRequest(
                $"Escalation priority must be higher than current priority ({ticket.Priority}).");

        var now = DateTime.UtcNow;
        var oldPriority = ticket.Priority;
        var cleanReason = reason.Trim();

        ticket.Priority = newPriority;
        var (responseDue, resolutionDue) = _slaCalculator.Calculate(newPriority, ticket.CreatedAtUtc);
        ticket.ResponseDueAtUtc = responseDue;
        ticket.ResolutionDueAtUtc = resolutionDue;

        if (ticket.FirstRespondedAtUtc == null && now >= ticket.ResponseDueAtUtc)
        {
            ticket.IsResponseOverdue = true;
            ticket.IsOverdue = true;
        }

        if (ticket.ResolvedAtUtc == null && ticket.Status != TicketStatus.Resolved && now >= ticket.ResolutionDueAtUtc)
        {
            ticket.IsResolutionOverdue = true;
            ticket.IsOverdue = true;
        }

        ticket.UpdatedAtUtc = now;

        _auditService.StageAuditEntry(
            "Ticket",
            ticket.Id.ToString(),
            "PriorityEscalated",
            actorId,
            actorRole,
            oldPriority.ToString(),
            $"{newPriority} - {cleanReason}",
            now);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<TicketSummaryDto>.Conflict(
                "This ticket was modified concurrently. Refresh and try again.");
        }

        _logger.LogInformation(
            "Ticket {TicketNumber} priority escalated {OldPriority} -> {NewPriority} by {ActorRole} ({ActorId})",
            ticket.TicketNumber, oldPriority, newPriority, actorRole, actorId);

        var summary = await GetSummaryByIdAsync(ticket.Id, cancellationToken);
        return ServiceResult<TicketSummaryDto>.Ok(
            summary!,
            $"Ticket {ticket.TicketNumber} priority escalated from {oldPriority} to {newPriority}.");
    }

    public async Task<ServiceResult<TicketInteractionDto>> LogInteractionAsync(
        int ticketId,
        string agentId,
        string actorRole,
        LogInteractionInput input,
        CancellationToken cancellationToken = default)
    {
        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
            return ServiceResult<TicketInteractionDto>.NotFound("Ticket not found.");

        if (actorRole == UserRole.Agent.ToString() && ticket.AssignedAgentId != agentId)
            return ServiceResult<TicketInteractionDto>.Forbidden(
                "You can only log interactions on tickets assigned to you.");

        if (ticket.Status == TicketStatus.Closed)
            return ServiceResult<TicketInteractionDto>.BadRequest(
                "Interactions cannot be logged on closed tickets.");

        var now = DateTime.UtcNow;
        var interaction = new TicketInteraction
        {
            TicketId = ticket.Id,
            AgentId = agentId,
            Channel = input.Channel.Trim(),
            Notes = input.Notes.Trim(),
            Outcome = input.Outcome.Trim(),
            DurationMinutes = input.DurationMinutes,
            CreatedAtUtc = now
        };

        _db.TicketInteractions.Add(interaction);
        ticket.FirstRespondedAtUtc ??= now;
        ticket.UpdatedAtUtc = now;

        _auditService.StageAuditEntry(
            "Ticket",
            ticket.Id.ToString(),
            "InteractionLogged",
            agentId,
            actorRole,
            null,
            $"Channel={interaction.Channel}; Outcome={interaction.Outcome}" +
            (interaction.DurationMinutes.HasValue ? $"; Duration={interaction.DurationMinutes}m" : string.Empty),
            now);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<TicketInteractionDto>.Conflict(
                "The ticket changed while logging this interaction. Please try again.");
        }

        var agent = await _userManager.FindByIdAsync(agentId);
        var dto = new TicketInteractionDto
        {
            Id = interaction.Id,
            Channel = interaction.Channel,
            Notes = interaction.Notes,
            Outcome = interaction.Outcome,
            DurationMinutes = interaction.DurationMinutes,
            AgentName = agent?.FullName ?? "Agent",
            CreatedAtUtc = interaction.CreatedAtUtc
        };

        return ServiceResult<TicketInteractionDto>.Created(
            dto,
            "Interaction logged successfully.");
    }

    public async Task<ServiceResult<TicketSummaryDto>> AssignTicketAsync(
        int ticketId,
        string actorId,
        string actorRole,
        string? targetAgentId,
        CancellationToken cancellationToken = default)
    {
        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
            return ServiceResult<TicketSummaryDto>.NotFound("Ticket not found.");

        if (ticket.Status == TicketStatus.Closed)
            return ServiceResult<TicketSummaryDto>.BadRequest(
                "Closed tickets cannot be reassigned.");

        ApplicationUser? selectedAgent = null;
        if (!string.IsNullOrWhiteSpace(targetAgentId))
        {
            var agents = await _userManager.GetUsersInRoleAsync(UserRole.Agent.ToString());
            selectedAgent = agents.FirstOrDefault(a => a.Id == targetAgentId && a.IsActive);

            if (selectedAgent is null)
                return ServiceResult<TicketSummaryDto>.BadRequest(
                    "Select a valid active agent.");
        }

        if (ticket.AssignedAgentId == selectedAgent?.Id)
        {
            var currentSummary = await GetSummaryByIdAsync(ticket.Id, cancellationToken);
            return ServiceResult<TicketSummaryDto>.Ok(
                currentSummary!,
                "No assignment changes were needed.");
        }

        var oldAgent = ticket.AssignedAgentId is null
            ? null
            : await _userManager.FindByIdAsync(ticket.AssignedAgentId);

        var now = DateTime.UtcNow;
        var oldValue = oldAgent?.FullName ?? "Unassigned";
        var newValue = selectedAgent?.FullName ?? "Unassigned";

        ticket.AssignedAgentId = selectedAgent?.Id;
        if (selectedAgent is not null && ticket.Status == TicketStatus.Open)
        {
            ticket.Status = TicketStatus.InProgress;
            ticket.FirstRespondedAtUtc ??= now;

            _db.TicketStatusHistories.Add(new TicketStatusHistory
            {
                TicketId = ticket.Id,
                OldStatus = TicketStatus.Open,
                NewStatus = TicketStatus.InProgress,
                ChangedById = actorId,
                Reason = $"Assigned to {selectedAgent.FullName}.",
                ChangedAtUtc = now
            });
        }

        ticket.UpdatedAtUtc = now;

        var action = selectedAgent is null
            ? "TicketUnassigned"
            : oldAgent is null
                ? "TicketAssigned"
                : "TicketReassigned";

        _auditService.StageAuditEntry(
            "Ticket",
            ticket.Id.ToString(),
            action,
            actorId,
            actorRole,
            oldValue,
            newValue,
            now);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<TicketSummaryDto>.Conflict(
                "This ticket was changed by another user. Refresh and try again.");
        }

        _logger.LogInformation(
            "Ticket {TicketNumber} {Action}: {OldAgent} -> {NewAgent} by {ActorRole}",
            ticket.TicketNumber, action, oldValue, newValue, actorRole);

        var summary = await GetSummaryByIdAsync(ticket.Id, cancellationToken);
        return ServiceResult<TicketSummaryDto>.Ok(
            summary!,
            $"Ticket {ticket.TicketNumber} assignment updated successfully.");
    }

    public async Task<ServiceResult<TicketSummaryDto>> CloseTicketAsync(
        int ticketId,
        string adminId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5)
            return ServiceResult<TicketSummaryDto>.BadRequest(
                "Please provide a valid reason for closure (at least 5 characters).");

        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
            return ServiceResult<TicketSummaryDto>.NotFound("Ticket not found.");

        if (!_workflowValidator.CanAdminClose(ticket.Status))
            return ServiceResult<TicketSummaryDto>.BadRequest(
                "Only resolved tickets can be closed.");

        var now = DateTime.UtcNow;
        var cleanReason = reason.Trim();

        ticket.Status = TicketStatus.Closed;
        ticket.UpdatedAtUtc = now;

        _db.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            OldStatus = TicketStatus.Resolved,
            NewStatus = TicketStatus.Closed,
            ChangedById = adminId,
            Reason = cleanReason,
            ChangedAtUtc = now
        });

        _auditService.StageAuditEntry(
            "Ticket",
            ticket.Id.ToString(),
            "TicketClosed",
            adminId,
            UserRole.Admin.ToString(),
            TicketStatus.Resolved.ToString(),
            $"Closed - {cleanReason}",
            now);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<TicketSummaryDto>.Conflict(
                "The ticket changed before closure. Refresh and try again.");
        }

        var summary = await GetSummaryByIdAsync(ticket.Id, cancellationToken);
        return ServiceResult<TicketSummaryDto>.Ok(
            summary!,
            $"{ticket.TicketNumber} closed successfully.");
    }

    public async Task<ServiceResult<TicketSummaryDto>> ReopenTicketAsync(
        int ticketId,
        string adminId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5)
            return ServiceResult<TicketSummaryDto>.BadRequest(
                "Please provide a valid reason for reopening (at least 5 characters).");

        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
            return ServiceResult<TicketSummaryDto>.NotFound("Ticket not found.");

        if (!_workflowValidator.CanAdminReopen(ticket.Status))
            return ServiceResult<TicketSummaryDto>.BadRequest(
                "Only closed tickets can be reopened.");

        var now = DateTime.UtcNow;
        var cleanReason = reason.Trim();

        ticket.Status = TicketStatus.InProgress;
        ticket.ResolvedAtUtc = null;
        ticket.UpdatedAtUtc = now;

        _db.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            OldStatus = TicketStatus.Closed,
            NewStatus = TicketStatus.InProgress,
            ChangedById = adminId,
            Reason = cleanReason,
            ChangedAtUtc = now
        });

        _auditService.StageAuditEntry(
            "Ticket",
            ticket.Id.ToString(),
            "TicketReopened",
            adminId,
            UserRole.Admin.ToString(),
            TicketStatus.Closed.ToString(),
            $"InProgress - {cleanReason}",
            now);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<TicketSummaryDto>.Conflict(
                "The ticket changed before reopening. Refresh and try again.");
        }

        var summary = await GetSummaryByIdAsync(ticket.Id, cancellationToken);
        return ServiceResult<TicketSummaryDto>.Ok(
            summary!,
            $"{ticket.TicketNumber} reopened successfully.");
    }

    public async Task<ServiceResult> DeleteTicketAsync(
        int ticketId,
        string actorId,
        string actorRole,
        CancellationToken cancellationToken = default)
    {
        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
            return ServiceResult.NotFound("Ticket not found.");

        if (actorRole == UserRole.Customer.ToString())
        {
            if (ticket.CustomerId != actorId)
                return ServiceResult.NotFound("Ticket not found.");

            if (ticket.Status != TicketStatus.Open || ticket.AssignedAgentId is not null)
                return ServiceResult.Conflict(
                    "Only unassigned Open tickets can be deleted. Once picked up by an agent, the ticket cannot be deleted.");
        }
        else if (actorRole != UserRole.Admin.ToString())
        {
            return ServiceResult.Forbidden("Only Administrators or the ticket owner (while unassigned) can delete a ticket.");
        }

        var now = DateTime.UtcNow;
        var deletedSummary =
            $"{ticket.TicketNumber} | Subject={ticket.Subject} | Status={ticket.Status} | Priority={ticket.Priority}";

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var interactions = await _db.TicketInteractions
                .Where(i => i.TicketId == ticket.Id)
                .ToListAsync(cancellationToken);
            if (interactions.Count > 0)
                _db.TicketInteractions.RemoveRange(interactions);

            var histories = await _db.TicketStatusHistories
                .Where(h => h.TicketId == ticket.Id)
                .ToListAsync(cancellationToken);
            if (histories.Count > 0)
                _db.TicketStatusHistories.RemoveRange(histories);

            _db.Tickets.Remove(ticket);

            _auditService.StageAuditEntry(
                "Ticket",
                ticket.Id.ToString(),
                "TicketDeleted",
                actorId,
                actorRole,
                deletedSummary,
                "Deleted",
                now);

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ServiceResult.Conflict(
                "The ticket was modified before deletion. Refresh and try again.");
        }

        _logger.LogInformation(
            "Ticket {TicketNumber} (Id={TicketId}) deleted by {ActorRole} ({ActorId})",
            ticket.TicketNumber, ticket.Id, actorRole, actorId);

        return ServiceResult.Ok($"{ticket.TicketNumber} deleted successfully.");
    }

    public async Task<DashboardMetricsDto> GetDashboardMetricsAsync(
        string userId,
        string role,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        IQueryable<Ticket> scopeQuery = _db.Tickets.AsNoTracking();

        if (role == UserRole.Customer.ToString())
        {
            scopeQuery = scopeQuery.Where(t => t.CustomerId == userId);
        }
        else if (role == UserRole.Agent.ToString())
        {
            scopeQuery = scopeQuery.Where(t => t.AssignedAgentId == userId);
        }

        var tickets = await scopeQuery
            .Select(t => new TicketSummaryDto
            {
                Id = t.Id,
                TicketNumber = t.TicketNumber,
                Subject = t.Subject,
                Category = t.Category,
                Priority = t.Priority,
                Status = t.Status,
                CustomerId = t.CustomerId,
                CustomerName = t.Customer.FullName,
                AssignedAgentId = t.AssignedAgentId,
                AssignedAgentName = t.AssignedAgent != null ? t.AssignedAgent.FullName : null,
                CreatedAtUtc = t.CreatedAtUtc,
                UpdatedAtUtc = t.UpdatedAtUtc,
                ResponseDueAtUtc = t.ResponseDueAtUtc,
                ResolutionDueAtUtc = t.ResolutionDueAtUtc,
                FirstRespondedAtUtc = t.FirstRespondedAtUtc,
                ResolvedAtUtc = t.ResolvedAtUtc,
                IsResponseOverdue = t.IsResponseOverdue,
                IsResolutionOverdue = t.IsResolutionOverdue,
                IsOverdue = t.IsOverdue || t.IsResponseOverdue || t.IsResolutionOverdue
            })
            .ToListAsync(cancellationToken);

        foreach (var t in tickets)
        {
            t.IsApproachingSla = ComputeIsApproachingSla(t, now);
        }

        var unassignedCount = role == UserRole.Customer.ToString()
            ? 0
            : await _db.Tickets
                .AsNoTracking()
                .CountAsync(t => t.Status == TicketStatus.Open && t.AssignedAgentId == null, cancellationToken);

        var recentAuditCount = role == UserRole.Admin.ToString()
            ? await _db.AuditLogs
                .AsNoTracking()
                .CountAsync(a => a.CreatedAtUtc >= now.AddHours(-24), cancellationToken)
            : 0;

        return new DashboardMetricsDto
        {
            TotalTickets = tickets.Count,
            OpenTickets = tickets.Count(t => t.Status == TicketStatus.Open),
            InProgressTickets = tickets.Count(t => t.Status == TicketStatus.InProgress || t.Status == TicketStatus.Pending),
            EscalatedTickets = tickets.Count(t => t.Status == TicketStatus.Escalated),
            ResolvedTickets = tickets.Count(t => t.Status == TicketStatus.Resolved),
            ClosedTickets = tickets.Count(t => t.Status == TicketStatus.Closed),
            UnassignedTickets = unassignedCount,
            OverdueTickets = tickets.Count(t => t.IsOverdue && t.Status != TicketStatus.Closed),
            ApproachingSlaTickets = tickets.Count(t => t.IsApproachingSla),
            RecentAuditCount = recentAuditCount,
            RecentTickets = tickets
                .OrderByDescending(t => t.UpdatedAtUtc)
                .Take(6)
                .ToList()
        };
    }

    private async Task<PagedResult<TicketSummaryDto>> ExecutePagedTicketQueryAsync(
        IQueryable<Ticket> baseQuery,
        TicketFilterParams filter,
        Func<IQueryable<Ticket>, IOrderedQueryable<Ticket>> orderBy,
        CancellationToken cancellationToken)
    {
        filter.Normalize();
        var query = ApplyFilters(baseQuery, filter);
        var totalCount = await query.CountAsync(cancellationToken);
        var now = DateTime.UtcNow;

        var items = await orderBy(query)
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(t => new TicketSummaryDto
            {
                Id = t.Id,
                TicketNumber = t.TicketNumber,
                Subject = t.Subject,
                Category = t.Category,
                Priority = t.Priority,
                Status = t.Status,
                CustomerId = t.CustomerId,
                CustomerName = t.Customer.FullName,
                AssignedAgentId = t.AssignedAgentId,
                AssignedAgentName = t.AssignedAgent != null ? t.AssignedAgent.FullName : null,
                CreatedAtUtc = t.CreatedAtUtc,
                UpdatedAtUtc = t.UpdatedAtUtc,
                ResponseDueAtUtc = t.ResponseDueAtUtc,
                ResolutionDueAtUtc = t.ResolutionDueAtUtc,
                FirstRespondedAtUtc = t.FirstRespondedAtUtc,
                ResolvedAtUtc = t.ResolvedAtUtc,
                IsResponseOverdue = t.IsResponseOverdue,
                IsResolutionOverdue = t.IsResolutionOverdue,
                IsOverdue = t.IsOverdue || t.IsResponseOverdue || t.IsResolutionOverdue
            })
            .ToListAsync(cancellationToken);

        foreach (var item in items)
        {
            item.IsApproachingSla = ComputeIsApproachingSla(item, now);
        }

        return new PagedResult<TicketSummaryDto>
        {
            Items = items,
            Page = filter.Page,
            PageSize = filter.PageSize,
            TotalCount = totalCount
        };
    }

    private static IQueryable<Ticket> ApplyFilters(
        IQueryable<Ticket> query,
        TicketFilterParams filter)
    {
        if (filter.Status.HasValue)
            query = query.Where(t => t.Status == filter.Status.Value);

        if (filter.Priority.HasValue)
            query = query.Where(t => t.Priority == filter.Priority.Value);

        if (!string.IsNullOrWhiteSpace(filter.Category))
        {
            var category = filter.Category.Trim();
            query = query.Where(t => t.Category == category);
        }

        if (!string.IsNullOrWhiteSpace(filter.AssignedAgentId))
        {
            if (filter.AssignedAgentId == "unassigned")
                query = query.Where(t => t.AssignedAgentId == null);
            else
                query = query.Where(t => t.AssignedAgentId == filter.AssignedAgentId);
        }

        if (filter.OnlyOverdue == true)
        {
            query = query.Where(t =>
                (t.IsOverdue || t.IsResponseOverdue || t.IsResolutionOverdue) &&
                t.Status != TicketStatus.Closed);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(t =>
                t.TicketNumber.Contains(search) ||
                t.Subject.Contains(search) ||
                t.CustomerReference.Contains(search) ||
                t.CustomerPhone.Contains(search));
        }

        return query;
    }

    private async Task<TicketSummaryDto?> GetSummaryByIdAsync(
        int ticketId,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var summary = await _db.Tickets
            .AsNoTracking()
            .Where(t => t.Id == ticketId)
            .Select(t => new TicketSummaryDto
            {
                Id = t.Id,
                TicketNumber = t.TicketNumber,
                Subject = t.Subject,
                Category = t.Category,
                Priority = t.Priority,
                Status = t.Status,
                CustomerId = t.CustomerId,
                CustomerName = t.Customer.FullName,
                AssignedAgentId = t.AssignedAgentId,
                AssignedAgentName = t.AssignedAgent != null ? t.AssignedAgent.FullName : null,
                CreatedAtUtc = t.CreatedAtUtc,
                UpdatedAtUtc = t.UpdatedAtUtc,
                ResponseDueAtUtc = t.ResponseDueAtUtc,
                ResolutionDueAtUtc = t.ResolutionDueAtUtc,
                FirstRespondedAtUtc = t.FirstRespondedAtUtc,
                ResolvedAtUtc = t.ResolvedAtUtc,
                IsResponseOverdue = t.IsResponseOverdue,
                IsResolutionOverdue = t.IsResolutionOverdue,
                IsOverdue = t.IsOverdue || t.IsResponseOverdue || t.IsResolutionOverdue
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (summary is not null)
            summary.IsApproachingSla = ComputeIsApproachingSla(summary, now);

        return summary;
    }

    private async Task<TicketDetailDto?> BuildTicketDetailAsync(
        int ticketId,
        CancellationToken cancellationToken,
        bool includeInteractions = true)
    {
        var now = DateTime.UtcNow;

        var ticket = await _db.Tickets
            .AsNoTracking()
            .Where(t => t.Id == ticketId)
            .Select(t => new TicketDetailDto
            {
                Id = t.Id,
                TicketNumber = t.TicketNumber,
                Subject = t.Subject,
                Description = t.Description,
                Category = t.Category,
                Priority = t.Priority,
                Status = t.Status,
                CustomerId = t.CustomerId,
                CustomerName = t.Customer.FullName,
                CustomerEmail = t.Customer.Email ?? string.Empty,
                CustomerPhone = t.CustomerPhone,
                CustomerReference = t.CustomerReference,
                AssignedAgentId = t.AssignedAgentId,
                AssignedAgentName = t.AssignedAgent != null ? t.AssignedAgent.FullName : null,
                CreatedAtUtc = t.CreatedAtUtc,
                UpdatedAtUtc = t.UpdatedAtUtc,
                ResponseDueAtUtc = t.ResponseDueAtUtc,
                ResolutionDueAtUtc = t.ResolutionDueAtUtc,
                FirstRespondedAtUtc = t.FirstRespondedAtUtc,
                ResolvedAtUtc = t.ResolvedAtUtc,
                IsResponseOverdue = t.IsResponseOverdue,
                IsResolutionOverdue = t.IsResolutionOverdue,
                IsOverdue = t.IsOverdue || t.IsResponseOverdue || t.IsResolutionOverdue
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (ticket is null)
            return null;

        ticket.History = await _db.TicketStatusHistories
            .AsNoTracking()
            .Where(h => h.TicketId == ticketId)
            .OrderByDescending(h => h.ChangedAtUtc)
            .Select(h => new TicketStatusHistoryDto
            {
                Id = h.Id,
                OldStatus = h.OldStatus,
                NewStatus = h.NewStatus,
                ChangedByName = h.ChangedBy.FullName,
                Reason = h.Reason,
                ChangedAtUtc = h.ChangedAtUtc
            })
            .ToListAsync(cancellationToken);

        if (includeInteractions)
        {
            ticket.Interactions = await _db.TicketInteractions
                .AsNoTracking()
                .Where(i => i.TicketId == ticketId)
                .OrderByDescending(i => i.CreatedAtUtc)
                .Select(i => new TicketInteractionDto
                {
                    Id = i.Id,
                    Channel = i.Channel,
                    Notes = i.Notes,
                    Outcome = i.Outcome,
                    DurationMinutes = i.DurationMinutes,
                    AgentName = i.Agent.FullName,
                    CreatedAtUtc = i.CreatedAtUtc
                })
                .ToListAsync(cancellationToken);
        }

        ticket.IsApproachingSla = ComputeIsApproachingSla(
            ticket.Status,
            ticket.IsOverdue,
            ticket.FirstRespondedAtUtc,
            ticket.ResolvedAtUtc,
            ticket.CreatedAtUtc,
            ticket.ResponseDueAtUtc,
            ticket.ResolutionDueAtUtc,
            now);

        return ticket;
    }

    private bool ComputeIsApproachingSla(TicketSummaryDto t, DateTime now) =>
        ComputeIsApproachingSla(
            t.Status,
            t.IsOverdue,
            t.FirstRespondedAtUtc,
            t.ResolvedAtUtc,
            t.CreatedAtUtc,
            t.ResponseDueAtUtc,
            t.ResolutionDueAtUtc,
            now);

    private bool ComputeIsApproachingSla(
        TicketStatus status,
        bool isOverdue,
        DateTime? firstRespondedAtUtc,
        DateTime? resolvedAtUtc,
        DateTime createdAtUtc,
        DateTime responseDueAtUtc,
        DateTime resolutionDueAtUtc,
        DateTime now)
    {
        if (isOverdue || status is TicketStatus.Closed or TicketStatus.Resolved)
            return false;

        if (firstRespondedAtUtc is null &&
            _slaCalculator.IsApproachingSla(createdAtUtc, responseDueAtUtc, now))
            return true;

        if (resolvedAtUtc is null &&
            _slaCalculator.IsApproachingSla(createdAtUtc, resolutionDueAtUtc, now))
            return true;

        return false;
    }
}
