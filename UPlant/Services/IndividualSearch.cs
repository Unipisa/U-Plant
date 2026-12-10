using UPlant.Controllers;
using UPlant.Models.DB;

namespace UPlant.Services;

internal static class IndividualSearch
{
    public static bool IsDead(string state) =>
        string.Equals(state?.Trim(), "Morto", StringComparison.OrdinalIgnoreCase);

    public static IQueryable<Ricercaind> Filter(IQueryable<Ricercaind> rows, string scientificName, Guid? sector, Guid? collection)
    {
        if (!string.IsNullOrEmpty(scientificName))
        {
            var name = scientificName.ToLower();
            rows = rows.Where(row => row.nome_scientifico != null && row.nome_scientifico.ToLower().Contains(name));
        }
        if (sector.HasValue)
        {
            rows = rows.Where(row => row.idsettore == sector);
        }
        if (collection.HasValue)
        {
            rows = rows.Where(row => row.idcollezione == collection);
        }
        return rows;
    }

    public static string LabelName(Ricercaind row) =>
        StaticUtils.CleanInput(row.genere ?? "").Replace("  ", " ") + " " +
        StaticUtils.CleanInput(row.nome ?? "").Replace("  ", " ");

    public static string LabelNumber(Ricercaind row) =>
        row.progressivo is { Length: >= 14 } number ? number.Substring(10, 4) : row.progressivo ?? "";
}
