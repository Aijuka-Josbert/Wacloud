using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;

namespace Wacloud.Data.Seed;

public static class DbSeeder
{
    private sealed record SeedUser(
        string FullName,
        string Email,
        string Role,
        string ConfigKey,
        string DevDefaultPassword
    );

    public static async Task SeedAsync(
        IServiceProvider services,
        IConfiguration configuration)
    {
        using var scope = services.CreateScope();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole>>();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        var logger = scope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("DbSeeder");

        // 1. Create system roles if they don't exist.
        foreach (var role in Enum.GetNames<UserRole>())
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(role));
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Could not create role {role}: " +
                        string.Join(", ", result.Errors.Select(e => e.Description)));
                }
            }
        }

        // 2. Define local/development accounts (passwords loaded from User Secrets / env vars when present).
        var requireInitialPasswordChange = configuration.GetValue("SeedUsers:RequirePasswordChange", false);

        var seedUsers = new List<SeedUser>
        {
            new("WACLOUD Administrator", "admin@wacloud.local", UserRole.Admin.ToString(), "SeedUsers:AdminPassword", "WacloudAdmin@2026"),
            new("Agent One", "agent1@wacloud.local", UserRole.Agent.ToString(), "SeedUsers:Agent1Password", "WacloudAgent1@2026"),
            new("Agent Two", "agent2@wacloud.local", UserRole.Agent.ToString(), "SeedUsers:Agent2Password", "WacloudAgent2@2026"),
            new("Customer One", "customer1@wacloud.local", UserRole.Customer.ToString(), "SeedUsers:Customer1Password", "WacloudCustomer1@2026"),
            new("Customer Two", "customer2@wacloud.local", UserRole.Customer.ToString(), "SeedUsers:Customer2Password", "WacloudCustomer2@2026")
        };

        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 2b. Safely retire any legacy Supervisor role / seed account from earlier local databases.
        if (await roleManager.RoleExistsAsync("Supervisor"))
        {
            var legacyUsers = await userManager.GetUsersInRoleAsync("Supervisor");
            foreach (var legacyUser in legacyUsers)
            {
                await userManager.RemoveFromRoleAsync(legacyUser, "Supervisor");

                if (string.Equals(legacyUser.Email, "supervisor@wacloud.local", StringComparison.OrdinalIgnoreCase))
                {
                    var hasLinkedData =
                        await db.Tickets.AnyAsync(t => t.CustomerId == legacyUser.Id || t.AssignedAgentId == legacyUser.Id) ||
                        await db.TicketInteractions.AnyAsync(i => i.AgentId == legacyUser.Id) ||
                        await db.TicketStatusHistories.AnyAsync(h => h.ChangedById == legacyUser.Id);

                    if (!hasLinkedData)
                    {
                        await userManager.DeleteAsync(legacyUser);
                    }
                    else
                    {
                        await userManager.AddToRoleAsync(legacyUser, UserRole.Admin.ToString());
                    }
                }
                else if (!await userManager.IsInRoleAsync(legacyUser, UserRole.Admin.ToString()))
                {
                    await userManager.AddToRoleAsync(legacyUser, UserRole.Admin.ToString());
                }
            }

            var legacyRole = await roleManager.FindByNameAsync("Supervisor");
            if (legacyRole is not null)
            {
                await roleManager.DeleteAsync(legacyRole);
            }
        }

        // 3. Create development accounts and assign roles.
        foreach (var seedUser in seedUsers)
        {
            var password = configuration[seedUser.ConfigKey];
            if (string.IsNullOrWhiteSpace(password))
            {
                password = seedUser.DevDefaultPassword;
            }

            var user = await userManager.FindByEmailAsync(seedUser.Email);

            if (user is null)
            {
                user = new ApplicationUser
                {
                    FullName = seedUser.FullName,
                    UserName = seedUser.Email,
                    Email = seedUser.Email,
                    EmailConfirmed = true,
                    IsActive = true,
                    MustChangePassword = requireInitialPasswordChange,
                    CreatedAtUtc = DateTime.UtcNow
                };

                var createResult = await userManager.CreateAsync(user, password);
                if (!createResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Could not create {seedUser.Email}: " +
                        string.Join(", ", createResult.Errors.Select(e => e.Description)));
                }
            }

            if (!await userManager.IsInRoleAsync(user, seedUser.Role))
            {
                var roleResult = await userManager.AddToRoleAsync(user, seedUser.Role);
                if (!roleResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Could not assign role {seedUser.Role}: " +
                        string.Join(", ", roleResult.Errors.Select(e => e.Description)));
                }
            }
        }

        // 4. Seed sample support tickets.
        var customerOne = await userManager.FindByEmailAsync("customer1@wacloud.local");
        var customerTwo = await userManager.FindByEmailAsync("customer2@wacloud.local");
        var agentOne = await userManager.FindByEmailAsync("agent1@wacloud.local");
        var agentTwo = await userManager.FindByEmailAsync("agent2@wacloud.local");
        var adminUser = await userManager.FindByEmailAsync("admin@wacloud.local");

        if (customerOne is null || customerTwo is null ||
            agentOne is null || agentTwo is null || adminUser is null)
        {
            throw new InvalidOperationException("Required sample users were not found.");
        }

        var now = DateTime.UtcNow;

        var sampleTickets = new List<Ticket>
        {
            new()
            {
                TicketNumber = "WAC-2026-0001",
                Subject = "Unable to access customer ERP portal",
                Description = "The customer cannot log in to the support portal after password reset.",
                CustomerReference = "CUS-001",
                CustomerPhone = "+256700000001",
                Category = "Technical",
                Priority = TicketPriority.High,
                Status = TicketStatus.Open,
                CustomerId = customerOne.Id,
                CreatedAtUtc = now.AddHours(-2),
                UpdatedAtUtc = now.AddHours(-2)
            },
            new()
            {
                TicketNumber = "WAC-2026-0002",
                Subject = "Invoice payment confirmation missing",
                Description = "Enterprise cloud hosting invoice payment was made via bank transfer but confirmation has not been received.",
                CustomerReference = "CUS-002",
                CustomerPhone = "+256700000002",
                Category = "Billing",
                Priority = TicketPriority.Critical,
                Status = TicketStatus.InProgress,
                CustomerId = customerTwo.Id,
                AssignedAgentId = agentOne.Id,
                CreatedAtUtc = now.AddHours(-5),
                UpdatedAtUtc = now.AddMinutes(-30),
                FirstRespondedAtUtc = now.AddHours(-4)
            },
            new()
            {
                TicketNumber = "WAC-2026-0003",
                Subject = "Cloud VM intermittent latency in Kampala region",
                Description = "Production ERP virtual machine experiences packet drops during peak morning hours.",
                CustomerReference = "CUS-003",
                CustomerPhone = "+256700000003",
                Category = "Technical",
                Priority = TicketPriority.Critical,
                Status = TicketStatus.Escalated,
                CustomerId = customerOne.Id,
                AssignedAgentId = agentTwo.Id,
                CreatedAtUtc = now.AddHours(-3),
                UpdatedAtUtc = now.AddMinutes(-45),
                FirstRespondedAtUtc = now.AddHours(-2)
            },
            new()
            {
                TicketNumber = "WAC-2026-0004",
                Subject = "Request for updated billing contact details",
                Description = "Customer requested correction of their billing phone number and primary email.",
                CustomerReference = "CUS-004",
                CustomerPhone = "+256700000004",
                Category = "General Inquiry",
                Priority = TicketPriority.Low,
                Status = TicketStatus.Resolved,
                CustomerId = customerTwo.Id,
                AssignedAgentId = agentOne.Id,
                CreatedAtUtc = now.AddDays(-1),
                UpdatedAtUtc = now.AddHours(-20),
                FirstRespondedAtUtc = now.AddHours(-23),
                ResolvedAtUtc = now.AddHours(-20)
            },
            new()
            {
                TicketNumber = "WAC-2026-0005",
                Subject = "Annual license renewal inquiry",
                Description = "Customer inquired about multi-seat ERP licensing tiers for 2027.",
                CustomerReference = "CUS-005",
                CustomerPhone = "+256700000005",
                Category = "Billing",
                Priority = TicketPriority.Medium,
                Status = TicketStatus.Open,
                CustomerId = customerOne.Id,
                CreatedAtUtc = now.AddHours(-1),
                UpdatedAtUtc = now.AddHours(-1)
            }
        };

        var seededCount = 0;

        foreach (var ticket in sampleTickets)
        {
            if (await db.Tickets.AnyAsync(t => t.TicketNumber == ticket.TicketNumber))
            {
                continue;
            }

            var (responseHours, resolutionHours) = ticket.Priority switch
            {
                TicketPriority.Critical => (1, 4),
                TicketPriority.High => (4, 8),
                TicketPriority.Medium => (8, 24),
                TicketPriority.Low => (24, 72),
                _ => (8, 24)
            };

            ticket.ResponseDueAtUtc = ticket.CreatedAtUtc.AddHours(responseHours);
            ticket.ResolutionDueAtUtc = ticket.CreatedAtUtc.AddHours(resolutionHours);

            if (ticket.FirstRespondedAtUtc is null && now >= ticket.ResponseDueAtUtc)
            {
                ticket.IsResponseOverdue = true;
                ticket.IsOverdue = true;
            }

            if (ticket.ResolvedAtUtc is null &&
                ticket.Status is not (TicketStatus.Resolved or TicketStatus.Closed) &&
                now >= ticket.ResolutionDueAtUtc)
            {
                ticket.IsResolutionOverdue = true;
                ticket.IsOverdue = true;
            }

            await db.Tickets.AddAsync(ticket);
            await db.SaveChangesAsync();
            seededCount++;

            var history = new List<TicketStatusHistory>
            {
                new()
                {
                    TicketId = ticket.Id,
                    OldStatus = null,
                    NewStatus = TicketStatus.Open,
                    ChangedById = ticket.CustomerId,
                    Reason = "Ticket created.",
                    ChangedAtUtc = ticket.CreatedAtUtc
                }
            };

            var audits = new List<AuditLog>
            {
                new()
                {
                    EntityType = "Ticket",
                    EntityId = ticket.Id.ToString(),
                    Action = "TicketCreated",
                    ActorId = ticket.CustomerId,
                    ActorRole = UserRole.Customer.ToString(),
                    OldValue = null,
                    NewValue = $"{ticket.TicketNumber} | Priority={ticket.Priority} | Category={ticket.Category}",
                    CreatedAtUtc = ticket.CreatedAtUtc
                }
            };

            if (ticket.AssignedAgentId is not null)
            {
                history.Add(new TicketStatusHistory
                {
                    TicketId = ticket.Id,
                    OldStatus = TicketStatus.Open,
                    NewStatus = TicketStatus.InProgress,
                    ChangedById = ticket.AssignedAgentId,
                    Reason = "Ticket claimed by support agent.",
                    ChangedAtUtc = ticket.CreatedAtUtc.AddMinutes(30)
                });

                audits.Add(new AuditLog
                {
                    EntityType = "Ticket",
                    EntityId = ticket.Id.ToString(),
                    Action = "TicketClaimed",
                    ActorId = ticket.AssignedAgentId,
                    ActorRole = UserRole.Agent.ToString(),
                    OldValue = "Unassigned",
                    NewValue = ticket.AssignedAgentId == agentOne.Id ? agentOne.FullName : agentTwo.FullName,
                    CreatedAtUtc = ticket.CreatedAtUtc.AddMinutes(30)
                });
            }

            if (ticket.Status == TicketStatus.Escalated)
            {
                history.Add(new TicketStatusHistory
                {
                    TicketId = ticket.Id,
                    OldStatus = TicketStatus.InProgress,
                    NewStatus = TicketStatus.Escalated,
                    ChangedById = ticket.AssignedAgentId!,
                    Reason = "Escalated to Tier-2 cloud network engineering.",
                    ChangedAtUtc = ticket.UpdatedAtUtc
                });

                audits.Add(new AuditLog
                {
                    EntityType = "Ticket",
                    EntityId = ticket.Id.ToString(),
                    Action = "TicketEscalated",
                    ActorId = ticket.AssignedAgentId,
                    ActorRole = UserRole.Agent.ToString(),
                    OldValue = TicketStatus.InProgress.ToString(),
                    NewValue = "Escalated - Escalated to Tier-2 cloud network engineering.",
                    CreatedAtUtc = ticket.UpdatedAtUtc
                });

                db.TicketInteractions.Add(new TicketInteraction
                {
                    TicketId = ticket.Id,
                    AgentId = ticket.AssignedAgentId!,
                    Channel = "Inbound Call",
                    Notes = "Customer called reporting elevated ERP response times across 12 workstations.",
                    Outcome = "Collected traceroute logs and escalated to Tier-2.",
                    DurationMinutes = 14,
                    CreatedAtUtc = ticket.UpdatedAtUtc.AddMinutes(-5)
                });
            }

            if (ticket.Status == TicketStatus.Resolved)
            {
                history.Add(new TicketStatusHistory
                {
                    TicketId = ticket.Id,
                    OldStatus = TicketStatus.InProgress,
                    NewStatus = TicketStatus.Resolved,
                    ChangedById = ticket.AssignedAgentId!,
                    Reason = "Updated billing contact details and verified with customer.",
                    ChangedAtUtc = ticket.ResolvedAtUtc!.Value
                });

                audits.Add(new AuditLog
                {
                    EntityType = "Ticket",
                    EntityId = ticket.Id.ToString(),
                    Action = "StatusChanged",
                    ActorId = ticket.AssignedAgentId,
                    ActorRole = UserRole.Agent.ToString(),
                    OldValue = TicketStatus.InProgress.ToString(),
                    NewValue = "Resolved - Updated billing contact details and verified with customer.",
                    CreatedAtUtc = ticket.ResolvedAtUtc!.Value
                });
            }

            if (ticket.IsOverdue)
            {
                audits.Add(new AuditLog
                {
                    EntityType = "Ticket",
                    EntityId = ticket.Id.ToString(),
                    Action = ticket.IsResolutionOverdue ? "ResolutionSlaBreached" : "ResponseSlaBreached",
                    ActorId = null,
                    ActorRole = "System",
                    OldValue = "IsOverdue=false",
                    NewValue = "IsOverdue=true",
                    CreatedAtUtc = now
                });
            }

            await db.TicketStatusHistories.AddRangeAsync(history);
            await db.AuditLogs.AddRangeAsync(audits);
            await db.SaveChangesAsync();
        }

        if (seededCount > 0)
        {
            logger.LogInformation("Seeded {Count} sample support ticket(s).", seededCount);
        }
    }
}
