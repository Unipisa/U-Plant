using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Security.Claims;

namespace UPlant.Filters;

[AttributeUsage(AttributeTargets.Class)]
public sealed class SupportToolAccessAttribute : ActionFilterAttribute
{
    private readonly string _moduleRole;
    private readonly bool _operatorCanReadWithoutModule;
    private readonly HashSet<string> _readActions;

    public SupportToolAccessAttribute(string moduleRole, bool operatorCanReadWithoutModule, params string[] readActions)
    {
        _moduleRole = moduleRole;
        _operatorCanReadWithoutModule = operatorCanReadWithoutModule;
        _readActions = new HashSet<string>(readActions, StringComparer.OrdinalIgnoreCase);
    }

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var isRead = _readActions.Contains(context.ActionDescriptor.RouteValues["action"] ?? string.Empty);
        if (!IsAllowed(context.HttpContext.User, _moduleRole, _operatorCanReadWithoutModule, isRead))
        {
            context.Result = new ForbidResult();
        }
    }

    internal static bool IsAllowed(ClaimsPrincipal user, string moduleRole, bool operatorCanReadWithoutModule, bool isRead)
    {
        if (user.IsInRole("Administrator")) return true;

        return user.IsInRole("Operator")
            ? user.IsInRole(moduleRole) || (isRead && operatorCanReadWithoutModule)
            : user.IsInRole("Reader") && user.IsInRole(moduleRole) && isRead;
    }
}
