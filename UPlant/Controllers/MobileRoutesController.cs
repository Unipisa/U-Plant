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
[Route("mobile/routes")]
[Authorize(AuthenticationSchemes = MobileLoginApprovals.SessionScheme)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MobileRoutesController(Entities db) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken token)
    {
        if ((await LoadProfileAsync(token))?.CanViewRoutes != true)
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }

        var english = English;
        var routes = await db.Percorsi.AsNoTracking()
            .Select(row => new
            {
                row.id, row.ordinamento, row.attivo,
                Title = english && row.titolo_en != null && row.titolo_en != "" ? row.titolo_en : row.titolo
            })
            .OrderBy(row => row.ordinamento).ThenBy(row => row.Title).ThenBy(row => row.id)
            .Select(row => new RouteSummary(row.id, row.Title, row.attivo))
            .ToArrayAsync(token);
        return new JsonResult(routes, JsonOptions);
    }

    [HttpGet("{routeId:guid}")]
    public async Task<IActionResult> Details(Guid routeId, CancellationToken token)
    {
        var profile = await LoadProfileAsync(token);
        if (profile?.CanViewRoutes != true)
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }

        var english = English;
        var route = await db.Percorsi.AsNoTracking().Where(row => row.id == routeId)
            .Select(row => new
            {
                Title = english && row.titolo_en != null && row.titolo_en != "" ? row.titolo_en : row.titolo,
                Description = english && row.descrizione_en != null && row.descrizione_en != ""
                    ? row.descrizione_en : row.descrizione
            }).SingleOrDefaultAsync(token);
        if (route == null) return NotFound();

        var individuals = await db.IndividuiPercorso.AsNoTracking()
            .Where(row => row.percorso == routeId)
            .Select(row => row.individuo).Distinct()
            .Join(db.Individui.AsNoTracking(), id => id, row => row.id, (_, row) => row)
            .Select(row => new
            {
                Id = row.id,
                ScientificName = row.accessioneNavigation.specieNavigation.nome_scientifico,
                Number = row.progressivo,
                State = row.StoricoIndividuo
                    .OrderByDescending(entry => entry.dataInserimento).ThenByDescending(entry => entry.id)
                    .Select(entry => entry.statoIndividuoNavigation.stato).FirstOrDefault()
            })
            .OrderBy(row => row.ScientificName).ThenBy(row => row.Number).ThenBy(row => row.Id)
            .ToArrayAsync(token);
        return new JsonResult(new RouteDetails(route.Title, route.Description, profile.CanManageRoutes,
            individuals.Select(row => new RouteIndividual(row.Id, row.ScientificName, row.Number, IndividualSearch.IsDead(row.State)))
                .ToArray(), profile.CanManageRoutes), JsonOptions);
    }

    [HttpPost("{routeId:guid}/individuals/{individualId:guid}")]
    public async Task<IActionResult> AddIndividual(Guid routeId, Guid individualId, CancellationToken token)
    {
        if (!await CanChangeIndividualsAsync(token))
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }

        return (await RouteIndividuals.AddAsync(db, routeId, individualId, token)) switch
        {
            RouteIndividuals.AddResult.Added => Ok(),
            RouteIndividuals.AddResult.AlreadyPresent => NoContent(),
            _ => NotFound()
        };
    }

    [HttpDelete("{routeId:guid}/individuals/{individualId:guid}")]
    public async Task<IActionResult> RemoveIndividual(Guid routeId, Guid individualId, CancellationToken token)
    {
        if (!await CanChangeIndividualsAsync(token))
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }

        await db.IndividuiPercorso.Where(row => row.percorso == routeId && row.individuo == individualId)
            .ExecuteDeleteAsync(token);
        return NoContent();
    }

    private async Task<bool> CanChangeIndividualsAsync(CancellationToken token) =>
        Request.Headers["X-UPlant-Mobile"] == "1" && (await LoadProfileAsync(token))?.CanManageRoutes == true;

    private Task<MobileAuthController.MobileProfile> LoadProfileAsync(CancellationToken token) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? MobileAuthController.LoadProfileAsync(db, userId, token) : Task.FromResult<MobileAuthController.MobileProfile>(null);

    private static bool English => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";

    public sealed record RouteSummary(Guid Id, string Title, bool Active);
    public sealed record RouteDetails(string Title, string Description, bool CanAddIndividuals, RouteIndividual[] Individuals,
        bool CanRemoveIndividuals);
    public sealed record RouteIndividual(Guid Id, string ScientificName, string Number, bool IsDead);
}
