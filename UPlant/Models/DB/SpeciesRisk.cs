namespace UPlant.Models.DB;

public sealed class SpeciesRiskInfo
{
    public Guid Id { get; init; }
    public string GlobalCode { get; init; }
    public string NationalCode { get; init; }
    public string CitesCode { get; init; }

    public static string Tooltip(SpeciesRiskInfo info, string format)
    {
        if (info == null) return null;
        static string Code(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();
        return string.Format(format, Code(info.GlobalCode), Code(info.NationalCode), Code(info.CitesCode));
    }
}

public static class SpeciesRisk
{
    public static IQueryable<SpeciesRiskInfo> RiskDetails(this IQueryable<Specie> species) =>
        species.Where(s =>
            (s.iucn_globaleNavigation != null && s.iucn_globaleNavigation.Alert) ||
            (s.iucn_italiaNavigation != null && s.iucn_italiaNavigation.Alert) ||
            (s.citesNavigation != null && s.citesNavigation.Alert))
            .Select(s => new SpeciesRiskInfo
            {
                Id = s.id,
                GlobalCode = s.iucn_globaleNavigation == null ? null : s.iucn_globaleNavigation.codice,
                NationalCode = s.iucn_italiaNavigation == null ? null : s.iucn_italiaNavigation.codice,
                CitesCode = s.citesNavigation == null ? null : s.citesNavigation.codice
            });
}
