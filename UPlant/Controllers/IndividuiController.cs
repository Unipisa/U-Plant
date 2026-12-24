using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UPlant.Models;
using UPlant.Models.DB;
using Microsoft.AspNetCore.Http;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.Text;
using UPlant.Services;
using Image = System.Drawing.Image;

namespace UPlant.Controllers
{
    [Authorize(Roles = "Administrator,Operator,Reader")]
    public class IndividuiController : BaseController
    {
        private readonly Entities _context;
        private readonly IOptions<AppSettings> _opt;
        private readonly IWebHostEnvironment _env;
        private readonly LanguageService _languageService;

        public IndividuiController(Entities context, IOptions<AppSettings> opt, IWebHostEnvironment env, LanguageService languageService)
        {
            _context = context;
            _opt = opt;
            _env = env;
            _languageService = languageService;

        }
        public async Task<IActionResult> Index(string valida)
        {
            string username = UPlant.Services.UserIdentityHelper.GetUsername(User);
            Guid organizzazione = _context.Users.Where(a => a.UnipiUserName == username).Select(a => a.Organizzazione).FirstOrDefault();
            var query = _context.Individui.Where(i => i.accessioneNavigation.organizzazione == organizzazione);
            if (valida != null)
                query = query.Where(i => i.validazione == false);

            ViewData["Risks"] = await _context.Specie.RiskDetails()
                .Where(r => query.Any(i => i.accessioneNavigation.specie == r.Id)).ToDictionaryAsync(r => r.Id);
            return View(await query
                .Include(i => i.accessioneNavigation).ThenInclude(a => a.specieNavigation)
                .Include(i => i.cartellinoNavigation).Include(i => i.collezioneNavigation)
                .Include(i => i.propagatoModalitaNavigation).Include(i => i.sessoNavigation)
                .Include(i => i.settoreNavigation).ToListAsync());
        }
        [HttpGet("/" + CompactLabelQr.IndividualPath + "{code}", Name = CompactLabelQr.IndividualRouteName)]
        public IActionResult CompactQr(string code) => CompactLabelQr.TryDecode(code, out var id)
            ? RedirectToAction(nameof(Details), new { id })
            : NotFound();

