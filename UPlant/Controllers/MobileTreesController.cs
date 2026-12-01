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
[Route("mobile/trees")]
[Authorize(AuthenticationSchemes = MobileLoginApprovals.SessionScheme)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MobileTreesController(Entities db) : ControllerBase
{
    private const int PageSize = 20;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [HttpGet]
    public async Task<IActionResult> List([FromQuery, StringLength(160)] string name,
        [FromQuery, Range(0, int.MaxValue)] int offset, CancellationToken token)
    {
        if (!(await AccessAsync(token)).CanRead) return Forbid(MobileLoginApprovals.SessionScheme);
        var term = name?.Trim().ToLower();
        var english = English;
        if (!string.IsNullOrEmpty(term))
        {
            var matches = await db.Ricercaind.AsNoTracking()
                .Where(row => (row.nome_scientifico ?? "").ToLower().Contains(term)
                    || (row.progressivo ?? "").ToLower().Contains(term) || (row.vecchioprogressivo ?? "").ToLower().Contains(term))
                .OrderBy(row => row.nome_scientifico).ThenBy(row => row.progressivo).ThenBy(row => row.id)
                .Skip(offset).Take(PageSize + 1)
                .Select(row => new TreeRow(row.id, row.nome_scientifico, row.progressivo,
                    english && !string.IsNullOrEmpty(row.settore_en) ? row.settore_en : row.settore, null, null))
                .ToArrayAsync(token);
            return JsonData(new TreeResults(matches.Take(PageSize).ToArray(), matches.Length > PageSize));
        }

        var interventions = db.InterventiAlberi.AsNoTracking();
        var rows = await interventions.Where(row => row.id == interventions
                .Where(candidate => candidate.individuo == row.individuo)
                .OrderBy(candidate => candidate.statoIntervento)
                .ThenByDescending(candidate => candidate.prioritaNavigation.livello)
                .ThenByDescending(candidate => candidate.dataultimamodifica)
                .ThenBy(candidate => candidate.id).Select(candidate => candidate.id).First())
            .OrderBy(row => row.statoIntervento).ThenByDescending(row => row.prioritaNavigation.livello)
            .ThenByDescending(row => row.dataultimamodifica).ThenBy(row => row.id)
            .Skip(offset).Take(PageSize + 1)
            .Select(row => new TreeRow(row.individuo, row.individuoNavigation.accessioneNavigation.specieNavigation.nome_scientifico,
                row.individuoNavigation.progressivo,
                english && !string.IsNullOrEmpty(row.individuoNavigation.settoreNavigation.settore_en)
                    ? row.individuoNavigation.settoreNavigation.settore_en : row.individuoNavigation.settoreNavigation.settore,
                row.statoIntervento,
                english && !string.IsNullOrEmpty(row.prioritaNavigation.descrizione_en)
                    ? row.prioritaNavigation.descrizione_en : row.prioritaNavigation.descrizione))
            .ToArrayAsync(token);
        return JsonData(new TreeResults(rows.Take(PageSize).ToArray(), rows.Length > PageSize));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken token)
    {
        var access = await AccessAsync(token);
        if (!access.CanRead) return Forbid(MobileLoginApprovals.SessionScheme);
        var tree = await db.Individui.AsNoTracking().Where(row => row.id == id)
            .Select(row => new
            {
                row.progressivo, Species = row.accessioneNavigation.specieNavigation.nome_scientifico,
                row.settoreNavigation.settore, row.settoreNavigation.settore_en,
                row.collezioneNavigation.collezione, row.collezioneNavigation.collezione_en
            }).FirstOrDefaultAsync(token);
        if (tree == null) return NotFound();
        var english = English;
        var rows = await db.InterventiAlberi.AsNoTracking().Where(row => row.individuo == id)
            .OrderBy(row => row.statoIntervento).ThenByDescending(row => row.prioritaNavigation.livello)
            .ThenByDescending(row => row.dataultimamodifica).ThenBy(row => row.id)
            .Select(row => new InterventionRow(row.id, row.dataapertura, row.dataultimamodifica, row.statoIntervento,
                row.priorita, row.intervento, row.fornitore, row.statoIndividuo, row.condizione,
                english && !string.IsNullOrEmpty(row.prioritaNavigation.descrizione_en)
                    ? row.prioritaNavigation.descrizione_en : row.prioritaNavigation.descrizione,
                english && !string.IsNullOrEmpty(row.interventoNavigation.descrizione_en)
                    ? row.interventoNavigation.descrizione_en : row.interventoNavigation.descrizione,
                english && !string.IsNullOrEmpty(row.fornitoreNavigation.descrizione_en)
                    ? row.fornitoreNavigation.descrizione_en : row.fornitoreNavigation.descrizione,
                row.motivo, row.esitointervento)).ToArrayAsync(token);
        var latest = await db.StoricoIndividuo.AsNoTracking().Where(row => row.individuo == id)
            .OrderByDescending(row => row.dataInserimento).ThenByDescending(row => row.id)
            .Select(row => new { row.statoIndividuo, row.condizione }).FirstOrDefaultAsync(token);
        return JsonData(new TreeDetails(tree.Species, tree.progressivo, Localized(tree.settore, tree.settore_en),
            Localized(tree.collezione, tree.collezione_en), access.CanWrite, access.CanEditClosed,
            latest?.statoIndividuo, latest?.condizione, rows));
    }

    [HttpGet("options")]
    public async Task<IActionResult> Options(CancellationToken token)
    {
        if (!(await AccessAsync(token)).CanWrite) return Forbid(MobileLoginApprovals.SessionScheme);
        var english = English;
        var priorities = await db.TipoPrioritaAlberi.AsNoTracking().OrderByDescending(row => row.ordinamento)
            .Select(row => new Choice(row.id, english && !string.IsNullOrEmpty(row.descrizione_en) ? row.descrizione_en : row.descrizione, true)).ToArrayAsync(token);
        var types = await db.TipoInterventiAlberi.AsNoTracking().OrderByDescending(row => row.ordinamento)
            .Select(row => new Choice(row.id, english && !string.IsNullOrEmpty(row.descrizione_en) ? row.descrizione_en : row.descrizione, true)).ToArrayAsync(token);
        var providers = await db.Fornitori.AsNoTracking().Where(row => row.usaPerInterventiAlberi)
            .OrderByDescending(row => row.attivo).ThenBy(row => row.descrizione)
            .Select(row => new Choice(row.id, english && !string.IsNullOrEmpty(row.descrizione_en) ? row.descrizione_en : row.descrizione,
                row.attivo)).ToArrayAsync(token);
        var states = await db.StatoIndividuo.AsNoTracking().OrderBy(row => row.ordinamento)
            .Select(row => new Choice(row.id, english && !string.IsNullOrEmpty(row.descrizione_en) ? row.descrizione_en : row.stato, true)).ToArrayAsync(token);
        var conditions = await db.Condizioni.AsNoTracking().OrderBy(row => row.ordinamento)
            .Select(row => new Choice(row.id, english && !string.IsNullOrEmpty(row.descrizione_en) ? row.descrizione_en : row.condizione, true)).ToArrayAsync(token);
        return JsonData(new TreeChoices(priorities, types, providers, states, conditions));
    }

    [HttpPost("{treeId:guid}/interventions/{id:guid}")]
    public async Task<IActionResult> Save(Guid treeId, Guid id, [FromBody] TreeInput input, CancellationToken token)
    {
        var access = await AccessAsync(token);
        if (!access.CanWrite || Request.Headers["X-UPlant-Mobile"] != "1") return Forbid(MobileLoginApprovals.SessionScheme);
        var current = await db.InterventiAlberi.FirstOrDefaultAsync(row => row.id == id && row.individuo == treeId, token);
        if (id == Guid.Empty || !await db.Individui.AnyAsync(row => row.id == treeId, token)) return NotFound();
        if (current?.statoIntervento == true && !access.CanEditClosed) return Forbid(MobileLoginApprovals.SessionScheme);
        if (input.Create && current != null) return current.utenteapertura == access.UserId ? NoContent() : Conflict();
        if (!input.Create && current == null) return NotFound();
        if (current != null && current.dataultimamodifica != input.ExpectedChangedAt) return Conflict();
        var existingProvider = current?.fornitore;
        if (string.IsNullOrWhiteSpace(input.Reason) || (input.Create && input.Closed) || (current?.statoIntervento == true && !input.Closed)
            || (input.Closed && string.IsNullOrWhiteSpace(input.Outcome))
            || !await db.TipoPrioritaAlberi.AnyAsync(row => row.id == input.Priority, token)
            || !await db.TipoInterventiAlberi.AnyAsync(row => row.id == input.Type, token)
            || !await db.Fornitori.AnyAsync(row => row.id == input.Provider
                && ((row.attivo && row.usaPerInterventiAlberi) || row.id == existingProvider), token))
        {
            return BadRequest();
        }

        if ((input.Closed || input.Create) &&
            (!await db.StatoIndividuo.AnyAsync(row => row.id == input.State, token)
                || !await db.Condizioni.AnyAsync(row => row.id == input.Condition, token)))
        {
            return BadRequest();
        }
        var update = new InterventiAlberi
        {
            priorita = input.Priority, intervento = input.Type, fornitore = input.Provider,
            motivo = input.Reason?.Trim(), esitointervento = input.Outcome?.Trim(),
            statoIntervento = input.Closed, statoIndividuo = input.State, condizione = input.Condition
        };
        var date = DateTime.Now;
        if (current == null)
        {
            update.id = id;
            update.individuo = treeId;
            update.dataapertura = date;
            update.dataultimamodifica = date;
            update.utenteapertura = update.utenteultimamodifica = access.UserId;
            db.InterventiAlberi.Add(update);
        }
        else
        {
            await TreeInterventionChanges.ApplyAsync(db, current, update, access.UserId, date, token);
        }
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        catch (DbUpdateException) when (input.Create)
        {
            if (!await db.InterventiAlberi.AsNoTracking().AnyAsync(row =>
                    row.id == id && row.individuo == treeId && row.utenteapertura == access.UserId, token))
            {
                throw;
            }
        }
        return NoContent();
    }

    private async Task<(Guid UserId, bool CanRead, bool CanWrite, bool CanEditClosed)> AccessAsync(CancellationToken token)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return default;
        var profile = await MobileAuthController.LoadProfileAsync(db, id, token);
        if (profile?.CanViewTrees != true) return default;
        var admin = profile.Roles.Contains("Administrator");
        return (id, true, admin || (profile.Roles.Contains("Operator") && profile.Roles.Contains("TreeManager")), admin);
    }

    private static bool English => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    private static string Localized(string it, string en) => English && !string.IsNullOrEmpty(en) ? en : it;
    private static JsonResult JsonData(object value) => new(value, JsonOptions);

    public sealed record TreeResults(TreeRow[] Items, bool HasMore);
    public sealed record TreeRow(Guid Id, string ScientificName, string Number, string Sector, bool? Closed, string Priority);
    public sealed record TreeDetails(string ScientificName, string Number, string Sector, string Collection,
        bool CanWrite, bool CanEditClosed, Guid? State, Guid? Condition, InterventionRow[] Interventions);
    public sealed record InterventionRow(Guid Id, DateTime OpenedAt, DateTime? ChangedAt, bool Closed,
        Guid Priority, Guid Type, Guid Provider, Guid State, Guid Condition, string PriorityName,
        string TypeName, string ProviderName, string Reason, string Outcome);
    public sealed record Choice(Guid Id, string Name, bool Active);
    public sealed record TreeChoices(Choice[] Priorities, Choice[] Types, Choice[] Providers, Choice[] States, Choice[] Conditions);
    public sealed record TreeInput(bool Create, DateTime? ExpectedChangedAt, Guid Priority, Guid Type, Guid Provider,
        Guid State, Guid Condition, bool Closed, [StringLength(4000)] string Reason, [StringLength(4000)] string Outcome);
}
