using System.Security.Claims;

namespace UPlant.Services;

public static class DeveloperAccount
{
    public const string Policy = "UPlantDeveloper";

    public static bool IsAuthorized(ClaimsPrincipal account, string configuredUsername)
    {
        if (string.IsNullOrWhiteSpace(configuredUsername)) return false;

        var owner = configuredUsername.Trim();
        return account.Identities.Any(identity =>
        {
            if (!identity.IsAuthenticated) return false;
            var claim = identity.FindFirst("UnipiUserID")?.Value;
            var username = string.IsNullOrWhiteSpace(claim) ? identity.Name : claim;
            var institutionalUsername = owner.Contains('@') ? username?.Trim() : UserIdentityHelper.Normalize(username);
            return string.Equals(institutionalUsername, owner, StringComparison.OrdinalIgnoreCase);
        });
    }
}