        public async Task<IActionResult> Details(Guid? id, string tipo)
        {
            if (id == null || _context.Individui == null)
            {
                return NotFound();
            }
            //Storico storico = await _context.Storico.Where(x => x.individuo == id).OrderByDescending(x => x.dataInserimento).FirstOrDefaultAsync(m => m.IndividuoNavigation.id == id);
            //Individui individui = await _context.Individui.FindAsync(id);
            var individui = await _context.Individui

                 .Include(i => i.accessioneNavigation).ThenInclude(i => i.specieNavigation).ThenInclude(s => s.genereNavigation)
                 .Include(i => i.cartellinoNavigation)
                 .Include(i => i.tipocartellinoNavigation)
                 .Include(i => i.collezioneNavigation)

                 .Include(i => i.propagatoModalitaNavigation)
                 .Include(i => i.sessoNavigation)
                 .Include(i => i.settoreNavigation)
                 .FirstOrDefaultAsync(m => m.id == id);


            //   .Include(i => i.IndividuoNavigation)
            // .FirstOrDefaultAsync(m => m.IndividuoNavigation.id == id);


            if (individui == null)
            {
                return NotFound();
            }

            ViewBag.list = await _context.StoricoIndividuo.Include(i => i.condizioneNavigation).Include(i => i.statoIndividuoNavigation).Include(i => i.utenteNavigation).Where(x => x.individuo == id).ToListAsync();
            ViewBag.idindividuo = id;
            ViewBag.tipo = tipo;
            ViewBag.maxupload = _opt.Value.Pathfile.ImagesMaxUploadBytes;
            ViewBag.maxuploadDoc = string.IsNullOrWhiteSpace(_opt.Value.Pathfile.DocumentsMaxUploadBytes)
                ? _opt.Value.Pathfile.ImagesMaxUploadBytes
                : _opt.Value.Pathfile.DocumentsMaxUploadBytes;
            ViewBag.allowedDocExtensions = GetAllowedDocExtensions().ToArray();
            ViewBag.list = individui.StoricoIndividuo.OrderByDescending(x => x.dataInserimento).ToList();
            individui.StoricoIndividuo = ViewBag.list;

            var storicoDaInterventoMap = await _context.InterventiAlberi
                .Where(x => x.individuo == id && x.statoIntervento && x.storicoIndividuoId.HasValue)
                .GroupBy(x => x.storicoIndividuoId.Value)
                .Select(g => g.OrderByDescending(x => x.dataultimamodifica ?? x.dataapertura)
                    .Select(x => new { StoricoId = g.Key, InterventoId = x.id })
                    .FirstOrDefault())
                .ToDictionaryAsync(x => x.StoricoId, x => x.InterventoId);

            ViewBag.storicoDaInterventoMap = storicoDaInterventoMap;
            ViewBag.hasInterventi = await _context.InterventiAlberi.AnyAsync(x => x.individuo == id);
            //    ViewBag.list = individui.ListaStoricoIndividui.OrderByDescending(x => x.dataInserimento).ToList();
            //            individui.ListaStoricoIndividui = ViewBag.list;
            ViewBag.list2 = await _context.ImmaginiIndividuo.Include(i => i.individuoNavigation).Where(x => x.individuo == id).ToListAsync();
            ViewBag.list2 = individui.ImmaginiIndividuo.OrderByDescending(x => x.dataInserimento).ToList();
            individui.ImmaginiIndividuo = ViewBag.list2;
            ViewBag.listDocs = await _context.Documenti
                .Where(x => x.tipoEntita == "Individuo" && x.IndividuoId == id)
                .Include(x => x.utenteAcquisizioneNavigation)
                .OrderByDescending(x => x.dataInserimento)
                .ToListAsync();



            ViewData["Risk"] = await _context.Specie.RiskDetails().FirstOrDefaultAsync(r => r.Id == individui.accessioneNavigation.specie);
            return View(individui);
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> EsportaGravoStyle(Guid id, bool regnoTraParentesi, CancellationToken cancellationToken)
        {
            var username = UPlant.Services.UserIdentityHelper.GetUsername(User);
            if (id == Guid.Empty || string.IsNullOrEmpty(username))
            {
                return NotFound();
            }

            var dati = await _context.Individui.AsNoTracking()
                .Where(i => i.id == id && _context.Users.Any(u =>
                    u.UnipiUserName == username && u.IsEnabled &&
                    u.Organizzazione == i.accessioneNavigation.organizzazione))
                .Select(i => i.accessioneNavigation.specieNavigation)
                .Where(s => s != null)
                .Select(s => new
                {
                    NomeScientifico = s.nome_scientifico,
                    NomeComune = s.nome_comune,
                    Famiglia = s.genereNavigation.famigliaNavigation.descrizione,
                    Areale = s.arealeNavigation == null ? null : s.arealeNavigation.descrizione,
                    Regno = s.regnoNavigation == null ? null : s.regnoNavigation.descrizione
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (dati == null || string.IsNullOrWhiteSpace(dati.NomeScientifico))
            {
                return NotFound();
            }

            var regno = CampoGravoStyle(dati.Regno);
            if (regno.StartsWith('(') && regno.EndsWith(')'))
            {
                regno = regno[1..^1].Trim();
            }
            regno = OmettiNonDefinito(regno);
            if (regnoTraParentesi && regno.Length > 0)
            {
                regno = $"({regno})";
            }

            // GravoStyle estrae le liste per posizione, quindi va mantenuta anche una colonna vuota.
            var nomeComune = CampoGravoStyle(dati.NomeComune?.Split(',', 2)[0]);
            var areale = OmettiNonDefinito(CampoGravoStyle(dati.Areale));
            string[] campi =
            [
                CampoGravoStyle(dati.NomeScientifico), nomeComune,
                CampoGravoStyle(dati.Famiglia), areale, regno, areale
            ];
            // Le virgole fanno parte di alcune descrizioni di areali e regni.
            var separatore = campi.Any(campo => campo.Contains(';')) ? '|' : ';';
            if (campi.Any(campo => campo.Contains(separatore)))
            {
                return UnprocessableEntity(_languageService.Getkey("Individuals_GravoStyle_InvalidSeparator").Value);
            }

            var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            byte[] contenuto = [.. utf8.GetPreamble(), .. utf8.GetBytes(string.Join(separatore, campi))];
            const string caratteriNonValidi = "<>:\"/\\|?*";
            var nomeFile = string.Concat(campi[0].Select(c =>
                char.IsControl(c) || caratteriNonValidi.Contains(c) ? '_' : c)).TrimEnd(' ', '.');
            if (nomeFile.Length == 0)
            {
                nomeFile = $"gravostyle-{id:N}";
            }

            var suffisso = separatore == '|' ? "-pipe" : "";
            return File(contenuto, "text/plain; charset=utf-8", $"{nomeFile}{suffisso}.txt");
        }

        private static string OmettiNonDefinito(string valore) =>
            valore.Equals("Non definito", StringComparison.OrdinalIgnoreCase) ||
            valore.Equals("Not defined", StringComparison.OrdinalIgnoreCase) ? "" : valore;

        private static string CampoGravoStyle(string valore) =>
            valore == null ? "" : string.Join(' ', valore.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

        public ActionResult UploadDoc(Guid? id, string tipo)
        {
            if (id == null)
            {
                return NotFound();
            }

            ViewBag.individuo = id;
            ViewBag.tipo = tipo;
            return PartialView();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadDoc(IEnumerable<IFormFile> files, Guid idindividuo, string descrizione, string tipo)
        {
            string username = UPlant.Services.UserIdentityHelper.GetUsername(User);
            Guid utente = _context.Users.Where(a => a.UnipiUserName == username).Select(a => a.Id).FirstOrDefault();
            var maxUpload = Convert.ToDecimal(string.IsNullOrWhiteSpace(_opt.Value.Pathfile.DocumentsMaxUploadBytes)
                ? _opt.Value.Pathfile.ImagesMaxUploadBytes
                : _opt.Value.Pathfile.DocumentsMaxUploadBytes);

            foreach (var file in files)
            {
                if (file.Length <= 0 || file.Length > maxUpload)
                {
                    AddPageAlerts(PageAlertType.Error, _languageService.Getkey("Message_15").ToString());
                    TempData["MsgErr"] = _languageService.Getkey("Message_15").ToString();
                    return RedirectToAction("Details", "Individui", new { id = idindividuo, tipo = tipo });
                }

                string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
                var allowedDocExtensions = GetAllowedDocExtensions();

                if (!allowedDocExtensions.Contains(extension))
                {
                    AddPageAlerts(PageAlertType.Error, _languageService.Getkey("Message_13").ToString());
                    TempData["MsgErr"] = _languageService.Getkey("Message_13").ToString();
                    return RedirectToAction("Details", "Individui", new { id = idindividuo, tipo = tipo });
                }

                var documentoId = Guid.NewGuid();
                var documento = new Documenti
                {
                    id = documentoId,
                    tipoEntita = "Individuo",
                    IndividuoId = idindividuo,
                    nomefile = Path.GetFileName(file.FileName),
                    nomefileFisico = documentoId + extension,
                    estensione = extension,
                    mimeType = file.ContentType,
                    dimensioneBytes = file.Length,
                    descrizione = descrizione,
                    utenteAcquisizione = utente,
                    dataInserimento = DateTime.Now
                };

                _context.Documenti.Add(documento);
                await _context.SaveChangesAsync();

                string folder = Path.Combine(_opt.Value.Pathfile.DocumentsBasePath, _opt.Value.Pathfile.EntityDocsRootFolder, _opt.Value.Pathfile.IndividualDocsFolder, idindividuo.ToString());
                Directory.CreateDirectory(folder);
                string filePath = Path.Combine(folder, documento.nomefileFisico);
                await using var fileStream = new FileStream(filePath, FileMode.Create);
                await file.CopyToAsync(fileStream);
            }

            AddPageAlerts(PageAlertType.Success, _languageService.Getkey("Message_9").ToString());
            TempData["MsgSucc"] = _languageService.Getkey("Message_9").ToString();
            return RedirectToAction("Details", "Individui", new { id = idindividuo, tipo = tipo });
        }

        public async Task<IActionResult> DownloadDoc(Guid id, Guid individuo)
        {
            var documento = await _context.Documenti.FirstOrDefaultAsync(x => x.id == id && x.tipoEntita == "Individuo" && x.IndividuoId == individuo);
            if (documento == null)
            {
                return NotFound();
            }

            string path = Path.Combine(_opt.Value.Pathfile.DocumentsBasePath, _opt.Value.Pathfile.EntityDocsRootFolder, _opt.Value.Pathfile.IndividualDocsFolder, individuo.ToString(), documento.nomefileFisico);
            if (!System.IO.File.Exists(path))
            {
                return NotFound();
            }

            var fs = System.IO.File.OpenRead(path);
            return File(fs, string.IsNullOrWhiteSpace(documento.mimeType) ? "application/octet-stream" : documento.mimeType, documento.nomefile);
        }
        public async Task<IActionResult> ViewDoc(Guid id, Guid individuo)
        {
            var documento = await _context.Documenti.FirstOrDefaultAsync(x => x.id == id && x.tipoEntita == "Individuo" && x.IndividuoId == individuo);
            if (documento == null)
            {
                return NotFound();
            }

            string path = Path.Combine(_opt.Value.Pathfile.DocumentsBasePath, _opt.Value.Pathfile.EntityDocsRootFolder, _opt.Value.Pathfile.IndividualDocsFolder, individuo.ToString(), documento.nomefileFisico);
            if (!System.IO.File.Exists(path))
            {
                return NotFound();
            }

            var fs = System.IO.File.OpenRead(path);
            return File(fs, string.IsNullOrWhiteSpace(documento.mimeType) ? "application/octet-stream" : documento.mimeType);
        }

        private HashSet<string> GetAllowedDocExtensions()
        {
            var extensions = (_opt.Value.Pathfile.AllowedDocExtensions ?? Array.Empty<string>())
                .Select(x => x.StartsWith(".") ? x.ToLowerInvariant() : "." + x.ToLowerInvariant())
                .ToHashSet();
            return extensions;
        }

        public ActionResult DeleteDoc(Guid? id, Guid individuo, string tipo)
        {
            if (id == null)
            {
                return PartialView();
            }

            ViewBag.documento = id;
            ViewBag.individuo = individuo;
            ViewBag.tipo = tipo;
            return PartialView();
        }

        [HttpPost, ActionName("DeleteDoc")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteDocConfirmed(Guid id, Guid individuo, string tipo)
        {
            var documento = await _context.Documenti.FirstOrDefaultAsync(x => x.id == id && x.tipoEntita == "Individuo" && x.IndividuoId == individuo);
            if (documento != null)
            {
                string path = Path.Combine(_opt.Value.Pathfile.DocumentsBasePath, _opt.Value.Pathfile.EntityDocsRootFolder, _opt.Value.Pathfile.IndividualDocsFolder, individuo.ToString(), documento.nomefileFisico);
                if (System.IO.File.Exists(path))
                {
                    System.IO.File.Delete(path);
                }

                _context.Documenti.Remove(documento);
                await _context.SaveChangesAsync();
            }

            return RedirectToAction("Details", "Individui", new { id = individuo, tipo = tipo });
        }


        //creo vista parziale per il dettaglio
        public ActionResult UploadImg(Guid? id, string tipo)
        {

            if (id == null)
            {
                return NotFound();
            }

            ViewBag.listaimg = _context.ImmaginiIndividuo.Where(a => a.individuo == id);
            ViewBag.individuo = id;
            ViewBag.tipo = tipo;
            return PartialView();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadImg(IEnumerable<IFormFile> files, Guid idindividuo, string descrizione, string credits, string tipo)

        {
            string username = UPlant.Services.UserIdentityHelper.GetUsername(User);
            string autore = _context.Users.Where(a => a.UnipiUserName == username).Select(a => a.Name + " " + a.LastName).FirstOrDefault();

            // var cognome = @User.Identities.FirstOrDefault()?.Claims?.Where(c => c.Type == "family_name").FirstOrDefault()?.Value;
            // var nome = @User.Identities.FirstOrDefault()?.Claims?.Where(c => c.Type == "given_name").FirstOrDefault()?.Value;
            // Do something with your files

            var t = _opt.Value;

            foreach (var file in files)
            {


                if (file.Length > 0 && file.Length <= Convert.ToDecimal(t.Pathfile.ImagesMaxUploadBytes))

                {
                    try
                    {
                        string estensione1 = Path.GetExtension(file.FileName);
                        if (estensione1.ToLower() == ".heic" || estensione1.ToLower() == ".heif" || estensione1 == ".hevc" || estensione1.ToLower() == ".png" || estensione1.ToLower() == ".jpg" || estensione1.ToLower() == ".jpeg") //ho modificato il file .heic in jpeg forzatamente
                        {
                            estensione1 = ".jpg";
                        }

                        var containdimma = _context.ImmaginiIndividuo.Where(x => x.individuo == idindividuo).Count();
                        ImmaginiIndividuo immagini = new ImmaginiIndividuo();

                        //immagini.id = Guid.NewGuid().ToString("N");
                        immagini.individuo = idindividuo;
                        immagini.descrizione = descrizione;
                        immagini.dataInserimento = DateTime.Now;
                        immagini.autore = autore;
                        immagini.nomefile = idindividuo.ToString() + '_' + DateTime.Now.ToString("yyyyMMddHHmm") + estensione1; //file.FileName.ToLower(); //se il nome ha estensione maiuscola crea problemi
                        immagini.visibile = false;
                        if (containdimma == 0)
                        {
                            immagini.predefinita = true;
                        }
                        else
                        {
                            immagini.predefinita = false;
                        }
                        immagini.credits = credits;

                        await using var imageStream = file.OpenReadStream();
                        try
                        {
                            if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
                            {
                                throw new PlatformNotSupportedException("Image uploads require Windows.");
                            }

                            using var image = Image.FromStream(imageStream);
                        }
                        catch (Exception)
                        {
                            AddPageAlerts(PageAlertType.Error, _languageService.Getkey("Message_13").ToString());
                            TempData["MsgErr"] = _languageService.Getkey("Message_13").ToString();
                            return RedirectToAction("Details", "Individui", new { id = idindividuo, tipo = tipo });
                        }

                        imageStream.Position = 0;




                        if (ModelState.IsValid)
                        {

                            _context.ImmaginiIndividuo.Add(immagini);
                            await _context.SaveChangesAsync();
                        }


                        string estensione = Path.GetExtension(immagini.nomefile);

                        if (estensione.ToLower() == ".heic" || estensione.ToLower() == ".heif" || estensione == ".hevc" || estensione.ToLower() == ".png" || estensione.ToLower() == ".jpg" || estensione.ToLower() == ".jpeg") //ho modificato il file .heic in jpeg forzatamente
                        {
                            estensione = ".jpg";
                        }
                        string filename = StaticUtils.SetImgPath(immagini.individuo.ToString(), immagini.id + estensione, t.Pathfile.ImagesBasePath);

                        if (file.Length > 0)
                        {
                            string filePath = Path.Combine(t.Pathfile.ImagesBasePath, filename);
                            await using (Stream fileStream = new FileStream(filePath, FileMode.Create))
                            {
                                await imageStream.CopyToAsync(fileStream);
                            }
                        }


                        //file.SaveAs(filename);
                        //creo thumb
                        string path = StaticUtils.GetImgPath(immagini.individuo.ToString(), immagini.id.ToString(), immagini.nomefile, t.Pathfile.ImagesBasePath);
                        if (System.IO.File.Exists(path))
                        {
                            string filenamethumb = StaticUtils.SetThumbImgPath(immagini.individuo.ToString(), immagini.id + estensione, t.Pathfile.ImagesBasePath);
                            StaticUtils.ResizeAndSave(filename, filenamethumb, 400, true);

                        }
                        AddPageAlerts(PageAlertType.Success, _languageService.Getkey("Message_9").ToString());
                        TempData["MsgSucc"] = _languageService.Getkey("Message_9").ToString();

                    }
                    catch (Exception ex)
                    {
                        AddPageAlerts(PageAlertType.Error, _languageService.Getkey("Message_13").ToString());
                        TempData["MsgErr"] = _languageService.Getkey("Message_13").ToString() + ex.Message.ToString();
                        return RedirectToAction("Details", "Individui", new { id = idindividuo, tipo = tipo });
                    }
                }
                else
                {
                    AddPageAlerts(PageAlertType.Error, _languageService.Getkey("Message_15").ToString());
                    TempData["MsgErr"] = _languageService.Getkey("Message_15").ToString();
                    return RedirectToAction("Details", "Individui", new { id = idindividuo, tipo = tipo });
                }


            }

            return RedirectToAction("Details", "Individui", new { id = idindividuo, tipo = tipo });

        }
        public ActionResult ViewImg(Guid individuo, string img, string filename)
        {

            string filePath = StaticUtils.GetThumbImgPath(individuo.ToString(), img, filename, _opt.Value.Pathfile.ImagesBasePath);
            var fileExists = System.IO.File.Exists(filePath);

            if (fileExists)
            {
                var fs = System.IO.File.OpenRead(filePath);
                return File(fs, "image/jpeg", filename);
            }
            else
            {
                AddPageAlerts(PageAlertType.Warning, _languageService.Getkey("Message_11").ToString());
                TempData["MsgAle"] = _languageService.Getkey("Message_11").ToString();
                return RedirectToAction("Details", "Individui", new { id = individuo });
            }



        }
        public ActionResult Download(Guid individuo, string img, string filename)
        {



            string filePath = StaticUtils.GetImgPath(individuo.ToString(), img, filename, _opt.Value.Pathfile.ImagesBasePath);

            var fileExists = System.IO.File.Exists(filePath);
            var fs = System.IO.File.OpenRead(filePath);
            return File(fs, "image/jpeg", filename);


        }

        public async Task<IActionResult> ShowHidden(Guid individuo, Guid img, string tipo)
        {
            var immagini = await _context.ImmaginiIndividuo
                .Include(i => i.individuoNavigation)
                .FirstOrDefaultAsync(m => m.id == img);

            //  ImmaginiIndividuo immagini = _context.ImmaginiIndividuo.Find(img);

            immagini.visibile = !immagini.visibile;
            _context.Entry(immagini).State = EntityState.Modified;
            _context.SaveChanges();

            return RedirectToAction("Details", "Individui", new { id = individuo, tipo = tipo });

        }
        public ActionResult FlipThumb(Guid individuo, string img, string filename, string tipo)
        {
            try
            {
                if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
                {
                    throw new PlatformNotSupportedException("Thumbnail rotation requires Windows.");
                }

                string path = StaticUtils.GetThumbImgPath(individuo.ToString(), img, filename, _opt.Value.Pathfile.ImagesBasePath);
                using var imgPhoto = Image.FromFile(path);
                imgPhoto.RotateFlip(RotateFlipType.Rotate90FlipNone);
                imgPhoto.Save(path);


            }
            catch (Exception ex)
            {
                TempData["MsgErr"] = "Errore FlitThumb :" + ex.Message.ToString();
                return RedirectToAction("Details", "Individui", new { id = individuo, tipo = tipo });
            }
            return RedirectToAction("Details", "Individui", new { id = individuo, tipo = tipo });
        }

        //public async Task<IActionResult> Details(Guid? id)
        public async Task<IActionResult> Default(Guid individuo, Guid img, string tipo)
        {

            var gruppoimmagini = _context.ImmaginiIndividuo.Where(x => x.individuo == individuo).ToList();

            foreach (ImmaginiIndividuo imma in gruppoimmagini)
            {
                imma.predefinita = false;
            }
            _context.SaveChanges();


            var immagini = await _context.ImmaginiIndividuo
                .Include(i => i.individuoNavigation)
                .FirstOrDefaultAsync(m => m.id == img);

            immagini.predefinita = true;
            _context.Entry(immagini).State = EntityState.Modified;
            _context.SaveChanges();

            return RedirectToAction("Details", "Individui", new { id = individuo, tipo = tipo });

        }



        public ActionResult DeleteImg(Guid? id, string tipo)
        {
            if (id == null)
            {
                AddPageAlerts(PageAlertType.Error, _languageService.Getkey("Message_12").ToString());
                TempData["MsgErr"] = _languageService.Getkey("Message_12").ToString();
                return PartialView();
            }
            ViewBag.individuo = id;
            ViewBag.tipo = tipo;

            return PartialView();
        }

        // POST
        [HttpPost, ActionName("DeleteImg")]
        [ValidateAntiForgeryToken]
        public ActionResult DeleteImgConfirmed(Guid id, string tipo)
        {

            ImmaginiIndividuo immagini = _context.ImmaginiIndividuo.Find(id);
            Guid numeroindividuo = immagini.individuo;

            string path = StaticUtils.GetImgPath(immagini.individuo.ToString(), immagini.id.ToString(), immagini.nomefile, _opt.Value.Pathfile.ImagesBasePath);
            string paththumb = StaticUtils.GetThumbImgPath(immagini.individuo.ToString(), immagini.id.ToString(), immagini.nomefile, _opt.Value.Pathfile.ImagesBasePath);
            if (System.IO.File.Exists(path))
            {
                try
                {

                    System.IO.File.SetAttributes(path, FileAttributes.Normal);
                    System.IO.File.Delete(path);
                    System.IO.File.SetAttributes(paththumb, FileAttributes.Normal);
                    System.IO.File.Delete(paththumb);
                    ViewBag.deleteSuccess = "true";
                }
                catch (System.IO.IOException e)
                {
                    Console.WriteLine(e.Message);
                }


            }

            if (immagini.predefinita == true)
            {
                IEnumerable<ImmaginiIndividuo> gruppoimmagini = _context.ImmaginiIndividuo.Where(x => x.individuo == numeroindividuo && x.predefinita == false).ToList();
                //sostituisco predefinita
                int numerorighe = 0;
                if (gruppoimmagini.Count() > 0)
                {
                    foreach (var x in gruppoimmagini)
                    {

                        numerorighe = numerorighe + 1;

                        if (numerorighe == 1)
                        {
                            x.predefinita = true;
                            _context.Entry(x).State = EntityState.Modified;

                            _context.SaveChanges();
                        }
                    }
                }
            }
            _context.ImmaginiIndividuo.Remove(immagini);
            _context.SaveChanges();

            return RedirectToAction("Details", "Individui", new { id = numeroindividuo, tipo = tipo });


        }







        // GET: Individui/Create

        public ActionResult Create(Guid idaccessione, string tipo)
        {
            var accessione = _context.Accessioni
                .Include(s => s.specieNavigation)
                .FirstOrDefault(m => m.id == idaccessione);
            if (accessione == null)
            {
                return NotFound();
            }

            var storico = new StoricoIndividuo
            {
                individuoNavigation = new Individui
                {
                    accessione = idaccessione,
                    propagatoData = DateTime.Today
                }
            };
            PopulateCreateForm(accessione, storico, tipo);
            return View(storico);
        }

        private void PopulateCreateForm(Accessioni accessione, StoricoIndividuo storico, string tipo)
        {
            var individuo = storico.individuoNavigation;
            ViewBag.accessione = accessione.id;
            ViewBag.nome_scientifico = accessione.specieNavigation?.nome_scientifico;
            ViewData["Risk"] = _context.Specie.RiskDetails().FirstOrDefault(r => r.Id == accessione.specie);
            ViewBag.progressivo = accessione.progressivo;
            ViewBag.accvecprog = accessione.vecchioprogressivo;
            ViewBag.tipo = tipo;
            var linguacorrente = _languageService.GetCurrentCulture();

            if (linguacorrente == "en-US")
            {
                ViewBag.sesso = new SelectList(_context.Sesso.OrderByDescending(a => a.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", individuo.sesso);
                ViewBag.collezione = new SelectList(_context.Collezioni.Where(x => x.settore == individuo.settore).OrderBy(a => a.collezione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.collezione_en) ? a.collezione : a.collezione_en }), "id", "Desc", individuo.collezione);
                ViewBag.settore = new SelectList(_context.Settori.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.settore_en) ? a.settore : a.settore_en }), "id", "Desc", individuo.settore);
                ViewBag.cartellino = new SelectList(_context.Cartellini.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", individuo.cartellino);
                ViewBag.tipocartellino = new SelectList(_context.TipoCartellino.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", individuo.tipocartellino);
                ViewBag.propagatoModalita = new SelectList(_context.ModalitaPropagazione.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.propagatoModalita : a.descrizione_en }), "id", "Desc", individuo.propagatoModalita);
                ViewBag.statoindividuo = new SelectList(_context.StatoIndividuo.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.stato : a.descrizione_en }), "id", "Desc", storico.statoIndividuo);
                ViewBag.condizione = new SelectList(_context.Condizioni.OrderBy(p => p.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.condizione : a.descrizione_en }), "id", "Desc", storico.condizione);

            }
            else
            {
                ViewBag.sesso = new SelectList(_context.Sesso.OrderByDescending(a => a.descrizione), "id", "descrizione", individuo.sesso);
                ViewBag.collezione = new SelectList(_context.Collezioni.Where(x => x.settore == individuo.settore).OrderBy(a => a.collezione), "id", "collezione", individuo.collezione);
                ViewBag.settore = new SelectList(_context.Settori.OrderBy(a => a.ordinamento), "id", "settore", individuo.settore);
                ViewBag.cartellino = new SelectList(_context.Cartellini.OrderBy(a => a.ordinamento), "id", "descrizione", individuo.cartellino);
                ViewBag.tipocartellino = new SelectList(_context.TipoCartellino.OrderBy(a => a.ordinamento), "id", "descrizione", individuo.tipocartellino);
                ViewBag.propagatoModalita = new SelectList(_context.ModalitaPropagazione.OrderBy(a => a.ordinamento), "id", "propagatoModalita", individuo.propagatoModalita);
                ViewBag.statoindividuo = new SelectList(_context.StatoIndividuo.OrderBy(a => a.ordinamento), "id", "stato", storico.statoIndividuo);
                ViewBag.condizione = new SelectList(_context.Condizioni.OrderBy(p => p.ordinamento), "id", "condizione", storico.condizione);

            }
            ViewBag.latitudine = individuo.latitudine;
            ViewBag.longitudine = individuo.longitudine;
        }

        // POST: Individui/Create
        // Per proteggere da attacchi di overposting, abilitare le proprietà a cui eseguire il binding. 
        // Per ulteriori dettagli, vedere https://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        //public ActionResult Create([Bind(Include = "id,accessione,individuo,progressivo,sesso,propagatoData,propagatoModalita,settore,collezione,indexSeminum,destinazioni,note")] Individui individui)
        public async Task<IActionResult> Create(Guid accessione, Guid idindividuo, string progressivo,
                                   Guid sesso, string propagatoData, Guid propagatoModalita, Guid settore, Guid collezione,// non mi serve la famiglia e il genere
                                   bool indexSeminum, string destinazioni, string note, Guid statoindividuo,
                                   Guid condizione, string operazioniColturali, Guid cartellino, Guid tipocartellino, string vecchioprogressivo, string accvecprog, string latitudine, string longitudine, string tipo)  // solo campi 


        {
            var parent = await _context.Accessioni
                .Include(x => x.specieNavigation)
                .FirstOrDefaultAsync(x => x.id == accessione);
            if (parent == null)
            {
                return NotFound();
            }

            var username = UPlant.Services.UserIdentityHelper.GetUsername(User);
            var utente = await _context.Users
                .Where(x => x.UnipiUserName == username && x.IsEnabled)
                .Select(x => x.Id).FirstOrDefaultAsync();
            if (utente == Guid.Empty)
            {
                ModelState.AddModelError(string.Empty, "Utente non riconosciuto. Esci e accedi nuovamente.");
            }

            if (!DateTime.TryParse(propagatoData, out var dataPropagazione))
            {
                ModelState.AddModelError(nameof(propagatoData), "Inserisci una data di propagazione valida.");
                ModelState.SetModelValue("individuoNavigation.propagatoData", propagatoData, propagatoData);
            }

            if (collezione == Guid.Empty)
            {
                collezione = await _context.Collezioni
                    .Where(x => x.settore == settore && x.collezione.Contains("Non "))
                    .Select(x => x.id).FirstOrDefaultAsync();
            }
            if (collezione == Guid.Empty || !await _context.Collezioni.AnyAsync(x => x.id == collezione && x.settore == settore))
            {
                ModelState.AddModelError(nameof(collezione), "Seleziona una collezione valida per il settore indicato.");
            }

            if (!TryNormalizeCoordinates(ref latitudine, ref longitudine, out var coordinateError))
            {
                ModelState.AddModelError(string.Empty, coordinateError);
            }

            var individuo = new Individui
            {
                accessione = accessione,
                sesso = sesso,
                cartellino = cartellino,
                tipocartellino = tipocartellino,
                propagatoData = dataPropagazione,
                propagatoModalita = propagatoModalita,
                settore = settore,
                collezione = collezione,
                indexSeminum = indexSeminum,
                destinazioni = destinazioni,
                note = note,
                latitudine = latitudine,
                longitudine = longitudine,
                validazione = true
            };
            if (!string.IsNullOrEmpty(accvecprog))
            {
                individuo.vecchioprogressivo = string.IsNullOrEmpty(vecchioprogressivo)
                    ? accvecprog : accvecprog + "/" + vecchioprogressivo;
            }
            var storico = new StoricoIndividuo
            {
                individuoNavigation = individuo,
                statoIndividuo = statoindividuo,
                condizione = condizione,
                operazioniColturali = operazioniColturali,
                dataInserimento = DateTime.Now,
                utente = utente
            };

            if (ModelState.IsValid)
            {
                individuo.progressivo = nextProg(accessione);
                try
                {
                    // Saving the related graph uses one database transaction.
                    _context.StoricoIndividuo.Add(storico);
                    await _context.SaveChangesAsync();
                    AddPageAlerts(PageAlertType.Success, _languageService.Getkey("Message_5").ToString());
                    TempData["MsgSucc"] = _languageService.Getkey("Message_5").ToString();
                    return RedirectToAction("Details", "Accessioni", new { id = accessione, tipo });
                }
                catch (DbUpdateException ex)
                {
                    HttpContext.RequestServices.GetRequiredService<ILogger<IndividuiController>>()
                        .LogError(ex, "Errore durante la creazione dell'individuo per l'accessione {AccessioneId}", accessione);
                    ModelState.AddModelError(string.Empty, "Impossibile salvare l'individuo e lo storico. Verifica i dati e riprova.");
                }
            }

            PopulateCreateForm(parent, storico, tipo);
            return View(storico);
        }

        // GET: Individui/Edit/5
        public async Task<IActionResult> Edit(Guid? id, string tipo)
        {
            if (id == null)
            {
                return new BadRequestResult();
            }
            Individui individui = await _context.Individui.Include(i => i.accessioneNavigation).ThenInclude(i => i.specieNavigation)
                .Include(i => i.cartellinoNavigation)
                .Include(i => i.tipocartellinoNavigation)
                .Include(i => i.collezioneNavigation)

                .Include(i => i.propagatoModalitaNavigation)
                .Include(i => i.sessoNavigation)
                .Include(i => i.settoreNavigation)
                .FirstOrDefaultAsync(m => m.id == id);

            if (individui == null)
            {
                return NotFound();
            }
            ViewBag.tipo = tipo;

            var linguacorrente = _languageService.GetCurrentCulture();

            if (linguacorrente == "en-US")
            {
                ViewBag.propagatoModalita = new SelectList(_context.ModalitaPropagazione.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.propagatoModalita : a.descrizione_en }), "id", "Desc", individui.propagatoModalita);
                ViewBag.sesso = new SelectList(_context.Sesso.OrderByDescending(a => a.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", individui.sesso);
                ViewBag.collezione = new SelectList(_context.Collezioni.Where(x => x.settore == individui.settore).OrderBy(a => a.collezione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.collezione_en) ? a.collezione : a.collezione_en }), "id", "Desc", individui.collezione);
                ViewBag.settore = new SelectList(_context.Settori.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.settore_en) ? a.settore : a.settore_en }), "id", "Desc", individui.settore);
                ViewBag.cartellino = new SelectList(_context.Cartellini.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", individui.cartellino);
                ViewBag.tipocartellino = new SelectList(_context.TipoCartellino.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", individui.tipocartellino);

            }
            else
            {
                ViewBag.propagatoModalita = new SelectList(_context.ModalitaPropagazione.OrderBy(a => a.ordinamento), "id", "propagatoModalita", individui.propagatoModalita);
                ViewBag.sesso = new SelectList(_context.Sesso.OrderByDescending(a => a.descrizione), "id", "descrizione", individui.sesso);

                ViewBag.collezione = new SelectList(_context.Collezioni.Where(x => x.settore == individui.settore).OrderBy(a => a.collezione), "id", "collezione", individui.collezione);
                ViewBag.settore = new SelectList(_context.Settori.OrderBy(a => a.ordinamento), "id", "settore", individui.settore);
                ViewBag.cartellino = new SelectList(_context.Cartellini.OrderBy(a => a.ordinamento), "id", "descrizione", individui.cartellino);
                ViewBag.tipocartellino = new SelectList(_context.TipoCartellino.OrderBy(a => a.ordinamento), "id", "descrizione", individui.tipocartellino);



            }


            var storicoesite = _context.StoricoIndividuo.Where(x => x.individuo == individui.id).FirstOrDefault();
            if (storicoesite != null)
            {
                StoricoIndividuo storico = _context.StoricoIndividuo.Where(x => x.individuo == individui.id).OrderByDescending(x => x.dataInserimento).First();

                if (linguacorrente == "en-US")
                {


                    ViewBag.statoindividuo = _context.StatoIndividuo.Where(x => x.id == storico.statoIndividuo).Select(a => new { stato = string.IsNullOrEmpty(a.descrizione_en) ? a.stato : a.descrizione_en }).Single().stato;
                    ViewBag.condizione = _context.Condizioni.Where(x => x.id == storico.condizione).Select(a => new { condizione = string.IsNullOrEmpty(a.descrizione_en) ? a.condizione : a.descrizione_en }).Single().condizione;
                }
                else
                {
                    ViewBag.statoindividuo = _context.StatoIndividuo.Where(x => x.id == storico.statoIndividuo).Single().stato;
                    ViewBag.condizione = _context.Condizioni.Where(x => x.id == storico.condizione).Single().condizione;
                }



                ViewBag.operazioniColturali = storico.operazioniColturali;
                ViewBag.esiste = "ok";
            }

            ViewData["Risk"] = await _context.Specie.RiskDetails().FirstOrDefaultAsync(r => r.Id == individui.accessioneNavigation.specie);
            return View(individui);
        }

        // POST: Individui/Edit/5
        // Per proteggere da attacchi di overposting, abilitare le proprietà a cui eseguire il binding. 
        // Per ulteriori dettagli, vedere https://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        //  public ActionResult Edit([Bind(Include = "id,accessione,individuo,progressivo,sesso,propagatoData,propagatoModalita,settore,collezione,cartellino,statoindividuo,condizione,indexSeminum,destinazioni,note")] Individui individui)
        public async Task<IActionResult> Edit(Guid id, Guid sesso, string propagatoData, Guid propagatoModalita, Guid settore, Guid collezione,
                                   bool indexSeminum, string destinazioni, string note, string statoindividuo,
                                   Guid condizione, string operazioniColturali, Guid cartellino, Guid tipocartellino, string vecchioprogressivo, string longitudine, string latitudine, string tipo)



        {
            Individui individui = await _context.Individui.Include(i => i.accessioneNavigation)
                .Include(i => i.propagatoModalitaNavigation)
                .Include(i => i.cartellinoNavigation)
                .Include(i => i.tipocartellinoNavigation)
                .Include(i => i.collezioneNavigation)
                .Include(i => i.propagatoModalitaNavigation)
                .Include(i => i.sessoNavigation)
                .Include(i => i.settoreNavigation)
                .FirstOrDefaultAsync(m => m.id == id);



            // Storico storico = db.Storico.Where(x => x.individuo == id).Single(); 
            if (individui == null)
            {
                return NotFound();
            }
            ViewBag.tipo = tipo;
            StoricoIndividuo storico = _context.StoricoIndividuo.Where(x => x.individuo == individui.id).OrderByDescending(x => x.dataInserimento).FirstOrDefault();
            var propagationDate = individui.propagatoData;
            if (!string.IsNullOrWhiteSpace(propagatoData) && !DateTime.TryParse(propagatoData, out propagationDate))
            {
                ModelState.AddModelError(nameof(propagatoData), "Inserisci una data di propagazione valida.");
            }
            if (!await _context.Collezioni.AnyAsync(x => x.id == collezione && x.settore == settore))
            {
                ModelState.AddModelError(nameof(collezione), "Seleziona una collezione valida per il settore indicato.");
            }
            individui.settore = settore;
            individui.collezione = collezione;
            //var storicoesite = _context.Storico.Where(x => x.individuo == individui.id).FirstOrDefault();
            if (!TryNormalizeCoordinates(ref latitudine, ref longitudine, out string coordinateError))
            {
                ModelState.AddModelError(string.Empty, coordinateError);
            }

            if (ModelState.IsValid)
            {

                individui.sesso = sesso;
                if (propagatoData != "")
                {
                    individui.propagatoData = propagationDate;
                }
                individui.propagatoModalita = propagatoModalita;
                individui.settore = settore;
                individui.collezione = collezione;
                individui.cartellino = cartellino;
                individui.tipocartellino = tipocartellino;
                individui.indexSeminum = indexSeminum;
                individui.destinazioni = destinazioni;
                individui.note = note;
                individui.vecchioprogressivo = vecchioprogressivo;
                individui.longitudine = longitudine;
                individui.latitudine = latitudine;

                _context.Entry(individui).State = EntityState.Modified;
                //db.Entry(storico).State = EntityState.Modified;

                //storico.operazioniColturali = operazioniColturali;
                //storico.condizione = condizione;
                //storico.statoIndividuo = statoindividuo;



                try
                {
                    await _context.SaveChangesAsync();
                    return RedirectToAction("Create", "StoricoIndividuo", new { idindividuo = individui.id, tipo, damodifica = "ok" });
                }
                catch (DbUpdateException ex)
                {
                    HttpContext.RequestServices.GetRequiredService<ILogger<IndividuiController>>()
                        .LogError(ex, "Errore durante l'aggiornamento dell'individuo {IndividuoId}", id);
                    ModelState.AddModelError(string.Empty, "Impossibile aggiornare l'individuo. Verifica i dati e riprova.");
                }
                //  return RedirectToAction("../StoricoIndivi/Create", new { idindividuo = individui.id, damodifica = "ok" });
            }

            var linguacorrente = _languageService.GetCurrentCulture();

            if (linguacorrente == "en-US")
            {
                ViewBag.propagatoModalita = new SelectList(_context.ModalitaPropagazione.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.propagatoModalita : a.descrizione_en }), "id", "Desc", individui.propagatoModalita);
                ViewBag.sesso = new SelectList(_context.Sesso.OrderByDescending(a => a.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", individui.sesso);
                ViewBag.collezione = new SelectList(_context.Collezioni.Where(x => x.settore == individui.settore).OrderBy(a => a.collezione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.collezione_en) ? a.collezione : a.collezione_en }), "id", "Desc", individui.collezione);
                ViewBag.settore = new SelectList(_context.Settori.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.settore_en) ? a.settore : a.settore_en }), "id", "Desc", individui.settore);
                ViewBag.cartellino = new SelectList(_context.Cartellini.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", individui.cartellino);
                ViewBag.tipocartellino = new SelectList(_context.TipoCartellino.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", individui.tipocartellino);


            }
            else
            {
                ViewBag.propagatoModalita = new SelectList(_context.ModalitaPropagazione.OrderBy(a => a.ordinamento), "id", "propagatoModalita", individui.propagatoModalita);
                ViewBag.sesso = new SelectList(_context.Sesso, "id", "descrizione", individui.sesso);
                ViewBag.settore = new SelectList(_context.Settori.OrderBy(a => a.ordinamento), "id", "settore", individui.settore);
                ViewBag.collezione = new SelectList(_context.Collezioni.Where(x => x.settore == individui.settore).OrderBy(a => a.collezione), "id", "collezione", individui.collezione);
                ViewBag.cartellino = new SelectList(_context.Cartellini.OrderBy(a => a.ordinamento), "id", "descrizione", individui.cartellino);
                ViewBag.tipocartellino = new SelectList(_context.TipoCartellino.OrderBy(a => a.ordinamento), "id", "descrizione", individui.tipocartellino);

            }





            if (storico != null)
            {
                if (linguacorrente == "en-US")
                {
                    ViewBag.statoindividuo = _context.StatoIndividuo.Where(x => x.id == storico.statoIndividuo).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.stato : a.descrizione_en }).Single().Desc;
                    ViewBag.condizione = _context.Condizioni.Where(x => x.id == storico.condizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.condizione : a.descrizione_en }).Single().Desc;
                }
                else
                {
                    ViewBag.statoindividuo = _context.StatoIndividuo.Where(x => x.id == storico.statoIndividuo).Single().stato;
                    ViewBag.condizione = _context.Condizioni.Where(x => x.id == storico.condizione).Single().condizione;
                }



                // Storico storico = _context.Storico.Where(x => x.individuo == individui.id).OrderByDescending(x => x.dataInserimento).First();




                ViewBag.operazioniColturali = storico.operazioniColturali;
                ViewBag.esiste = "ok";
            }


            if (TempData["MsgAle"] != null)
                ViewBag.MsgAle = TempData["MsgAle"];
            if (TempData["MsgErr"] != null)
                ViewBag.MsgErr = TempData["MsgErr"];
            if (TempData["MsgAck"] != null)
                ViewBag.MsgAck = TempData["MsgAck"];
            return View(individui);
        }

        private static bool TryNormalizeCoordinates(ref string latitudine, ref string longitudine, out string error)
        {
            error = null;
            latitudine = NormalizeCoordinateString(latitudine);
            longitudine = NormalizeCoordinateString(longitudine);

            if (string.IsNullOrWhiteSpace(latitudine) && string.IsNullOrWhiteSpace(longitudine))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(latitudine) || string.IsNullOrWhiteSpace(longitudine))
            {
                error = "Latitudine e longitudine devono essere compilate entrambe oppure lasciate entrambe vuote.";
                return false;
            }

            if (!decimal.TryParse(latitudine, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal lat) ||
                !decimal.TryParse(longitudine, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal lon))
            {
                error = "Coordinate non valide: usare solo numeri (es. 43.7167 o 43,7167).";
                return false;
            }

            bool latOk = lat >= -90m && lat <= 90m;
            bool lonOk = lon >= -180m && lon <= 180m;

            if (!latOk && lon >= -90m && lon <= 90m && lat >= -180m && lat <= 180m)
            {
                (latitudine, longitudine) = (longitudine, latitudine);
                return true;
            }

            if (!latOk || !lonOk)
            {
                error = "Coordinate fuori intervallo: latitudine [-90,90], longitudine [-180,180].";
                return false;
            }

            return true;
        }

        private static string NormalizeCoordinateString(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return value.Trim().Replace(',', '.');
        }

        // GET: Individui/Delete/5
        public ActionResult Delete(Guid? id)
        {
            if (id == null)
            {
                return new StatusCodeResult(400);
            }
            Individui individui = _context.Individui.Find(id);
            if (individui == null)
            {
                return NotFound();
            }
            return View(individui);
        }

        // POST: Individui/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public ActionResult DeleteConfirmed(Guid? id)
        {

            Individui individui = _context.Individui.Find(id);
            Guid numeroaccessione = individui.accessione;
            IEnumerable<StoricoIndividuo> storici = _context.StoricoIndividuo.Where(s => s.individuo == id);
            IEnumerable<ImmaginiIndividuo> immagini = _context.ImmaginiIndividuo.Where(s => s.individuo == id);
            if (storici != null)
            {
                _context.StoricoIndividuo.RemoveRange(storici);
            }

            if (immagini != null)
            {
                _context.ImmaginiIndividuo.RemoveRange(immagini);
            }

            _context.Individui.Remove(individui);
            _context.SaveChanges();
            return RedirectToAction(nameof(Details), nameof(Accessioni), new { id = numeroaccessione });


        }
        private string nextProg(Guid accessione)
        {
            Accessioni accpadre = _context.Accessioni.Find(accessione);
            string acceprogressivo = accpadre.progressivo;
            Individui indivultima = ultima(accessione);
            string retnextprog;

            if (indivultima != null)
            {


                int ult;
                string ultimoprogressivo = indivultima.progressivo;
                string prova = ultimoprogressivo.Substring(10, 4);
                Int32.TryParse(ultimoprogressivo.Substring(10, 4), out ult);
                ult++;
                retnextprog = acceprogressivo + "/" + ult.ToString().PadLeft(4, '0');
            }
            else
            {
                retnextprog = acceprogressivo + "/0001";
            }
            return retnextprog;
        }

        private Individui ultima(Guid accpadre)
        {
            string username = UPlant.Services.UserIdentityHelper.GetUsername(User);
            Guid organizzazione = _context.Users.Where(a => a.UnipiUserName == username).Select(a => a.Organizzazione).FirstOrDefault();
            return _context.Individui.Where(c => c.accessione == accpadre).OrderByDescending(c => c.progressivo).FirstOrDefault();
        }



        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _context.Dispose();
            }
            base.Dispose(disposing);
        }

        public ActionResult ValidaIndividuo(string id)
        {
            if (id == null)
            {
                return new StatusCodeResult(400);
            }
            Individui individui = _context.Individui.Find(id);
            if (individui == null)
            {
                return NotFound();
            }
            return View(individui);
        }

        // POST: Accessioni/Delete/5
        [HttpPost, ActionName("ValidaIndividuo")]
        [ValidateAntiForgeryToken]
        public ActionResult ValidaIndividuoConfirmed(string id)
        {

            Individui individui = _context.Individui.Find(id);
            individui.validazione = true;
            _context.SaveChanges();
            return RedirectToAction("../Accessioni/Details/" + individui.accessione);


        }

        public ActionResult ValidaTutto(string all)
        {
            if (all == null)
            {
                return new StatusCodeResult(400);
            }
            return View();
        }




        // POST: Accessioni/Delete/5
        [HttpPost, ActionName("ValidaTutto")]
        [ValidateAntiForgeryToken]
        public ActionResult ValidaTuttoConfirmed(string all)
        {
            if (all == "yes")
            {

                var gruppo = _context.Individui.Where(i => i.validazione == false).ToList();
                foreach (Individui ind in gruppo)
                {
                    ind.validazione = true;
                }
                _context.SaveChanges();
                return RedirectToAction("Index", "Home");
                //Redirect("~")
            }
            else
            {
                return new StatusCodeResult(400);
            }


        }
    }
}
