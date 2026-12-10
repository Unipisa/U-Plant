using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UPlant.Models.DB;
using UPlant.Services;

namespace UPlant.Controllers;

[ApiController]
[Route("mobile/individuals")]
[Authorize(AuthenticationSchemes = MobileLoginApprovals.SessionScheme)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MobileIndividualsController(Entities db) : ControllerBase
{
    private const int PageSize = 20;
    private static readonly JsonSerializerOptions MobileJson = new(JsonSerializerDefaults.Web);

    [HttpGet("filters")]
    public async Task<ActionResult<IndividualFilters>> Filters(CancellationToken cancellationToken)
    {
        if (await SearchProfileAsync(cancellationToken) == null)
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }

        var english = English;
        var sectors = await db.Settori.AsNoTracking()
            .Select(row => new FilterOption(row.id,
                english && !string.IsNullOrEmpty(row.settore_en) ? row.settore_en : row.settore))
            .ToListAsync(cancellationToken);
        var collections = await db.Collezioni.AsNoTracking()
            .Select(row => new FilterOption(row.id,
                english && !string.IsNullOrEmpty(row.collezione_en) ? row.collezione_en : row.collezione))
            .ToListAsync(cancellationToken);
        return new JsonResult(new IndividualFilters(sectors.OrderBy(row => row.Name).ToArray(),
            collections.OrderBy(row => row.Name).ToArray()), MobileJson);
    }

    [HttpGet]
    public async Task<ActionResult<IndividualResults>> Search(
        [FromQuery, StringLength(160)] string name, [FromQuery] Guid? sector, [FromQuery] Guid? collection,
        [FromQuery, Range(0, int.MaxValue)] int offset, CancellationToken cancellationToken)
    {
        var profile = await SearchProfileAsync(cancellationToken);
        if (profile == null)
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }
        if (string.IsNullOrWhiteSpace(name) && !sector.HasValue && !collection.HasValue)
        {
            return BadRequest();
        }

        var rows = await IndividualSearch.Filter(db.Ricercaind.AsNoTracking(), name?.Trim(), sector, collection)
            .OrderByDescending(row => row.progressivo)
            .ThenBy(row => row.id)
            .Skip(offset)
            .Take(PageSize + 1)
            .ToListAsync(cancellationToken);
        return new JsonResult(new IndividualResults(rows.Take(PageSize).Select(row => new IndividualResult(
            row.id,
            row.nome_scientifico,
            row.progressivo,
            Localized(row.settore, row.settore_en),
            Localized(row.collezione, row.collezione_en),
            profile.CanUseLabels ? LabelFor(row) : null,
            IndividualSearch.IsDead(row.statoindividuo),
            Localized(row.statoindividuo?.Trim(), row.statoindividuo_en?.Trim()))).ToArray(), rows.Count > PageSize), MobileJson);
    }

    private IndividualLabel LabelFor(Ricercaind row)
    {
        var url = Url.Action("Details", "Individui", new { id = row.id }, Request.Scheme);
        return url == null ? null : new IndividualLabel(
            IndividualSearch.LabelName(row), row.ipen, IndividualSearch.LabelNumber(row), url);
    }

    private async Task<MobileAuthController.MobileProfile> SearchProfileAsync(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return null;
        }
        var profile = await MobileAuthController.LoadProfileAsync(db, userId, cancellationToken);
        return profile?.CanViewIndividual == true || profile?.CanUseLabels == true ? profile : null;
    }

    private static bool English => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    private static string Localized(string italian, string english) =>
        English && !string.IsNullOrEmpty(english) ? english : italian;

    public sealed record FilterOption(Guid Id, string Name);
    public sealed record IndividualFilters(FilterOption[] Sectors, FilterOption[] Collections);
    public sealed record IndividualResults(IndividualResult[] Items, bool HasMore);
    public sealed record IndividualResult(Guid Id, string ScientificName, string Number, string Sector, string Collection,
        IndividualLabel Label, bool IsDead, string State);
    public sealed record IndividualLabel(string Name, string Ipen, string Number, string Url);
}
