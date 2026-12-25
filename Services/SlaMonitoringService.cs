
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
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
            "SLA monitoring service started. Interval: {Minutes} minutes.",
            intervalMinutes);

        using var timer = new PeriodicTimer(
            TimeSpan.FromMinutes(intervalMinutes));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckSlaAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during SLA monitoring.");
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

    private async Task CheckSlaAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var now = DateTime.UtcNow;

        var tickets = await db.Tickets
            .Where(t => t.Status != TicketStatus.Closed)
            .ToListAsync(cancellationToken);

        var auditLogs = new List<AuditLog>();

        foreach (var ticket in tickets)
        {
            if (ticket.FirstRespondedAtUtc == null &&
                !ticket.IsResponseOverdue &&
                now >= ticket.ResponseDueAtUtc)
            {
                ticket.IsResponseOverdue = true;

                auditLogs.Add(CreateAuditLog(
                    ticket,
                    "ResponseSlaBreached",
                    now));
            }

            if (ticket.ResolvedAtUtc == null &&
                ticket.Status != TicketStatus.Resolved &&
                !ticket.IsResolutionOverdue &&
                now >= ticket.ResolutionDueAtUtc)
            {
                ticket.IsResolutionOverdue = true;

                auditLogs.Add(CreateAuditLog(
                    ticket,
                    "ResolutionSlaBreached",
                    now));
            }
        }

        if (auditLogs.Count > 0)
        {
            db.AuditLogs.AddRange(auditLogs);
        }

        await db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "SLA monitoring completed. {Count} new breaches detected.",
            auditLogs.Count);
    }

    private static AuditLog CreateAuditLog(
        Ticket ticket,
        string action,
        DateTime now)
    {
        return new AuditLog
        {
            EntityType = "Ticket",
            EntityId = ticket.Id.ToString(),
            Action = action,
            ActorId = null,
            ActorRole = "System",
            OldValue = "Within SLA",
            NewValue = action,
            CreatedAtUtc = now
        };
    }
}
