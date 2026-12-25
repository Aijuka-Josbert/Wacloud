
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Data;
using Wacloud.Data.Seed;
using Wacloud.Filters;
using Wacloud.Services;

var builder = WebApplication.CreateBuilder(args);

// MVC
builder.Services.AddScoped<PasswordChangeRequiredFilter>();

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.AddService<PasswordChangeRequiredFilter>();
});

// Database
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// ASP.NET Core Identity
builder.Services.AddIdentity<ApplicationUser, IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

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

// Authentication cookie
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
});

// Business services
builder.Services.AddScoped<TicketNumberGenerator>();
builder.Services.AddSingleton<SlaCalculator>();
var app = builder.Build();

// Seed development data.
if (app.Environment.IsDevelopment())
{
    await DbSeeder.SeedAsync(app.Services, app.Configuration);
}

// Configure HTTP pipeline
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
