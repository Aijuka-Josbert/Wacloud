using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Wacloud.Tests;

public class ApiIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public ApiIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
    }

    private async Task<string> LoginAndGetTokenAsync(string email, string password)
    {
        var response = await _client.PostAsJsonAsync("/api/auth/token", new
        {
            email,
            password
        });
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("accessToken").GetString()!;
    }

    private HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string url, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        return request;
    }

    [Fact]
    public async Task HealthEndpoint_Returns200HealthyWithDatabaseCheck()
    {
        var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Healthy", body);
        Assert.Contains("sqlserver", body);
    }

    [Fact]
    public async Task SwaggerOpenApiJson_IsAvailable()
    {
        var response = await _client.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("WACLOUD Support Ticket", body);
    }

    [Fact]
    public async Task UnauthenticatedApiRequest_Returns401NotRedirect()
    {
        var response = await _client.GetAsync("/api/tickets");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AuditLogsEndpoint_EnforcesAdminOnlyRbac()
    {
        var customerToken = await LoginAndGetTokenAsync("customer1@wacloud.local", "WacloudCustomer1@2026");
        var agentToken = await LoginAndGetTokenAsync("agent1@wacloud.local", "WacloudAgent1@2026");
        var adminToken = await LoginAndGetTokenAsync("admin@wacloud.local", "WacloudAdmin@2026");

        var customerResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, "/api/audit-logs", customerToken));
        Assert.Equal(HttpStatusCode.Forbidden, customerResp.StatusCode);

        var agentResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, "/api/audit-logs", agentToken));
        Assert.Equal(HttpStatusCode.Forbidden, agentResp.StatusCode);

        var adminResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, "/api/audit-logs", adminToken));
        Assert.Equal(HttpStatusCode.OK, adminResp.StatusCode);
    }

    [Fact]
    public async Task EndToEndTicketLifecycle_EnforcesRbacWorkflowAndImmutableAuditTrail()
    {
        var customer1Token = await LoginAndGetTokenAsync("customer1@wacloud.local", "WacloudCustomer1@2026");
        var customer2Token = await LoginAndGetTokenAsync("customer2@wacloud.local", "WacloudCustomer2@2026");
        var agent1Token = await LoginAndGetTokenAsync("agent1@wacloud.local", "WacloudAgent1@2026");
        var adminToken = await LoginAndGetTokenAsync("admin@wacloud.local", "WacloudAdmin@2026");

        // 1. Customer 1 creates a ticket (201 Created)
        var createResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Post, "/api/tickets", customer1Token, new
        {
            subject = "ERP invoice export timing out",
            description = "Monthly invoice export returns timeout error after 30 seconds.",
            category = "Technical",
            priority = "Medium",
            customerReference = "CUS-E2E",
            customerPhone = "+256704664596"
        }));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

        using var createDoc = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync());
        var ticketId = createDoc.RootElement.GetProperty("data").GetProperty("id").GetInt32();

        // 2. Customer 2 CANNOT view Customer 1's ticket (404)
        var otherCustomerResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, $"/api/tickets/{ticketId}", customer2Token));
        Assert.Equal(HttpStatusCode.NotFound, otherCustomerResp.StatusCode);

        // 3. Agent 1 claims the ticket (200 OK)
        var claimResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Post, $"/api/tickets/{ticketId}/claim", agent1Token));
        Assert.Equal(HttpStatusCode.OK, claimResp.StatusCode);

        // 4. Agent 1 logs a call interaction (201 Created)
        var callResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Post, $"/api/tickets/{ticketId}/interactions", agent1Token, new
        {
            channel = "Inbound Call",
            notes = "Verified timeout occurs only on Q4 consolidated ledger export.",
            outcome = "Escalating priority and status for engineering review.",
            durationMinutes = 12
        }));
        Assert.Equal(HttpStatusCode.Created, callResp.StatusCode);

        // 5. Agent 1 escalates priority Medium -> High (200 OK)
        var escalatePriorityResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Patch, $"/api/tickets/{ticketId}/escalate-priority", agent1Token, new
        {
            newPriority = "High",
            reason = "Blocking month-end financial reporting for enterprise client."
        }));
        Assert.Equal(HttpStatusCode.OK, escalatePriorityResp.StatusCode);

        // 6. Agent 1 moves status InProgress -> Escalated -> Resolved (200 OK)
        var escalateStatusResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Patch, $"/api/tickets/{ticketId}/status", agent1Token, new
        {
            newStatus = "Escalated",
            reason = "Escalated to database performance team for index tuning."
        }));
        Assert.Equal(HttpStatusCode.OK, escalateStatusResp.StatusCode);

        var resolveResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Patch, $"/api/tickets/{ticketId}/status", agent1Token, new
        {
            newStatus = "Resolved",
            reason = "Added covering index on invoice ledger; export now runs in 1.8s."
        }));
        Assert.Equal(HttpStatusCode.OK, resolveResp.StatusCode);

        // 7. Agent 1 cannot illegally jump Resolved -> InProgress (400 BadRequest)
        var illegalResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Patch, $"/api/tickets/{ticketId}/status", agent1Token, new
        {
            newStatus = "InProgress",
            reason = "Trying to bypass closed/reopen workflow."
        }));
        Assert.Equal(HttpStatusCode.BadRequest, illegalResp.StatusCode);

        // 8. Admin closes Resolved ticket (200 OK)
        var closeResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Post, $"/api/tickets/{ticketId}/close", adminToken, new
        {
            reason = "Customer confirmed export succeeded without errors."
        }));
        Assert.Equal(HttpStatusCode.OK, closeResp.StatusCode);

        // 9. Admin explicitly reopens Closed ticket (200 OK)
        var reopenResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Post, $"/api/tickets/{ticketId}/reopen", adminToken, new
        {
            reason = "Customer requested CSV format adjustment under same ticket."
        }));
        Assert.Equal(HttpStatusCode.OK, reopenResp.StatusCode);

        // 10. Verify Audit Logs recorded the full immutable trail for this ticket
        var auditResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, $"/api/audit-logs?search={ticketId}&pageSize=50", adminToken));
        Assert.Equal(HttpStatusCode.OK, auditResp.StatusCode);

        var auditJson = await auditResp.Content.ReadAsStringAsync();
        Assert.Contains("TicketCreated", auditJson);
        Assert.Contains("TicketClaimed", auditJson);
        Assert.Contains("InteractionLogged", auditJson);
        Assert.Contains("PriorityEscalated", auditJson);
        Assert.Contains("TicketEscalated", auditJson);
        Assert.Contains("StatusChanged", auditJson);
        Assert.Contains("TicketClosed", auditJson);
        Assert.Contains("TicketReopened", auditJson);
    }

    [Fact]
    public async Task DeleteTicket_EnforcesRbacOwnershipAndWritesImmutableAuditLog()
    {
        var customer1Token = await LoginAndGetTokenAsync("customer1@wacloud.local", "WacloudCustomer1@2026");
        var agent1Token = await LoginAndGetTokenAsync("agent1@wacloud.local", "WacloudAgent1@2026");
        var adminToken = await LoginAndGetTokenAsync("admin@wacloud.local", "WacloudAdmin@2026");

        // Customer creates an unassigned ticket and deletes it immediately (200 OK)
        var createResp1 = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Post, "/api/tickets", customer1Token, new
        {
            subject = "Accidental duplicate ticket",
            description = "Submitted twice by mistake, withdrawing before pickup.",
            category = "General Inquiry",
            priority = "Low"
        }));
        Assert.Equal(HttpStatusCode.Created, createResp1.StatusCode);
        using var doc1 = JsonDocument.Parse(await createResp1.Content.ReadAsStringAsync());
        var ticket1Id = doc1.RootElement.GetProperty("data").GetProperty("id").GetInt32();

        var customerDeleteResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Delete, $"/api/tickets/{ticket1Id}", customer1Token));
        Assert.Equal(HttpStatusCode.OK, customerDeleteResp.StatusCode);

        // Customer creates a second ticket, Agent claims it -> Customer can no longer delete (409), Agent forbidden (403), Admin can delete (200)
        var createResp2 = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Post, "/api/tickets", customer1Token, new
        {
            subject = "Claimed ticket delete test",
            description = "Testing delete permissions after an agent picks up the ticket.",
            category = "Billing",
            priority = "Medium"
        }));
        Assert.Equal(HttpStatusCode.Created, createResp2.StatusCode);
        using var doc2 = JsonDocument.Parse(await createResp2.Content.ReadAsStringAsync());
        var ticket2Id = doc2.RootElement.GetProperty("data").GetProperty("id").GetInt32();

        var claimResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Post, $"/api/tickets/{ticket2Id}/claim", agent1Token));
        Assert.Equal(HttpStatusCode.OK, claimResp.StatusCode);

        var customerBlockedResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Delete, $"/api/tickets/{ticket2Id}", customer1Token));
        Assert.Equal(HttpStatusCode.Conflict, customerBlockedResp.StatusCode);

        var agentBlockedResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Delete, $"/api/tickets/{ticket2Id}", agent1Token));
        Assert.Equal(HttpStatusCode.Forbidden, agentBlockedResp.StatusCode);

        var adminDeleteResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Delete, $"/api/tickets/{ticket2Id}", adminToken));
        Assert.Equal(HttpStatusCode.OK, adminDeleteResp.StatusCode);

        var auditResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, $"/api/audit-logs?action=TicketDeleted&pageSize=20", adminToken));
        Assert.Equal(HttpStatusCode.OK, auditResp.StatusCode);
        var auditJson = await auditResp.Content.ReadAsStringAsync();
        Assert.Contains("TicketDeleted", auditJson);
        Assert.Contains(ticket1Id.ToString(), auditJson);
        Assert.Contains(ticket2Id.ToString(), auditJson);
    }

    [Fact]
    public async Task AssignTicket_IsAdminOnlyAndRecordsAuditTrail()
    {
        var customer1Token = await LoginAndGetTokenAsync("customer1@wacloud.local", "WacloudCustomer1@2026");
        var agent1Token = await LoginAndGetTokenAsync("agent1@wacloud.local", "WacloudAgent1@2026");
        var adminToken = await LoginAndGetTokenAsync("admin@wacloud.local", "WacloudAdmin@2026");

        var createResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Post, "/api/tickets", customer1Token, new
        {
            subject = "Admin assignment verification ticket",
            description = "Verifying Admin-only assignment and reassignment with audit trail.",
            category = "Technical",
            priority = "High"
        }));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        using var created = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync());
        var ticketId = created.RootElement.GetProperty("data").GetProperty("id").GetInt32();

        // Lookup agent1 user ID via /api/auth/me
        var meResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, "/api/auth/me", agent1Token));
        meResp.EnsureSuccessStatusCode();
        using var meDoc = JsonDocument.Parse(await meResp.Content.ReadAsStringAsync());
        var agent1Id = meDoc.RootElement.GetProperty("id").GetString()!;

        // Agent cannot assign tickets (403 Forbidden)
        var agentAssignResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Put, $"/api/tickets/{ticketId}/assign", agent1Token, new
        {
            assignedAgentId = agent1Id
        }));
        Assert.Equal(HttpStatusCode.Forbidden, agentAssignResp.StatusCode);

        // Admin assigns ticket to Agent 1 (200 OK)
        var adminAssignResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Put, $"/api/tickets/{ticketId}/assign", adminToken, new
        {
            assignedAgentId = agent1Id
        }));
        Assert.Equal(HttpStatusCode.OK, adminAssignResp.StatusCode);

        // Admin escalates priority High -> Critical (200 OK)
        var adminEscalateResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Patch, $"/api/tickets/{ticketId}/escalate-priority", adminToken, new
        {
            newPriority = "Critical",
            reason = "Escalated by Admin due to enterprise SLA tier."
        }));
        Assert.Equal(HttpStatusCode.OK, adminEscalateResp.StatusCode);

        // Verify TicketAssigned and PriorityEscalated audit records exist
        var auditResp = await _client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, $"/api/audit-logs?search={ticketId}&pageSize=20", adminToken));
        Assert.Equal(HttpStatusCode.OK, auditResp.StatusCode);
        var auditJson = await auditResp.Content.ReadAsStringAsync();
        Assert.Contains("TicketAssigned", auditJson);
        Assert.Contains("PriorityEscalated", auditJson);
    }

    [Fact]
    public async Task ExistingJwt_IsImmediatelyRejectedWhenAccountIsDeactivated()
    {
        // Use a dedicated factory instance so deactivation does not affect other tests
        await using var isolatedFactory = new CustomWebApplicationFactory();
        using var client = isolatedFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var loginResp = await client.PostAsJsonAsync("/api/auth/token", new
        {
            email = "customer3@wacloud.local",
            password = "WacloudCustomer3@2026"
        });
        loginResp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync());
        var token = doc.RootElement.GetProperty("accessToken").GetString()!;

        // 1. Token works while active
        var reqBefore = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        reqBefore.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var beforeResp = await client.SendAsync(reqBefore);
        Assert.Equal(HttpStatusCode.OK, beforeResp.StatusCode);

        // 2. Deactivate user + rotate security stamp in DB
        using (var scope = isolatedFactory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider
                .GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Wacloud.Core.Entities.ApplicationUser>>();
            var user = await userManager.FindByEmailAsync("customer3@wacloud.local");
            Assert.NotNull(user);
            user!.IsActive = false;
            await userManager.UpdateAsync(user);
            await userManager.UpdateSecurityStampAsync(user);
        }

        // 3. Previously valid JWT is immediately rejected with 401 Unauthorized
        var reqAfter = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        reqAfter.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var afterResp = await client.SendAsync(reqAfter);
        Assert.Equal(HttpStatusCode.Unauthorized, afterResp.StatusCode);
    }

    [Fact]
    public async Task ApiRateLimiter_Returns429TooManyRequestsWhenLimitExceeded()
    {
        await using var limitedFactory = new CustomWebApplicationFactory()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, cfg) =>
                {
                    cfg.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:AuthPermitLimit"] = "2",
                        ["RateLimiting:AuthWindowSeconds"] = "60",
                        ["RateLimiting:ApiPermitLimit"] = "2",
                        ["RateLimiting:ApiWindowSeconds"] = "60"
                    });
                });
            });

        using var client = limitedFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // 2 auth requests succeed, 3rd hits 429 Too Many Requests
        var r1 = await client.PostAsJsonAsync("/api/auth/token", new { email = "admin@wacloud.local", password = "WacloudAdmin@2026" });
        var r2 = await client.PostAsJsonAsync("/api/auth/token", new { email = "admin@wacloud.local", password = "WacloudAdmin@2026" });
        var r3 = await client.PostAsJsonAsync("/api/auth/token", new { email = "admin@wacloud.local", password = "WacloudAdmin@2026" });

        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, r3.StatusCode);
    }
}
