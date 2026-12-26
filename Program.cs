using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Core.Interfaces;
using Wacloud.Data;
using Wacloud.Data.Seed;
using Wacloud.Filters;
using Wacloud.Middleware;
using Wacloud.Services;

var builder = WebApplication.CreateBuilder(args);

// MVC & REST API
builder.Services.AddScoped<PasswordChangeRequiredFilter>();

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.AddService<PasswordChangeRequiredFilter>();
})
.AddJsonOptions(options =>
{
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

// Database
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));

// ASP.NET Core Identity
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredLength = 8;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// JWT Bearer + Identity Cookie Authentication
builder.Services.AddAuthentication()
    .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, _ => { });

builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IConfiguration>((options, config) =>
    {
        var key = config["Jwt:Key"];
        var issuer = config["Jwt:Issuer"] ?? "WacloudSupportApi";
        var audience = config["Jwt:Audience"] ?? "WacloudSupportClients";

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = issuer,
            ValidAudience = audience,
            IssuerSigningKey = string.IsNullOrWhiteSpace(key)
                ? null
                : new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

// Authentication cookie (API routes return 401/403 instead of HTML redirects)
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";

    options.Cookie.Name = ".Wacloud.Auth.v2";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
    options.SlidingExpiration = false;

    options.Events.OnRedirectToLogin = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }
        ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };

    options.Events.OnRedirectToAccessDenied = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
});

// Authorization policies
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("CustomerOnly", policy =>
        policy.RequireRole(UserRole.Customer.ToString()));

    options.AddPolicy("AgentOnly", policy =>
        policy.RequireRole(UserRole.Agent.ToString()));

    options.AddPolicy("AgentOrSupervisor", policy =>
        policy.RequireRole(
            UserRole.Agent.ToString(),
            UserRole.Supervisor.ToString()));

    options.AddPolicy("SupervisorOrAdmin", policy =>
        policy.RequireRole(
            UserRole.Supervisor.ToString(),
            UserRole.Admin.ToString()));

    options.AddPolicy("AdminOnly", policy =>
        policy.RequireRole(UserRole.Admin.ToString()));
});

// OpenAPI / Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "WACLOUD Support Ticket & Audit Tracker API",
        Version = "v1",
        Description = "Secure multi-role REST API for call center ticket intake, queue management, call logs, SLA monitoring, and immutable audit trails."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Obtain a JWT via POST /api/auth/token and enter: {token}"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// Health Checks (API + SQL Server DB)
builder.Services.AddHealthChecks()
    .AddCheck("api", () => HealthCheckResult.Healthy("WACLOUD API is responsive."))
    .AddDbContextCheck<ApplicationDbContext>(
        name: "sqlserver",
        failureStatus: HealthStatus.Unhealthy,
        tags: new[] { "db", "sql" });

// Application & Domain Services
builder.Services.AddScoped<TicketNumberGenerator>();
builder.Services.AddSingleton<SlaCalculator>();
builder.Services.AddSingleton<ITicketWorkflowValidator, TicketWorkflowValidator>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<ITicketService, TicketService>();
builder.Services.AddScoped<ISlaCheckProcessor, SlaCheckProcessor>();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();

if (builder.Configuration.GetValue("SlaMonitoring:Enabled", true))
{
    builder.Services.AddHostedService<SlaMonitoringService>();
}

var app = builder.Build();

// Centralized exception handling
app.UseMiddleware<GlobalExceptionMiddleware>();

// Security headers (no-store for authenticated pages, skip static assets)
app.Use(async (context, next) =>
{
    if (!context.Request.Path.StartsWithSegments("/css", StringComparison.OrdinalIgnoreCase) &&
        !context.Request.Path.StartsWithSegments("/js", StringComparison.OrdinalIgnoreCase) &&
        !context.Request.Path.StartsWithSegments("/lib", StringComparison.OrdinalIgnoreCase) &&
        !context.Request.Path.StartsWithSegments("/images", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.Headers.CacheControl = "no-store, no-cache";
        context.Response.Headers.Pragma = "no-cache";
    }

    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

    await next();
});

// Apply migrations & seed data in Development (or when explicitly enabled)
var autoMigrate = app.Configuration.GetValue("Database:AutoMigrate", false);
if (autoMigrate)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment() || app.Configuration.GetValue("Database:SeedOnStartup", false))
{
    await DbSeeder.SeedAsync(app.Services, app.Configuration);
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

if (app.Environment.IsDevelopment() || app.Configuration.GetValue("Swagger:Enabled", true))
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "WACLOUD Support API v1");
        c.RoutePrefix = "swagger";
    });
}

if (app.Configuration.GetValue("HttpsRedirection:Enabled", true))
{
    app.UseHttpsRedirection();
}

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

// Health check endpoint
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        var payload = new
        {
            status = report.Status.ToString(),
            timestampUtc = DateTime.UtcNow,
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                description = e.Value.Description,
                durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 2)
            })
        };
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
});

app.MapControllers();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

public partial class Program { }
