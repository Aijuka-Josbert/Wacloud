using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Wacloud.Core.Entities;

namespace Wacloud.Filters;

public sealed class PasswordChangeRequiredFilter : IAsyncActionFilter
{
    private readonly UserManager<ApplicationUser> _userManager;

    public PasswordChangeRequiredFilter(
        UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        var principal = context.HttpContext.User;

        // Ignore users who are not signed in.
        if (principal.Identity?.IsAuthenticated != true)
        {
            await next();
            return;
        }

        var controller = context.RouteData.Values["controller"]?.ToString();
        var action = context.RouteData.Values["action"]?.ToString();

        // Allow the actions needed to change password or sign out.
        var allowedActions =
            controller == "Account" &&
            (action == "ChangePassword" ||
             action == "Logout" ||
             action == "AccessDenied");

        if (allowedActions)
        {
            await next();
            return;
        }

        var user = await _userManager.GetUserAsync(principal);

        if (user is not null && user.MustChangePassword)
        {
            context.Result = new RedirectToActionResult(
                "ChangePassword",
                "Account",
                null);

            return;
        }

        await next();
    }
}