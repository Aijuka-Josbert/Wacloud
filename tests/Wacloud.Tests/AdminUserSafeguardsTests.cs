using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Wacloud.Controllers;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Core.Interfaces;
using Wacloud.Data;
using Wacloud.Models.ViewModels;
using Wacloud.Services;
using Xunit;

namespace Wacloud.Tests;

public class AdminUserSafeguardsTests
{
    private static ServiceProvider BuildProvider(string dbName)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(opt =>
        {
            opt.UseInMemoryDatabase(dbName);
            opt.ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));
        });
        services.AddIdentity<ApplicationUser, IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<TicketNumberGenerator>();
        services.AddSingleton<SlaCalculator>();
        services.AddSingleton<ITicketWorkflowValidator, TicketWorkflowValidator>();
        services.AddScoped<ITicketService, TicketService>();
        return services.BuildServiceProvider();
    }

    private static AdminController CreateController(ServiceProvider provider, string actingAdminId)
    {
        var controller = new AdminController(
            provider.GetRequiredService<ApplicationDbContext>(),
            provider.GetRequiredService<UserManager<ApplicationUser>>(),
            provider.GetRequiredService<RoleManager<IdentityRole>>(),
            provider.GetRequiredService<ITicketService>(),
            provider.GetRequiredService<IAuditService>());

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, actingAdminId),
                new Claim(ClaimTypes.Role, UserRole.Admin.ToString())
            }, "TestAuth"))
        };

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new FakeTempDataProvider());
        return controller;
    }

    [Fact]
    public async Task ToggleUserStatus_BlocksDeactivatingLastActiveAdmin()
    {
        await using var provider = BuildProvider(nameof(ToggleUserStatus_BlocksDeactivatingLastActiveAdmin));
        var roleManager = provider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();

        await roleManager.CreateAsync(new IdentityRole(UserRole.Admin.ToString()));

        var onlyActiveAdmin = new ApplicationUser
        {
            FullName = "Sole Active Admin",
            UserName = "soleadmin@wacloud.local",
            Email = "soleadmin@wacloud.local",
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };
        await userManager.CreateAsync(onlyActiveAdmin, "WacloudAdmin@2026");
        await userManager.AddToRoleAsync(onlyActiveAdmin, UserRole.Admin.ToString());

        // Simulate another admin identity attempting to deactivate the sole active admin
        var controller = CreateController(provider, "other-admin-id");
        var result = await controller.ToggleUserStatus(onlyActiveAdmin.Id, CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Contains("last active administrator", controller.TempData["Error"]?.ToString(), StringComparison.OrdinalIgnoreCase);

        var reloaded = await userManager.FindByIdAsync(onlyActiveAdmin.Id);
        Assert.True(reloaded!.IsActive);
    }

    [Fact]
    public async Task CreateUser_RollsBackUserCreationWhenRoleAssignmentFails()
    {
        await using var provider = BuildProvider(nameof(CreateUser_RollsBackUserCreationWhenRoleAssignmentFails));
        var roleManager = provider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = provider.GetRequiredService<ApplicationDbContext>();

        await roleManager.CreateAsync(new IdentityRole(UserRole.Agent.ToString()));

        // Use a custom UserManager whose AddToRoleAsync fails to verify rollback behavior
        var failingUserManager = new FailingRoleUserManager(
            provider.GetRequiredService<IUserStore<ApplicationUser>>(),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<IdentityOptions>>(),
            provider.GetRequiredService<IPasswordHasher<ApplicationUser>>(),
            provider.GetServices<IUserValidator<ApplicationUser>>(),
            provider.GetServices<IPasswordValidator<ApplicationUser>>(),
            provider.GetRequiredService<ILookupNormalizer>(),
            provider.GetRequiredService<IdentityErrorDescriber>(),
            provider,
            provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<UserManager<ApplicationUser>>>());

        var controller = new AdminController(
            db,
            failingUserManager,
            roleManager,
            provider.GetRequiredService<ITicketService>(),
            provider.GetRequiredService<IAuditService>());

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "admin-1"),
                new Claim(ClaimTypes.Role, UserRole.Admin.ToString())
            }, "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new FakeTempDataProvider());

        var viewResult = await controller.CreateUser(new CreateUserViewModel
        {
            FullName = "Rollback Test Agent",
            Email = "rollback.agent@wacloud.local",
            Role = UserRole.Agent.ToString(),
            TemporaryPassword = "TempPassword@2026"
        }, CancellationToken.None);

        Assert.IsType<ViewResult>(viewResult);
        Assert.False(controller.ModelState.IsValid);

        // User must have been rolled back and deleted; zero audit entries written
        Assert.Null(await userManager.FindByEmailAsync("rollback.agent@wacloud.local"));
        Assert.Empty(await db.AuditLogs.ToListAsync());
    }

    private sealed class FailingRoleUserManager : UserManager<ApplicationUser>
    {
        public FailingRoleUserManager(
            IUserStore<ApplicationUser> store,
            Microsoft.Extensions.Options.IOptions<IdentityOptions> optionsAccessor,
            IPasswordHasher<ApplicationUser> passwordHasher,
            IEnumerable<IUserValidator<ApplicationUser>> userValidators,
            IEnumerable<IPasswordValidator<ApplicationUser>> passwordValidators,
            ILookupNormalizer keyNormalizer,
            IdentityErrorDescriber errors,
            IServiceProvider services,
            Microsoft.Extensions.Logging.ILogger<UserManager<ApplicationUser>> logger)
            : base(store, optionsAccessor, passwordHasher, userValidators, passwordValidators, keyNormalizer, errors, services, logger)
        {
        }

        public override Task<IdentityResult> AddToRoleAsync(ApplicationUser user, string role) =>
            Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Code = "RoleAssignFailed",
                Description = "Simulated role assignment failure."
            }));
    }

    private sealed class FakeTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
