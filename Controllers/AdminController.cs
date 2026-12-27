using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Wacloud.Core.Entities;
using Wacloud.Core.Enums;
using Wacloud.Core.Interfaces;
using Wacloud.Core.Models;
using Wacloud.Data;
using Wacloud.Models.ViewModels;

namespace Wacloud.Controllers;

[Authorize(Policy = "AdminOnly")]
public class AdminController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly ITicketService _ticketService;
    private readonly IAuditService _auditService;

    public AdminController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        ITicketService ticketService,
        IAuditService auditService)
    {
        _db = db;
        _userManager = userManager;
        _roleManager = roleManager;
        _ticketService = ticketService;
        _auditService = auditService;
    }

    [HttpGet]
    public async Task<IActionResult> Operations(
        [FromQuery] TicketFilterParams filter,
        CancellationToken cancellationToken)
    {
        var paged = await _ticketService.GetAllTicketsAsync(filter, cancellationToken);
        var metrics = await _ticketService.GetDashboardMetricsAsync(
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
            UserRole.Admin.ToString(),
            cancellationToken);

        var agents = await GetAgentSelectListAsync(includeUnassignedOption: true);

        var model = new PagedTicketsViewModel
        {
            Tickets = paged,
            Filter = filter,
            Agents = agents,
            TotalCount = metrics.TotalTickets,
            UnassignedCount = metrics.UnassignedTickets,
            OverdueCount = metrics.OverdueTickets,
            ApproachingSlaCount = metrics.ApproachingSlaTickets
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> TicketDetails(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _ticketService.GetTicketDetailsForManagementAsync(id, cancellationToken);
        if (!result.Succeeded || result.Data is null)
            return NotFound();

        return View(result.Data);
    }

    [HttpGet]
    public async Task<IActionResult> AssignTicket(
        int id,
        CancellationToken cancellationToken)
    {
        var ticket = await _db.Tickets
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (ticket is null)
            return NotFound();

        var model = new AssignTicketViewModel
        {
            TicketId = ticket.Id,
            AssignedAgentId = ticket.AssignedAgentId,
            AvailableAgents = await GetAgentSelectListAsync(includeUnassignedOption: true)
        };

        ViewData["TicketNumber"] = ticket.TicketNumber;
        ViewData["TicketSubject"] = ticket.Subject;

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignTicket(
        AssignTicketViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            model.AvailableAgents = await GetAgentSelectListAsync(includeUnassignedOption: true);
            return View(model);
        }

        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(adminId))
            return Forbid();

        var result = await _ticketService.AssignTicketAsync(
            model.TicketId,
            adminId,
            UserRole.Admin.ToString(),
            model.AssignedAgentId,
            cancellationToken);

        if (result.Succeeded)
            TempData["Success"] = result.Message;
        else
            TempData["Error"] = result.Message;

        return RedirectToAction(nameof(Operations));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EscalatePriority(
        EscalatePriorityViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Select a higher priority and provide a reason (min 5 characters).";
            return RedirectToAction(nameof(TicketDetails), new { id = model.TicketId });
        }

        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(adminId))
            return Forbid();

        var result = await _ticketService.EscalatePriorityAsync(
            model.TicketId,
            adminId,
            UserRole.Admin.ToString(),
            model.NewPriority,
            model.Reason,
            cancellationToken);

        if (result.Succeeded)
            TempData["Success"] = result.Message;
        else
            TempData["Error"] = result.Message;

        return RedirectToAction(nameof(TicketDetails), new { id = model.TicketId });
    }

    [HttpGet]
    public async Task<IActionResult> Users(CancellationToken cancellationToken)
    {
        var users = await _userManager.Users
            .AsNoTracking()
            .OrderBy(u => u.FullName)
            .ToListAsync(cancellationToken);

        var model = new List<AdminUserListItemViewModel>();

        foreach (var user in users)
        {
            var roles = await _userManager.GetRolesAsync(user);
            model.Add(new AdminUserListItemViewModel
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email ?? string.Empty,
                Role = roles.FirstOrDefault() ?? "No role",
                IsActive = user.IsActive,
                MustChangePassword = user.MustChangePassword,
                CreatedAtUtc = user.CreatedAtUtc
            });
        }

        return View(model);
    }

    [HttpGet]
    public IActionResult CreateUser()
    {
        return View(new CreateUserViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateUser(
        CreateUserViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View(model);

        if (!await _roleManager.RoleExistsAsync(model.Role))
        {
            ModelState.AddModelError(nameof(model.Role), "Selected role does not exist.");
            return View(model);
        }

        var existing = await _userManager.FindByEmailAsync(model.Email.Trim());
        if (existing is not null)
        {
            ModelState.AddModelError(nameof(model.Email), "A user with this email already exists.");
            return View(model);
        }

        var user = new ApplicationUser
        {
            FullName = model.FullName.Trim(),
            UserName = model.Email.Trim(),
            Email = model.Email.Trim(),
            EmailConfirmed = true,
            IsActive = true,
            MustChangePassword = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var createResult = await _userManager.CreateAsync(user, model.TemporaryPassword);
        if (!createResult.Succeeded)
        {
            foreach (var error in createResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View(model);
        }

        var roleResult = await _userManager.AddToRoleAsync(user, model.Role);
        if (!roleResult.Succeeded)
        {
            // Roll back user creation so no orphan user without the intended role persists.
            await _userManager.DeleteAsync(user);

            foreach (var error in roleResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            ModelState.AddModelError(
                string.Empty,
                "Role assignment failed. User creation was rolled back.");
            return View(model);
        }

        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        _auditService.StageAuditEntry(
            "User",
            user.Id,
            "UserCreated",
            adminId,
            UserRole.Admin.ToString(),
            null,
            $"Email={user.Email}; Role={model.Role}; IsActive=true");

        await _db.SaveChangesAsync(cancellationToken);

        TempData["Success"] = $"User {user.FullName} ({model.Role}) created successfully.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleUserStatus(
        string id,
        CancellationToken cancellationToken)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(adminId))
            return Forbid();

        if (id == adminId)
        {
            TempData["Error"] = "You cannot deactivate your own administrator account.";
            return RedirectToAction(nameof(Users));
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
            return NotFound();

        if (user.IsActive && await _userManager.IsInRoleAsync(user, UserRole.Admin.ToString()))
        {
            var admins = await _userManager.GetUsersInRoleAsync(UserRole.Admin.ToString());
            if (admins.Count(a => a.IsActive) <= 1)
            {
                TempData["Error"] = "Cannot deactivate the last active administrator account.";
                return RedirectToAction(nameof(Users));
            }
        }

        var oldState = user.IsActive;
        user.IsActive = !user.IsActive;
        var updateResult = await _userManager.UpdateAsync(user);

        if (!updateResult.Succeeded)
        {
            TempData["Error"] = "Could not update account status.";
            return RedirectToAction(nameof(Users));
        }

        if (!user.IsActive)
        {
            // Rotate security stamp to invalidate existing cookies and JWTs immediately.
            await _userManager.UpdateSecurityStampAsync(user);
        }

        _auditService.StageAuditEntry(
            "User",
            user.Id,
            user.IsActive ? "UserActivated" : "UserDeactivated",
            adminId,
            UserRole.Admin.ToString(),
            $"IsActive={oldState}",
            $"IsActive={user.IsActive}");

        await _db.SaveChangesAsync(cancellationToken);

        TempData["Success"] = $"{user.FullName} has been {(user.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteUser(
        string id,
        CancellationToken cancellationToken)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(adminId))
            return Forbid();

        if (id == adminId)
        {
            TempData["Error"] = "You cannot delete your own administrator account.";
            return RedirectToAction(nameof(Users));
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
            return NotFound();

        if (user.IsActive && await _userManager.IsInRoleAsync(user, UserRole.Admin.ToString()))
        {
            var admins = await _userManager.GetUsersInRoleAsync(UserRole.Admin.ToString());
            if (admins.Count(a => a.IsActive) <= 1)
            {
                TempData["Error"] = "Cannot delete the last active administrator account.";
                return RedirectToAction(nameof(Users));
            }
        }

        var hasHistory =
            await _db.Tickets.AnyAsync(t => t.CustomerId == id || t.AssignedAgentId == id, cancellationToken) ||
            await _db.TicketInteractions.AnyAsync(i => i.AgentId == id, cancellationToken) ||
            await _db.TicketStatusHistories.AnyAsync(h => h.ChangedById == id, cancellationToken);

        if (hasHistory)
        {
            TempData["Error"] =
                $"Cannot permanently delete {user.FullName} because they have linked tickets or history. Deactivate the account instead to preserve audit integrity.";
            return RedirectToAction(nameof(Users));
        }

        var roles = await _userManager.GetRolesAsync(user);
        var deleteResult = await _userManager.DeleteAsync(user);
        if (!deleteResult.Succeeded)
        {
            TempData["Error"] = "Could not delete user account.";
            return RedirectToAction(nameof(Users));
        }

        _auditService.StageAuditEntry(
            "User",
            user.Id,
            "UserDeleted",
            adminId,
            UserRole.Admin.ToString(),
            $"Email={user.Email}; Role={roles.FirstOrDefault() ?? "None"}",
            "Deleted");

        await _db.SaveChangesAsync(cancellationToken);

        TempData["Success"] = $"User {user.FullName} was permanently deleted.";
        return RedirectToAction(nameof(Users));
    }

    [HttpGet]
    public async Task<IActionResult> AuditLogs(
        [FromQuery] AuditLogFilterParams filter,
        CancellationToken cancellationToken)
    {
        var paged = await _auditService.GetAuditLogsAsync(filter, cancellationToken);

        var model = new PagedAuditLogsViewModel
        {
            Logs = paged,
            Filter = filter
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Tickets(
        [FromQuery] TicketFilterParams filter,
        CancellationToken cancellationToken)
    {
        var paged = await _ticketService.GetAllTicketsAsync(filter, cancellationToken);
        var agents = await GetAgentSelectListAsync(includeUnassignedOption: false);

        var model = new PagedTicketsViewModel
        {
            Tickets = paged,
            Filter = filter,
            Agents = agents
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CloseTicket(
        AdminTicketActionViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please provide a valid reason for closure (at least 5 characters).";
            return RedirectToAction(nameof(Tickets));
        }

        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(adminId))
            return Forbid();

        var result = await _ticketService.CloseTicketAsync(
            model.TicketId,
            adminId,
            model.Reason,
            cancellationToken);

        if (result.Succeeded)
            TempData["Success"] = result.Message;
        else
            TempData["Error"] = result.Message;

        return RedirectToAction(nameof(Tickets));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReopenTicket(
        AdminTicketActionViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please provide a valid reason for reopening (at least 5 characters).";
            return RedirectToAction(nameof(Tickets));
        }

        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(adminId))
            return Forbid();

        var result = await _ticketService.ReopenTicketAsync(
            model.TicketId,
            adminId,
            model.Reason,
            cancellationToken);

        if (result.Succeeded)
            TempData["Success"] = result.Message;
        else
            TempData["Error"] = result.Message;

        return RedirectToAction(nameof(Tickets));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteTicket(
        int id,
        CancellationToken cancellationToken)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(adminId))
            return Forbid();

        var result = await _ticketService.DeleteTicketAsync(
            id,
            adminId,
            UserRole.Admin.ToString(),
            cancellationToken);

        if (result.Succeeded)
            TempData["Success"] = result.Message;
        else
            TempData["Error"] = result.Message;

        return RedirectToAction(nameof(Tickets));
    }

    private async Task<List<SelectListItem>> GetAgentSelectListAsync(bool includeUnassignedOption)
    {
        var agents = await _userManager.GetUsersInRoleAsync(UserRole.Agent.ToString());

        var items = agents
            .Where(a => a.IsActive)
            .OrderBy(a => a.FullName)
            .Select(a => new SelectListItem
            {
                Value = a.Id,
                Text = a.FullName
            })
            .ToList();

        if (includeUnassignedOption)
        {
            items.Insert(0, new SelectListItem
            {
                Value = "",
                Text = "-- Unassigned --"
            });
        }

        return items;
    }
}
