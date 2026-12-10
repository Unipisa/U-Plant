using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UPlant.Filters;
using UPlant.Models.DB;
using UPlant.Services;

namespace UPlant.Controllers;

[Route("mobile/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MobileAuthController(Entities db, MobileLoginApprovals approvals) : Controller
{
    private static readonly JsonSerializerOptions ProfileJson = new(JsonSerializerDefaults.Web);
    private const string AndroidReturnLink =
        "intent://login-complete/#Intent;scheme=it.unipi.uplant.mobile;package=it.unipi.uplant.mobile;";

    [HttpGet("approve")]
    public async Task<IActionResult> Approve(string challenge, bool returnToApp, CancellationToken cancellationToken)
    {
        return await ShowApprovalAsync(challenge, false, returnToApp, cancellationToken);
    }

    [HttpPost("approve")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(string challenge, bool returnToApp, CancellationToken cancellationToken)
    {
        return await ShowApprovalAsync(challenge, true, returnToApp, cancellationToken);
    }

    [HttpGet("complete")]
    public IActionResult Complete()
    {
        SetApprovalHeaders();
        return View(nameof(Approve), new ApprovalPage(null, null, true, true, true, true, AndroidReturnLink + "end"));
    }

    [AllowAnonymous]
    [HttpPost("exchange")]
    public async Task<IActionResult> Exchange([FromBody] ExchangeRequest request, CancellationToken cancellationToken)
    {
        if (!MobileLoginApprovals.IsValidKey(request?.Verifier))
        {
            return BadRequest();
        }

        var userId = approvals.Redeem(request.Verifier);
        if (userId == null)
        {
            return StatusCode(StatusCodes.Status202Accepted);
        }

        var profile = await LoadProfileAsync(db, userId.Value, cancellationToken);
        if (profile == null)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString("D"))],
            MobileLoginApprovals.SessionScheme);
        await HttpContext.SignInAsync(MobileLoginApprovals.SessionScheme, new ClaimsPrincipal(identity));
        return new JsonResult(profile, ProfileJson);
    }

    [Authorize(AuthenticationSchemes = MobileLoginApprovals.SessionScheme)]
    [HttpGet("profile")]
    public async Task<IActionResult> Profile(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        var profile = await LoadProfileAsync(db, userId, cancellationToken);
        return profile == null ? StatusCode(StatusCodes.Status403Forbidden) : new JsonResult(profile, ProfileJson);
    }

    [Authorize(AuthenticationSchemes = MobileLoginApprovals.SessionScheme)]
    [HttpPost("sign-out")]
    public async Task<IActionResult> SignOutMobile()
    {
        await HttpContext.SignOutAsync(MobileLoginApprovals.SessionScheme);
        return NoContent();
    }

    private async Task<IActionResult> ShowApprovalAsync(
        string challenge, bool confirm, bool returnToApp, CancellationToken cancellationToken)
    {
        if (!MobileLoginApprovals.IsValidKey(challenge))
        {
            return BadRequest();
        }

        SetApprovalHeaders();
        var username = UserIdentityHelper.GetUsername(User);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(
            user => username != "" && user.UnipiUserName == username && user.IsEnabled, cancellationToken);
        var approved = confirm && user != null && approvals.Approve(challenge, user.Id);
        if (approved && returnToApp)
        {
            var fallback = Url.Action(nameof(Complete), "MobileAuth",
                new { culture = CultureInfo.CurrentUICulture.Name }, Uri.UriSchemeHttps);
            if (fallback != null)
            {
                Response.Headers.Location = AndroidReturnLink + $"S.browser_fallback_url={Uri.EscapeDataString(fallback)};end";
                return StatusCode(StatusCodes.Status303SeeOther);
            }
        }

        var appLink = approved && returnToApp ? AndroidReturnLink + "end" : null;
        return View(nameof(Approve), new ApprovalPage(challenge, DisplayName(user), user != null, confirm, approved, returnToApp, appLink));
    }

    private void SetApprovalHeaders()
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["Content-Security-Policy"] = "frame-ancestors 'none'";
    }

    internal static async Task<MobileProfile> LoadProfileAsync(Entities db, Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(
            user => user.Id == userId && user.IsEnabled, cancellationToken);
        if (user == null)
        {
            return null;
        }

        var roles = await db.UserRole.Where(role => role.UserFK == userId)
            .Select(role => role.RoleFKNavigation.Descr)
            .Where(role => role != null && role != "")
            .Distinct()
            .OrderBy(role => role)
            .ToArrayAsync(cancellationToken);

        // These are the roles used by the desktop print button and individual details.
        string[] labelRoles = ["Administrator", "Operator", "TreeKeeper", "Discover", "Seminum", "Utility"];
        var canViewIndividual = roles.Contains("Administrator") || roles.Contains("Operator") || roles.Contains("Reader");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(roles.Select(role => new Claim(ClaimTypes.Role, role))));
        var canViewTrees = SupportToolAccessAttribute.IsAllowed(principal, "TreeManager", true, true);
        var canViewRoutes = SupportToolAccessAttribute.IsAllowed(principal, "Discover", false, true);
        var canManageRoutes = SupportToolAccessAttribute.IsAllowed(principal, "Discover", false, false);
        return new MobileProfile(DisplayName(user), roles, canViewIndividual, roles.Any(labelRoles.Contains), canViewTrees,
            canViewRoutes, canManageRoutes);
    }

    private static string DisplayName(Users user)
    {
        if (user == null)
        {
            return "";
        }

        var name = $"{user.Name} {user.LastName}".Trim();
        return name.Length == 0 ? user.UnipiUserName : name;
    }

    public sealed record ApprovalPage(
        string Challenge, string DisplayName, bool Enabled, bool Confirmed, bool Approved, bool ReturnToApp, string AppLink);
    public sealed record ExchangeRequest(string Verifier);
    public sealed record MobileProfile(string DisplayName, string[] Roles, bool CanViewIndividual, bool CanUseLabels,
        bool CanViewTrees, bool CanViewRoutes, bool CanManageRoutes);
}
