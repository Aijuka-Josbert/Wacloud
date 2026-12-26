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

        var tickets = await _db.Tickets
            .Where(t => t.Status != TicketStatus.Closed)
            .ToListAsync(cancellationToken);

        var auditLogs = new List<AuditLog>();
        var approachingCount = 0;
        var hasChanges = false;

        foreach (var ticket in tickets)
        {
            // A response can breach SLA even if an agent eventually responds.
            var responseBreachTime = ticket.FirstRespondedAtUtc ?? now;

            if (!ticket.IsResponseOverdue &&
                (ticket.FirstRespondedAtUtc.HasValue
                    ? responseBreachTime > ticket.ResponseDueAtUtc
                    : now >= ticket.ResponseDueAtUtc))
            {
                ticket.IsResponseOverdue = true;
                ticket.IsOverdue = true;
                ticket.UpdatedAtUtc = now;
                hasChanges = true;

                auditLogs.Add(CreateAuditLog(
                    ticket,
                    "ResponseSlaBreached",
                    "IsResponseOverdue=false",
                    $"IsResponseOverdue=true; FirstRespondedAtUtc={ticket.FirstRespondedAtUtc?.ToString("O") ?? "NotResponded"}",
                    now));
            }
            else if (!ticket.FirstRespondedAtUtc.HasValue &&
                     !ticket.IsResponseOverdue &&
                     _slaCalculator.IsApproachingSla(
                         ticket.CreatedAtUtc,
                         ticket.ResponseDueAtUtc,
                         now))
            {
                approachingCount++;
            }

            // A resolution can also breach SLA even if the ticket was eventually resolved.
            var resolutionBreachTime = ticket.ResolvedAtUtc ?? now;

            if (!ticket.IsResolutionOverdue &&
                (ticket.ResolvedAtUtc.HasValue
                    ? resolutionBreachTime > ticket.ResolutionDueAtUtc
                    : ticket.Status != TicketStatus.Resolved &&
                      now >= ticket.ResolutionDueAtUtc))
            {
                ticket.IsResolutionOverdue = true;
                ticket.IsOverdue = true;
                ticket.UpdatedAtUtc = now;
                hasChanges = true;

                auditLogs.Add(CreateAuditLog(
                    ticket,
                    "ResolutionSlaBreached",
                    "IsResolutionOverdue=false",
                    $"IsResolutionOverdue=true; ResolvedAtUtc={ticket.ResolvedAtUtc?.ToString("O") ?? "NotResolved"}",
                    now));
            }
            else if (!ticket.ResolvedAtUtc.HasValue &&
                     ticket.Status != TicketStatus.Resolved &&
                     !ticket.IsResolutionOverdue &&
                     _slaCalculator.IsApproachingSla(
                         ticket.CreatedAtUtc,
                         ticket.ResolutionDueAtUtc,
                         now))
            {
                approachingCount++;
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
