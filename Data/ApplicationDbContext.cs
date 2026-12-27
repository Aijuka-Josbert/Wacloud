
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;

namespace Wacloud.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole, string>
{
    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Ticket> Tickets => Set<Ticket>();

    public DbSet<TicketInteraction> TicketInteractions => Set<TicketInteraction>();

    public DbSet<TicketStatusHistory> TicketStatusHistories => Set<TicketStatusHistory>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Atomic SQL Server sequence for concurrency-safe ticket numbers
        builder.HasSequence<int>("TicketNumberSequence", schema: "dbo")
            .StartsAt(100)
            .IncrementsBy(1);

        // APPLICATION USER
        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(u => u.FullName)
                .HasMaxLength(150)
                .IsRequired();

            entity.HasMany(u => u.CreatedTickets)
                .WithOne(t => t.Customer)
                .HasForeignKey(t => t.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(u => u.AssignedTickets)
                .WithOne(t => t.AssignedAgent)
                .HasForeignKey(t => t.AssignedAgentId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(u => u.MustChangePassword)
                 .HasDefaultValue(true);
        });

        // TICKET
        builder.Entity<Ticket>(entity =>
        {
            entity.HasKey(t => t.Id);

            entity.Property(t => t.TicketNumber)
                .HasMaxLength(30)
                .IsRequired();

            entity.HasIndex(t => t.TicketNumber)
                .IsUnique();

            entity.Property(t => t.Subject)
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(t => t.Description)
                .HasMaxLength(4000)
                .IsRequired();

            entity.Property(t => t.CustomerReference)
                .HasMaxLength(100);

            entity.Property(t => t.CustomerPhone)
                .HasMaxLength(30);

            entity.Property(t => t.Category)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(t => t.Priority)
                .HasConversion<int>();

            entity.Property(t => t.Status)
                .HasConversion<int>();

            entity.Property(t => t.RowVersion)
                .IsRowVersion();

            entity.HasIndex(t => t.Status);

            entity.HasIndex(t => t.Priority);

            entity.HasIndex(t => t.IsOverdue);

            entity.HasIndex(t => t.AssignedAgentId);

            entity.HasIndex(t => new
            {
                t.AssignedAgentId,
                t.Status
            });
        });

        // TICKET INTERACTIONS
        builder.Entity<TicketInteraction>(entity =>
        {
            entity.HasKey(i => i.Id);

            entity.Property(i => i.Channel)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(i => i.Notes)
                .HasMaxLength(2000)
                .IsRequired();

            entity.Property(i => i.Outcome)
                .HasMaxLength(500)
                .IsRequired();

            entity.HasOne(i => i.Ticket)
                .WithMany()
                .HasForeignKey(i => i.TicketId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(i => i.Agent)
                .WithMany(u => u.Interactions)
                .HasForeignKey(i => i.AgentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // TICKET STATUS HISTORY
        builder.Entity<TicketStatusHistory>(entity =>
        {
            entity.HasKey(h => h.Id);

            entity.Property(h => h.OldStatus)
                .HasConversion<int?>();

            entity.Property(h => h.NewStatus)
                .HasConversion<int>();

            entity.Property(h => h.Reason)
                .HasMaxLength(500);

            entity.HasOne(h => h.Ticket)
                .WithMany()
                .HasForeignKey(h => h.TicketId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(h => h.ChangedBy)
                .WithMany(u => u.StatusChanges)
                .HasForeignKey(h => h.ChangedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // AUDIT LOG
        builder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(a => a.Id);

            entity.Property(a => a.EntityType)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(a => a.EntityId)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(a => a.Action)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(a => a.ActorRole)
                .HasMaxLength(50)
                .IsRequired();

            entity.HasIndex(a => new
            {
                a.EntityType,
                a.EntityId
            });

            entity.HasIndex(a => a.CreatedAtUtc);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnforceAuditLogImmutability();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnforceAuditLogImmutability();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnforceAuditLogImmutability()
    {
        var invalidAuditEntries = ChangeTracker.Entries<AuditLog>()
            .Where(e => e.State is EntityState.Modified or EntityState.Deleted)
            .ToList();

        if (invalidAuditEntries.Count > 0)
        {
            throw new InvalidOperationException(
                "Audit logs are immutable and cannot be modified or deleted.");
        }
    }
}
