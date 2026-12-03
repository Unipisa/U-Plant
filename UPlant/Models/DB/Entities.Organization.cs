using Microsoft.EntityFrameworkCore;

namespace UPlant.Models.DB;

public partial class Entities
{
    internal const string MissingDefaultOrganization = "Configura un'organizzazione attiva predefinita per questa installazione.";

    private Guid? ConfiguredOrganizationId { get; }
    private Task<Guid?> _defaultOrganization;

    internal Task<Guid?> GetDefaultOrganizationIdAsync() =>
        _defaultOrganization ??= ResolveDefaultOrganizationIdAsync();

    private async Task<Guid?> ResolveDefaultOrganizationIdAsync()
    {
        var active = Organizzazioni.AsNoTracking().Where(organization => organization.attivo && organization.id != Guid.Empty);
        if (ConfiguredOrganizationId is { } configured)
        {
            return await active.AnyAsync(organization => organization.id == configured) ? configured : null;
        }

        var ids = await active.Select(organization => organization.id).Take(2).ToListAsync();
        return ids.Count == 1 ? ids[0] : null;
    }
}
