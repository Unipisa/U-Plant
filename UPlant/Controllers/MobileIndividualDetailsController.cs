using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UPlant.Models;
using UPlant.Models.DB;
using UPlant.Services;

namespace UPlant.Controllers;

[ApiController]
[Route("mobile/individuals/{id:guid}")]
[Authorize(AuthenticationSchemes = MobileLoginApprovals.SessionScheme)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MobileIndividualDetailsController(Entities db, IOptions<AppSettings> settings) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken token)
    {
        var (_, profile) = await AccessAsync(token);
        if (profile?.CanViewIndividual != true)
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }

        var row = await db.Individui.AsNoTracking().Where(item => item.id == id)
            .Select(item => new
            {
                item.progressivo, item.propagatoData, item.note, item.latitudine, item.longitudine,
                item.accessioneNavigation.ipen,
                ScientificName = item.accessioneNavigation.specieNavigation != null
                    ? item.accessioneNavigation.specieNavigation.nome_scientifico : null,
                item.settoreNavigation.settore, item.settoreNavigation.settore_en,
                item.collezioneNavigation.collezione, item.collezioneNavigation.collezione_en
            }).FirstOrDefaultAsync(token);
        if (row == null)
        {
            return NotFound();
        }
        var view = await db.Ricercaind.AsNoTracking().FirstOrDefaultAsync(item => item.id == id, token);
        var english = English;
        var history = await db.StoricoIndividuo.AsNoTracking().Where(item => item.individuo == id)
            .OrderByDescending(item => item.dataInserimento).ThenByDescending(item => item.id)
            .Select(item => new HistoryRow(item.dataInserimento, item.operazioniColturali,
                english && item.statoIndividuoNavigation.descrizione_en != null && item.statoIndividuoNavigation.descrizione_en != ""
                    ? item.statoIndividuoNavigation.descrizione_en : item.statoIndividuoNavigation.stato,
                english && item.condizioneNavigation.descrizione_en != null && item.condizioneNavigation.descrizione_en != ""
                    ? item.condizioneNavigation.descrizione_en : item.condizioneNavigation.condizione,
                (item.utenteNavigation.Name ?? "") + " " + (item.utenteNavigation.LastName ?? ""),
                item.statoIndividuo, item.condizione)).ToArrayAsync(token);
        var documents = await db.Documenti.AsNoTracking()
            .Where(item => item.IndividuoId == id && item.tipoEntita == "Individuo")
            .OrderByDescending(item => item.dataInserimento)
            .Select(item => new Attachment(item.nomefile, item.descrizione, item.dataInserimento, item.id)).ToArrayAsync(token);
        var images = await db.ImmaginiIndividuo.AsNoTracking().Where(item => item.individuo == id)
            .OrderByDescending(item => item.dataInserimento)
            .Select(item => new Attachment(item.nomefile, item.descrizione, item.dataInserimento, item.id)).ToArrayAsync(token);
        return new JsonResult(new IndividualDetails(view?.nome_scientifico ?? row.ScientificName, row.progressivo, row.ipen,
            Localized(row.settore, row.settore_en), Localized(row.collezione, row.collezione_en),
            row.propagatoData, row.note, profile.CanUseLabels, history, documents, images,
            row.latitudine, row.longitudine, CanEditCoordinates(profile), IndividualSearch.IsDead(view?.statoindividuo)), JsonOptions);
    }

    [HttpPost("coordinates")]
    public async Task<IActionResult> UpdateCoordinates(Guid id, [FromBody] CoordinatesInput input, CancellationToken token)
    {
        var (_, profile) = await AccessAsync(token);
        if (!CanEditCoordinates(profile) || !IsMobileWrite())
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }

        if (input.Latitude is not (>= -90m and <= 90m) || input.Longitude is not (>= -180m and <= 180m))
        {
            return BadRequest();
        }

        var latitude = input.Latitude.Value.ToString("0.######", CultureInfo.InvariantCulture);
        var longitude = input.Longitude.Value.ToString("0.######", CultureInfo.InvariantCulture);
        var updated = await db.Individui.Where(item => item.id == id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.latitudine, latitude)
                .SetProperty(item => item.longitudine, longitude), token);
        return updated == 0 ? NotFound() : NoContent();
    }

    [HttpGet("documents/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadDocument(Guid id, Guid attachmentId, CancellationToken token)
    {
        var (_, profile) = await AccessAsync(token);
        if (profile?.CanViewIndividual != true) return Forbid(MobileLoginApprovals.SessionScheme);

        var document = await db.Documenti.AsNoTracking()
            .Where(item => item.id == attachmentId && item.IndividuoId == id && item.tipoEntita == "Individuo")
            .Select(item => new { item.nomefile, item.nomefileFisico, item.mimeType }).FirstOrDefaultAsync(token);
        if (document == null || !IsStoredFileName(document.nomefileFisico)) return NotFound();

        var path = Path.Combine(DocumentFolder(id), document.nomefileFisico);
        return OpenAttachment(path, string.IsNullOrWhiteSpace(document.mimeType) ? ContentType(path) : document.mimeType,
            document.nomefile);
    }

    [HttpGet("images/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadImage(Guid id, Guid attachmentId, CancellationToken token)
    {
        var (_, profile) = await AccessAsync(token);
        if (profile?.CanViewIndividual != true) return Forbid(MobileLoginApprovals.SessionScheme);

        var name = await db.ImmaginiIndividuo.AsNoTracking()
            .Where(item => item.id == attachmentId && item.individuo == id)
            .Select(item => item.nomefile).FirstOrDefaultAsync(token);
        if (!IsStoredFileName(name) || !Path.HasExtension(name)) return NotFound();

        var path = StaticUtils.GetImgPath(id.ToString(), attachmentId.ToString(), name, settings.Value.Pathfile.ImagesBasePath);
        return OpenAttachment(path, ContentType(path));
    }

    private IActionResult OpenAttachment(string path, string contentType, string name = null)
    {
        try
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(stream, contentType, name);
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return NotFound();
        }
    }

    private string DocumentFolder(Guid id)
    {
        var config = settings.Value.Pathfile;
        return Path.Combine(config.DocumentsBasePath, config.EntityDocsRootFolder, config.IndividualDocsFolder, id.ToString());
    }

    private static bool IsStoredFileName(string name) => !string.IsNullOrWhiteSpace(name) && name is not ("." or "..")
        && !name.Contains('\\') && name == Path.GetFileName(name);

    private static string ContentType(string name) => ContentTypes.TryGetContentType(name, out var type) ? type : "application/octet-stream";

    [HttpGet("history/options")]
    public async Task<IActionResult> HistoryOptions(Guid id, CancellationToken token)
    {
        var (_, profile) = await AccessAsync(token);
        if (!CanWrite(profile))
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }
        if (!await ExistsAsync(id, token))
        {
            return NotFound();
        }
        var english = English;
        var states = await db.StatoIndividuo.AsNoTracking().OrderBy(item => item.ordinamento)
            .Select(item => new Choice(item.id,
                english && !string.IsNullOrEmpty(item.descrizione_en) ? item.descrizione_en : item.stato)).ToArrayAsync(token);
        var conditions = await db.Condizioni.AsNoTracking().OrderBy(item => item.ordinamento)
            .Select(item => new Choice(item.id,
                english && !string.IsNullOrEmpty(item.descrizione_en) ? item.descrizione_en : item.condizione)).ToArrayAsync(token);
        return new JsonResult(new HistoryChoices(states, conditions), JsonOptions);
    }

    [HttpPost("history")]
    public async Task<IActionResult> AddHistory(Guid id, [FromBody] HistoryInput input, CancellationToken token)
    {
        var (userId, profile) = await AccessAsync(token);
        if (!CanWrite(profile) || !IsMobileWrite())
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }
        if (!await ExistsAsync(id, token))
        {
            return NotFound();
        }
        if (input.OperationId == Guid.Empty || !await db.StatoIndividuo.AnyAsync(item => item.id == input.State, token)
            || !await db.Condizioni.AnyAsync(item => item.id == input.Condition, token))
        {
            return BadRequest();
        }
        if (await db.StoricoIndividuo.AnyAsync(item => item.id == input.OperationId && item.individuo == id && item.utente == userId, token))
        {
            return NoContent();
        }
        db.StoricoIndividuo.Add(new StoricoIndividuo
        {
            id = input.OperationId, individuo = id, utente = userId, statoIndividuo = input.State,
            condizione = input.Condition, operazioniColturali = input.Notes?.Trim(), dataInserimento = DateTime.Now
        });
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException)
        {
            if (!await db.StoricoIndividuo.AsNoTracking().AnyAsync(row =>
                row.id == input.OperationId && row.individuo == id && row.utente == userId, token))
            {
                throw;
            }
        }
        return NoContent();
    }

    [HttpPost("documents")]
    [RequestSizeLimit(32 * 1024 * 1024)]
    public async Task<IActionResult> AddDocument(Guid id, [FromForm] AttachmentInput input, CancellationToken token)
    {
        var (userId, profile) = await AccessAsync(token);
        if (!CanWrite(profile) || !IsMobileWrite())
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }
        if (!await ExistsAsync(id, token))
        {
            return NotFound();
        }

        var config = settings.Value.Pathfile;
        var maxLength = string.IsNullOrWhiteSpace(config.DocumentsMaxUploadBytes)
            ? config.ImagesMaxUploadBytes : config.DocumentsMaxUploadBytes;
        var name = Path.GetFileName(input.File.FileName.Replace('\\', '/'));
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (!ValidLength(input.File, maxLength) || name.Length is 0 or > 255 || extension.Length is 0 or > 10
            || !(config.AllowedDocExtensions ?? []).Any(item =>
                string.Equals(item.TrimStart('.'), extension[1..], StringComparison.OrdinalIgnoreCase)))
        {
            return BadRequest();
        }
        var documentId = Guid.NewGuid();
        var storedName = documentId + extension;
        var folder = DocumentFolder(id);
        db.Documenti.Add(new Documenti
        {
            id = documentId, tipoEntita = "Individuo", IndividuoId = id,
            nomefile = name, nomefileFisico = storedName, estensione = extension,
            mimeType = ContentType(name),
            dimensioneBytes = input.File.Length, descrizione = input.Description?.Trim(),
            utenteAcquisizione = userId, dataInserimento = DateTime.Now
        });
        await IndividualAttachmentStorage.SaveDocumentAsync(db, folder, storedName, input.File, token);
        return NoContent();
    }

    [HttpPost("images")]
    [RequestSizeLimit(32 * 1024 * 1024)]
    public async Task<IActionResult> AddImage(Guid id, [FromForm] AttachmentInput input, CancellationToken token)
    {
        var (_, profile) = await AccessAsync(token);
        if (!CanWrite(profile) || !IsMobileWrite())
        {
            return Forbid(MobileLoginApprovals.SessionScheme);
        }
        if (!await ExistsAsync(id, token))
        {
            return NotFound();
        }

        var config = settings.Value.Pathfile;
        if (!ValidLength(input.File, config.ImagesMaxUploadBytes))
        {
            return BadRequest();
        }
        if (!OperatingSystem.IsWindows())
        {
            return StatusCode(StatusCodes.Status501NotImplemented);
        }
        var imageId = Guid.NewGuid();
        var author = profile.DisplayName.Length > 50 ? profile.DisplayName[..50] : profile.DisplayName;
        var image = new ImmaginiIndividuo
        {
            id = imageId, individuo = id, nomefile = imageId + ".jpg", autore = author,
            descrizione = input.Description?.Trim(), credits = input.Credits?.Trim(),
            visibile = false, dataInserimento = DateTime.Now,
            predefinita = !await db.ImmaginiIndividuo.AnyAsync(item => item.individuo == id, token)
        };
        if (!await IndividualAttachmentStorage.TrySaveImageAsync(db, config.ImagesBasePath, image, input.File, token))
        {
            return BadRequest();
        }
        return NoContent();
    }

    private static bool ValidLength(IFormFile file, string value) =>
        long.TryParse(value, out var limit) && file.Length > 0 && file.Length <= limit;

    private bool IsMobileWrite() => Request.Headers["X-UPlant-Mobile"] == "1";
    private static bool CanWrite(MobileAuthController.MobileProfile profile) =>
        profile?.CanViewIndividual == true && profile.CanUseLabels;

    private static bool CanEditCoordinates(MobileAuthController.MobileProfile profile) =>
        profile?.CanViewIndividual == true && profile.Roles.Any(role => role is "Administrator" or "Operator");

    private async Task<(Guid, MobileAuthController.MobileProfile)> AccessAsync(CancellationToken token) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? (userId, await MobileAuthController.LoadProfileAsync(db, userId, token)) : (Guid.Empty, null);

    private Task<bool> ExistsAsync(Guid id, CancellationToken token) =>
        db.Individui.AnyAsync(item => item.id == id, token);

    private static bool English => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    private static string Localized(string italian, string english) =>
        English && !string.IsNullOrEmpty(english) ? english : italian;

    public sealed record IndividualDetails(string ScientificName, string Number, string Ipen, string Sector,
        string Collection, DateTime PropagationDate, string Notes, bool CanEdit, HistoryRow[] History,
        Attachment[] Documents, Attachment[] Images, string Latitude, string Longitude, bool CanEditCoordinates, bool IsDead);
    public sealed record CoordinatesInput(decimal? Latitude, decimal? Longitude);
    public sealed record HistoryRow(DateTime Date, string Notes, string State, string Condition, string User, Guid StateId, Guid ConditionId);
    public sealed record Attachment(string Name, string Description, DateTime Date, Guid Id);
    public sealed record Choice(Guid Id, string Name);
    public sealed record HistoryChoices(Choice[] States, Choice[] Conditions);
    public sealed record HistoryInput(Guid OperationId, Guid State, Guid Condition, [StringLength(4000)] string Notes);
    public sealed class AttachmentInput
    {
        [Required] public IFormFile File { get; set; }
        [StringLength(500)] public string Description { get; set; }
        [StringLength(200)] public string Credits { get; set; }
    }
}
