using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Core.Interfaces;
using Wacloud.Data;

namespace Wacloud.Services;

public class SlaMonitoringService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SlaMonitoringService> _logger;
    private readonly IConfiguration _configuration;

    public SlaMonitoringService(
        IServiceScopeFactory scopeFactory,
        ILogger<SlaMonitoringService> logger,
        IConfiguration configuration)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        var intervalMinutes = _configuration.GetValue<int>(
            "SlaMonitoring:IntervalMinutes", 1);

        intervalMinutes = Math.Clamp(intervalMinutes, 1, 5);

        _logger.LogInformation(
            "SLA monitoring service started. Interval: {Minutes} minute(s).",
            intervalMinutes);

        using var timer = new PeriodicTimer(
            TimeSpan.FromMinutes(intervalMinutes));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var processor = scope.ServiceProvider
                    .GetRequiredService<ISlaCheckProcessor>();

                await processor.CheckSlaAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Error during SLA monitoring cycle.");
            }

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}

public class SlaCheckProcessor : ISlaCheckProcessor
{
    private readonly ApplicationDbContext _db;
    private readonly SlaCalculator _slaCalculator;
    private readonly ILogger<SlaCheckProcessor> _logger;

    public SlaCheckProcessor(
        ApplicationDbContext db,
        SlaCalculator slaCalculator,
        ILogger<SlaCheckProcessor> logger)
    {
        _db = db;
        _slaCalculator = slaCalculator;
        _logger = logger;
    }

    public async Task<SlaCheckSummary> CheckSlaAsync(
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        // Evaluate all tickets that have not yet recorded both SLA breaches,
        // including tickets that were responded to or resolved late before this sweep.
        var tickets = await _db.Tickets
            .Where(t => !t.IsResponseOverdue || !t.IsResolutionOverdue)
            .ToListAsync(cancellationToken);

        var auditLogs = new List<AuditLog>();
        var approachingCount = 0;
        var hasChanges = false;

        foreach (var ticket in tickets)
        {
            // 1. Response SLA check (handles both still-unresponded AND late first response)
            if (!ticket.IsResponseOverdue)
            {
                var respondedLate =
                    ticket.FirstRespondedAtUtc.HasValue &&
                    ticket.FirstRespondedAtUtc.Value > ticket.ResponseDueAtUtc;

                var unrespondedOverdue =
                    !ticket.FirstRespondedAtUtc.HasValue &&
                    ticket.Status != TicketStatus.Closed &&
                    now >= ticket.ResponseDueAtUtc;

                if (respondedLate || unrespondedOverdue)
                {
                    ticket.IsResponseOverdue = true;
                    ticket.IsOverdue = true;
                    ticket.UpdatedAtUtc = now;
                    hasChanges = true;

                    var detail = respondedLate
                        ? $"IsResponseOverdue=true; IsOverdue=true (Responded late at {ticket.FirstRespondedAtUtc:yyyy-MM-dd HH:mm} UTC, due {ticket.ResponseDueAtUtc:yyyy-MM-dd HH:mm} UTC)"
                        : "IsResponseOverdue=true; IsOverdue=true";

                    auditLogs.Add(CreateAuditLog(
                        ticket,
                        "ResponseSlaBreached",
                        "IsResponseOverdue=false",
                        detail,
                        now));
                }
                else if (!ticket.FirstRespondedAtUtc.HasValue &&
                         ticket.Status != TicketStatus.Closed &&
                         _slaCalculator.IsApproachingSla(
                             ticket.CreatedAtUtc,
                             ticket.ResponseDueAtUtc,
                             now))
                {
                    approachingCount++;
                }
            }

            // 2. Resolution SLA check (handles both still-unresolved AND late resolution)
            if (!ticket.IsResolutionOverdue)
            {
                var resolvedLate =
                    ticket.ResolvedAtUtc.HasValue &&
                    ticket.ResolvedAtUtc.Value > ticket.ResolutionDueAtUtc;

                var unresolvedOverdue =
                    !ticket.ResolvedAtUtc.HasValue &&
                    ticket.Status is not (TicketStatus.Resolved or TicketStatus.Closed) &&
                    now >= ticket.ResolutionDueAtUtc;

                if (resolvedLate || unresolvedOverdue)
                {
                    ticket.IsResolutionOverdue = true;
                    ticket.IsOverdue = true;
                    ticket.UpdatedAtUtc = now;
                    hasChanges = true;

                    var detail = resolvedLate
                        ? $"IsResolutionOverdue=true; IsOverdue=true (Resolved late at {ticket.ResolvedAtUtc:yyyy-MM-dd HH:mm} UTC, due {ticket.ResolutionDueAtUtc:yyyy-MM-dd HH:mm} UTC)"
                        : "IsResolutionOverdue=true; IsOverdue=true";

                    auditLogs.Add(CreateAuditLog(
                        ticket,
                        "ResolutionSlaBreached",
                        "IsResolutionOverdue=false",
                        detail,
                        now));
                }
                else if (!ticket.ResolvedAtUtc.HasValue &&
                         ticket.Status is not (TicketStatus.Resolved or TicketStatus.Closed) &&
                         _slaCalculator.IsApproachingSla(
                             ticket.CreatedAtUtc,
                             ticket.ResolutionDueAtUtc,
                             now))
                {
                    approachingCount++;
                }
            }
        }

        if (auditLogs.Count > 0)
        {
            _db.AuditLogs.AddRange(auditLogs);
        }

        if (hasChanges)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation(
            "SLA check completed. NewBreaches={Breaches}, ApproachingSla={Approaching}, EvaluatedTickets={Total}",
            auditLogs.Count,
            approachingCount,
            tickets.Count);

        return new SlaCheckSummary(tickets.Count, auditLogs.Count, approachingCount);
    }

    private static AuditLog CreateAuditLog(
        Ticket ticket,
        string action,
        string oldValue,
        string newValue,
        DateTime now)
    {
        return new AuditLog
        {
            EntityType = "Ticket",
            EntityId = ticket.Id.ToString(),
            Action = action,
            ActorId = null,
            ActorRole = "System",
            OldValue = oldValue,
            NewValue = newValue,
            CreatedAtUtc = now
        };
    }
}
