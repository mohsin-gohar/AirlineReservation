using AirlineReservation.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace AirlineReservation.Areas.Admin;

/// <summary>Session-based gate for admin areas. Defaults to Admin only; clerk-capable areas opt in explicitly.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class AdminAuthorizeAttribute : Attribute, IActionFilter
{
    private readonly UserRole[] _allowedRoles;

    public AdminAuthorizeAttribute(params UserRole[] allowedRoles)
        => _allowedRoles = allowedRoles.Length == 0 ? [UserRole.Admin] : allowedRoles;

    public void OnActionExecuting(ActionExecutingContext context)
    {
        var session = context.HttpContext.Session;
        var userId = session.GetInt32("UserId");
        var role = session.GetInt32("UserRole");
        if (userId is null)
            context.Result = new RedirectToActionResult("Login", "Account", new { area = (string?)null });
        else if (role is null || !_allowedRoles.Any(x => (int)x == role.Value))
            context.Result = new RedirectToActionResult("Index", "Home", new { area = (string?)null });
    }

    public void OnActionExecuted(ActionExecutedContext context) { }
}
