
using Microsoft.AspNetCore.Identity;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Wacloud.Data;

namespace Wacloud.Data.Seed;

public static class DbSeeder
{
    private sealed record SeedUser(
     string FullName,
     string Email,
     string Role,
     string TemporaryPassword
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

        // 1. Create system roles if they don't exist.
        foreach (var role in Enum.GetNames<UserRole>())
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(
                    new IdentityRole(role));

                if (!result.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Could not create role {role}: " +
                        string.Join(", ", result.Errors.Select(e => e.Description)));
                }
            }
        }

        // 2. Define development accounts.
        var seedUsers = new List<SeedUser>
{
    new(
        "WACLOUD Administrator",
        "admin@wacloud.local",
        UserRole.Admin.ToString(),
        "WacloudAdmin@2026"),

    new(
        "Agent One",
        "agent1@wacloud.local",
        UserRole.Agent.ToString(),
        "WacloudAgent1@2026"),

    new(
        "Agent Two",
        "agent2@wacloud.local",
        UserRole.Agent.ToString(),
        "WacloudAgent2@2026"),
new(
    "WACLOUD Supervisor",
    "supervisor@wacloud.local",
    UserRole.Supervisor.ToString(),
    "WacloudSupervisor@2026"),

    new(
        "Customer One",
        "customer1@wacloud.local",
        UserRole.Customer.ToString(),
        "WacloudCustomer1@2026"),

    new(
        "Customer Two",
        "customer2@wacloud.local",
        UserRole.Customer.ToString(),
        "WacloudCustomer2@2026")
};

        // 3. Create development accounts and assign roles.
        foreach (var seedUser in seedUsers)
        {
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
                    MustChangePassword = true,
                    CreatedAtUtc = DateTime.UtcNow
                };

                var createResult = await userManager.CreateAsync(
                    user,
                    seedUser.TemporaryPassword);

                if (!createResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Could not create {seedUser.Email}: " +
                        string.Join(", ",
                            createResult.Errors.Select(e => e.Description)));
                }
            }

            // Assign the required role if it is missing.
            if (!await userManager.IsInRoleAsync(user, seedUser.Role))
            {
                var roleResult = await userManager.AddToRoleAsync(
                    user,
                    seedUser.Role);

                if (!roleResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Could not assign role {seedUser.Role}: " +
                        string.Join(", ",
                            roleResult.Errors.Select(e => e.Description)));
                }
            }
        }

        // 4. Seed sample support tickets.
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var customerOne = await userManager.FindByEmailAsync("customer1@wacloud.local");
        var customerTwo = await userManager.FindByEmailAsync("customer2@wacloud.local");
        var agentOne = await userManager.FindByEmailAsync("agent1@wacloud.local");
        var agentTwo = await userManager.FindByEmailAsync("agent2@wacloud.local");

        if (customerOne is null || customerTwo is null ||
            agentOne is null || agentTwo is null)
        {
            throw new InvalidOperationException(
                "Required sample users were not found.");
        }

        var now = DateTime.UtcNow;

        var sampleTickets = new List<Ticket>
        {
            new()
            {
                TicketNumber = "WAC-2026-0001",
                Subject = "Unable to access customer portal",
                Description = "The customer cannot log in to the support portal.",
                CustomerReference = "CUS-001",
                CustomerPhone = "+256700000001",
                Category = "Account Access",
                Priority = TicketPriority.High,
                Status = TicketStatus.Open,
                CustomerId = customerOne.Id,
                CreatedAtUtc = now.AddHours(-2),
                UpdatedAtUtc = now.AddHours(-2)
            },
            new()
            {
                TicketNumber = "WAC-2026-0002",
                Subject = "Payment confirmation missing",
                Description = "Payment was made but confirmation has not been received.",
                CustomerReference = "CUS-002",
                CustomerPhone = "+256700000002",
                Category = "Payments",
                Priority = TicketPriority.Critical,
                Status = TicketStatus.InProgress,
                CustomerId = customerTwo.Id,
                AssignedAgentId = agentOne.Id,
                CreatedAtUtc = now.AddHours(-3),
                UpdatedAtUtc = now.AddMinutes(-30),
                FirstRespondedAtUtc = now.AddHours(-2)
            },
            new()
            {
                TicketNumber = "WAC-2026-0003",
                Subject = "Request for account information",
                Description = "Customer needs clarification about their account details.",
                CustomerReference = "CUS-003",
                CustomerPhone = "+256700000003",
                Category = "General Support",
                Priority = TicketPriority.Medium,
                Status = TicketStatus.Pending,
                CustomerId = customerOne.Id,
                AssignedAgentId = agentTwo.Id,
                CreatedAtUtc = now.AddHours(-8),
                UpdatedAtUtc = now.AddHours(-1),
                FirstRespondedAtUtc = now.AddHours(-7)
            },
            new()
            {
                TicketNumber = "WAC-2026-0004",
                Subject = "Incorrect contact details",
                Description = "Customer requested correction of their contact information.",
                CustomerReference = "CUS-004",
                CustomerPhone = "+256700000004",
                Category = "Account Management",
                Priority = TicketPriority.Low,
                Status = TicketStatus.Resolved,
                CustomerId = customerTwo.Id,
                AssignedAgentId = agentOne.Id,
                CreatedAtUtc = now.AddDays(-1),
                UpdatedAtUtc = now.AddHours(-20),
                FirstRespondedAtUtc = now.AddHours(-23),
                ResolvedAtUtc = now.AddHours(-20)
            }
        };

        foreach (var ticket in sampleTickets)
        {
            // Prevent duplicate tickets when the application restarts.
            if (await db.Tickets.AnyAsync(
                t => t.TicketNumber == ticket.TicketNumber))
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

            ticket.ResponseDueAtUtc =
                ticket.CreatedAtUtc.AddHours(responseHours);

            ticket.ResolutionDueAtUtc =
                ticket.CreatedAtUtc.AddHours(resolutionHours);

            await db.Tickets.AddAsync(ticket);
            await db.SaveChangesAsync();

            // Every ticket starts with an Open status history entry.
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

            if (ticket.AssignedAgentId is not null)
            {
                history.Add(new TicketStatusHistory
                {
                    TicketId = ticket.Id,
                    OldStatus = TicketStatus.Open,
                    NewStatus = TicketStatus.InProgress,
                    ChangedById = ticket.AssignedAgentId,
                    Reason = "Ticket claimed by an agent.",
                    ChangedAtUtc = ticket.CreatedAtUtc.AddMinutes(30)
                });
            }

            if (ticket.Status == TicketStatus.Pending)
            {
                history.Add(new TicketStatusHistory
                {
                    TicketId = ticket.Id,
                    OldStatus = TicketStatus.InProgress,
                    NewStatus = TicketStatus.Pending,
                    ChangedById = ticket.AssignedAgentId!,
                    Reason = "Awaiting customer feedback.",
                    ChangedAtUtc = ticket.UpdatedAtUtc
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
                    Reason = "Issue resolved by support agent.",
                    ChangedAtUtc = ticket.ResolvedAtUtc!.Value
                });
            }

            await db.TicketStatusHistories.AddRangeAsync(history);
            await db.SaveChangesAsync();

        }

    }
}
