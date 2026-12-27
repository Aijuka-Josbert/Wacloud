using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Wacloud.Data;

namespace Wacloud.Tests;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"WacloudTestDb_{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Server=unused;Database=unused;",
                ["Jwt:Key"] = "Wacloud_Integration_Test_Signing_Key_At_Least_32_Chars_Long_2026!",
                ["Jwt:Issuer"] = "WacloudSupportApi",
                ["Jwt:Audience"] = "WacloudSupportClients",
                ["Jwt:ExpiryMinutes"] = "60",
                ["SlaMonitoring:Enabled"] = "false",
                ["HttpsRedirection:Enabled"] = "false",
                ["Database:AutoMigrate"] = "false",
                ["Database:SeedOnStartup"] = "true",
                ["RateLimiting:ApiPermitLimit"] = "500",
                ["RateLimiting:ApiWindowSeconds"] = "60",
                ["RateLimiting:AuthPermitLimit"] = "100",
                ["RateLimiting:AuthWindowSeconds"] = "60",
                ["SeedUsers:RequirePasswordChange"] = "false",
                ["SeedUsers:AdminPassword"] = "WacloudAdmin@2026",
                ["SeedUsers:Agent1Password"] = "WacloudAgent1@2026",
                ["SeedUsers:Agent2Password"] = "WacloudAgent2@2026",
                ["SeedUsers:Customer1Password"] = "WacloudCustomer1@2026",
                ["SeedUsers:Customer2Password"] = "WacloudCustomer2@2026"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();

            services.AddDbContext<ApplicationDbContext>(options =>
            {
                options.UseInMemoryDatabase(_dbName);
                options.ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));
            });
        });
    }
}
