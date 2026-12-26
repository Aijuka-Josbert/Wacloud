using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Wacloud.Core.Entities;

namespace Wacloud.Filters;

public sealed class PasswordChangeRequiredFilter : IAsyncActionFilter
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;

    public PasswordChangeRequiredFilter(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager)
    {
        _userManager = userManager;
        _signInManager = signInManager;
    }

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        // Do not apply MVC redirect filter to API endpoints or health checks.
        if (context.HttpContext.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) ||
            context.HttpContext.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
        {
            await next();
            return;
        }

        var principal = context.HttpContext.User;

        if (principal.Identity?.IsAuthenticated != true)
        {
            await next();
            return;
        }

        var controller = context.RouteData.Values["controller"]?.ToString();
        var action = context.RouteData.Values["action"]?.ToString();

        // Always allow users to sign out.
        if (controller == "Account" && action == "Logout")
        {
            await next();
            return;
        }

        var user = await _userManager.GetUserAsync(principal);

        // Reject deleted or inactive accounts.
        if (user is null || !user.IsActive)
        {
            await _signInManager.SignOutAsync();
            context.Result = new RedirectToActionResult("Login", "Account", null);
            return;
        }

        // Require initial password change before normal access.
        if (user.MustChangePassword &&
            !(controller == "Account" &&
              (action == "ChangePassword" || action == "AccessDenied")))
        {
            context.Result = new RedirectToActionResult("ChangePassword", "Account", null);
            return;
        }

        await next();
    }
}
