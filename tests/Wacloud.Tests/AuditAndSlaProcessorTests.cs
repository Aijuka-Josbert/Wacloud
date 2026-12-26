using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Data;
using Wacloud.Services;
using Xunit;

namespace Wacloud.Tests;

public class AuditAndSlaProcessorTests
{
    private static ApplicationDbContext CreateInMemoryDb(string name)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task AuditLogs_CannotBeModifiedOrDeleted()
    {
        await using var db = CreateInMemoryDb(nameof(AuditLogs_CannotBeModifiedOrDeleted));
        var log = new AuditLog
        {
            EntityType = "Ticket",
            EntityId = "42",
            Action = "StatusChanged",
            ActorRole = "Agent",
            OldValue = "Open",
            NewValue = "InProgress",
            CreatedAtUtc = DateTime.UtcNow
        };

        db.AuditLogs.Add(log);
        await db.SaveChangesAsync();

        log.NewValue = "Tampered";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());

        db.Entry(log).State = EntityState.Deleted;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task AuditService_RedactsSensitiveFields()
    {
        await using var db = CreateInMemoryDb(nameof(AuditService_RedactsSensitiveFields));
        var service = new AuditService(db);

        service.StageAuditEntry(
            "User",
            "user-1",
            "UserCreated",
            "admin-1",
            "Admin",
            null,
            "Email=test@wacloud.local; password=SuperSecret123!; token=abc.def.ghi");

        await db.SaveChangesAsync();

        var saved = await db.AuditLogs.SingleAsync();
        Assert.DoesNotContain("SuperSecret123!", saved.NewValue);
        Assert.DoesNotContain("abc.def.ghi", saved.NewValue);
        Assert.Contains("password=[REDACTED]", saved.NewValue);
        Assert.Contains("token=[REDACTED]", saved.NewValue);
    }

    [Fact]
    public async Task SlaCheckProcessor_FlagsOverdueTicketsAndWritesSystemAuditOnce()
    {
        await using var db = CreateInMemoryDb(nameof(SlaCheckProcessor_FlagsOverdueTicketsAndWritesSystemAuditOnce));
        var now = DateTime.UtcNow;

        var customer = new ApplicationUser
        {
            Id = "cust-1",
            FullName = "Test Customer",
            UserName = "cust@wacloud.local",
            Email = "cust@wacloud.local",
            CreatedAtUtc = now
        };
        db.Users.Add(customer);

        var breachedTicket = new Ticket
        {
            TicketNumber = "WAC-2026-9001",
            Subject = "Breached Critical Ticket",
            Description = "Critical outage past SLA.",
            Category = "Technical",
            Priority = TicketPriority.Critical,
            Status = TicketStatus.Open,
            CustomerId = customer.Id,
            CreatedAtUtc = now.AddHours(-5),
            UpdatedAtUtc = now.AddHours(-5),
            ResponseDueAtUtc = now.AddHours(-4),
            ResolutionDueAtUtc = now.AddHours(-1),
            RowVersion = new byte[] { 1, 2, 3, 4 }
        };

        db.Tickets.Add(breachedTicket);
        await db.SaveChangesAsync();

        var processor = new SlaCheckProcessor(
            db,
            new SlaCalculator(),
            NullLogger<SlaCheckProcessor>.Instance);

        var firstRun = await processor.CheckSlaAsync();
        Assert.Equal(2, firstRun.NewBreachesCount); // Response + Resolution

        var updated = await db.Tickets.SingleAsync();
        Assert.True(updated.IsResponseOverdue);
        Assert.True(updated.IsResolutionOverdue);
        Assert.True(updated.IsOverdue);

        var systemAudits = await db.AuditLogs.Where(a => a.ActorRole == "System").ToListAsync();
        Assert.Equal(2, systemAudits.Count);
        Assert.Contains(systemAudits, a => a.Action == "ResponseSlaBreached");
        Assert.Contains(systemAudits, a => a.Action == "ResolutionSlaBreached");

        // Second tick must be idempotent (no duplicate breaches)
        var secondRun = await processor.CheckSlaAsync();
        Assert.Equal(0, secondRun.NewBreachesCount);
    }
}
