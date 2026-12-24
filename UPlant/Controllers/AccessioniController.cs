using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using System.IO;
using UPlant.Models;
using UPlant.Models.DB;
using UPlant.Services;

namespace UPlant.Controllers
{
    [Authorize(Roles = "Administrator,Operator,Reader")]
    public class AccessioniController : BaseController
    {
        private readonly Entities _context;
        private readonly IConfiguration _configuration;
        
        private readonly IOptions<Application> _appOpt;
        private readonly IOptions<MapSettings> _maps;
        private readonly LanguageService _languageService;
        private readonly IOptions<AppSettings> _opt;


        public AccessioniController(Entities context, IConfiguration Configuration,  IOptions<Application> appOpt, IOptions<MapSettings> maps, IOptions<AppSettings> opt, LanguageService languageService)
        {
            _context = context;
            _configuration = Configuration;
            _languageService = languageService;
            _appOpt = appOpt;
            _maps = maps;
            _opt = opt;

           
        }

        // GET: Accessioni
        public async Task<IActionResult> Index(string valida)
        {
            string username = UPlant.Services.UserIdentityHelper.GetUsername(User);
            Guid organizzazione = _context.Users.Where(a => a.UnipiUserName == username).Select(a => a.Organizzazione).FirstOrDefault();
            if (valida == null)
            {
                return await AccessionListAsync(await _context.Accessioni.Include(a => a.Individui)
                    .Include(a => a.fornitoreNavigation)
                    .Include(a => a.gradoIncertezzaNavigation)
                    .Include(a => a.nazioneNavigation)
                    .Include(a => a.organizzazioneNavigation)
                    .Include(a => a.provenienzaNavigation)
                    .Include(a => a.provinciaNavigation)
                    .Include(a => a.raccoglitoreNavigation)
                    .Include(a => a.regioneNavigation)
                    .Include(a => a.statoMaterialeNavigation)
                    .Include(a => a.tipoAcquisizioneNavigation)
                    .Include(a => a.tipoMaterialeNavigation)
                    .Include(a => a.utenteAcquisizioneNavigation)
                    .Include(a => a.utenteUltimaModificaNavigation)
                    .Include(a => a.identificatoreNavigation)
                    .Include(a => a.specieNavigation).ThenInclude(a => a.genereNavigation).ThenInclude(a => a.famigliaNavigation)
                    .OrderByDescending(x => x.progressivo)
                    .ThenByDescending(a => a.dataAcquisizione).Where(a => a.organizzazione == organizzazione).Take(100).ToListAsync());  
               
            }
            else
            {

                return await AccessionListAsync(await _context.Accessioni
                    .Include(a => a.Individui)
                    .Include(a => a.fornitoreNavigation)
                    .Include(a => a.gradoIncertezzaNavigation)
                    .Include(a => a.nazioneNavigation)
                    .Include(a => a.organizzazioneNavigation)
                    .Include(a => a.provenienzaNavigation)
                    .Include(a => a.provinciaNavigation)
                    .Include(a => a.raccoglitoreNavigation)
                    .Include(a => a.regioneNavigation)
                    .Include(a => a.statoMaterialeNavigation)
                    .Include(a => a.tipoAcquisizioneNavigation)
                    .Include(a => a.tipoMaterialeNavigation)
                    .Include(a => a.utenteAcquisizioneNavigation)
                    .Include(a => a.utenteUltimaModificaNavigation)
                    .Include(a => a.identificatoreNavigation)
                    .Include(a => a.specieNavigation).ThenInclude(a => a.genereNavigation).ThenInclude(a => a.famigliaNavigation)
                    .OrderByDescending(x => x.progressivo).ThenByDescending(a => a.dataAcquisizione).Where(a => a.organizzazione == organizzazione && a.validazione == false).Take(100).ToListAsync());

            }

            
        }

        [HttpGet("/" + CompactLabelQr.SeedPath + "{code}", Name = CompactLabelQr.SeedRouteName)]
        public IActionResult SeedPacket(string code) => CompactLabelQr.TryDecode(code, out var id)
            ? RedirectToAction(nameof(Details), new { id })
            : NotFound();

        private async Task<IActionResult> AccessionListAsync(List<Accessioni> rows)
        {
            var ids = rows.Select(a => a.specie).Distinct().ToArray();
            ViewData["Risks"] = await _context.Specie.RiskDetails()
                .Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id);
            return View("Index", rows);
        }

        [HttpGet]
        public async Task<IActionResult> SpeciesAlert(Guid id)
        {
            var risk = await _context.Specie.RiskDetails().FirstOrDefaultAsync(r => r.Id == id);
            if (risk == null) return NoContent();
            return PartialView("_SpeciesRisk", risk);
        }

        // GET: Accessioni/Details/5
        public async Task<IActionResult> Details(Guid? id, string tipo)
         {

            
            

            if (id == null || _context.Accessioni == null)
            {
                return NotFound();
            }
            ViewBag.idaccessione = id;
            ViewBag.tipo = tipo;
            ViewBag.maxupload = _opt.Value.Pathfile.ImagesMaxUploadBytes;
            ViewBag.maxuploadDoc = string.IsNullOrWhiteSpace(_opt.Value.Pathfile.DocumentsMaxUploadBytes)
                ? _opt.Value.Pathfile.ImagesMaxUploadBytes
                : _opt.Value.Pathfile.DocumentsMaxUploadBytes;
            ViewBag.allowedDocExtensions = GetAllowedDocExtensions().ToArray();
            ViewBag.listDocs = await _context.Documenti
                .Where(x => x.tipoEntita == "Accessione" && x.AccessioneId == id)
                .Include(x => x.utenteAcquisizioneNavigation)
                .OrderByDescending(x => x.dataInserimento)
                .ToListAsync();
            var accessioni = await _context.Accessioni
                .Include(a => a.Individui).ThenInclude(a => a.collezioneNavigation)
                .Include(a => a.Individui).ThenInclude(a => a.settoreNavigation)
                .Include(a => a.Individui).ThenInclude(a => a.cartellinoNavigation)
              .Include(a => a.specieNavigation).ThenInclude(a => a.genereNavigation)
              
               .Include(a => a.Individui).ThenInclude(a => a.StoricoIndividuo).ThenInclude(a => a.statoIndividuoNavigation)
               .Include(a => a.Individui).ThenInclude(a => a.StoricoIndividuo).ThenInclude(a => a.utenteNavigation)
                
               .Include(a => a.fornitoreNavigation)
                .Include(a => a.gradoIncertezzaNavigation)
                .Include(a => a.nazioneNavigation)
                .Include(a => a.organizzazioneNavigation)
                .Include(a => a.provenienzaNavigation)
                .Include(a => a.provinciaNavigation)
                .Include(a => a.raccoglitoreNavigation)
                .Include(a => a.regioneNavigation)
                .Include(a => a.statoMaterialeNavigation)
                .Include(a => a.tipoAcquisizioneNavigation)
                .Include(a => a.tipoMaterialeNavigation)
                .Include(a => a.utenteAcquisizioneNavigation)
                .Include(a => a.utenteUltimaModificaNavigation)
                .Include(a => a.identificatoreNavigation)
                .Include(a => a.specieNavigation).ThenInclude(a => a.genereNavigation).ThenInclude(a => a.famigliaNavigation)
                .FirstOrDefaultAsync(m => m.id == id);

         


            ViewBag.list = accessioni.Individui.ToList();
            // ViewBag.list2 = accessioni.ListaStorico.OrderByDescending(x => x.dataInserimento).ToList();
           // ViewBag.list2 = await _context.StoricoIndividuo.Include(i => i.IndividuoNavigation).ThenInclude(i => i.AccessioneNavigation).Where(x => x.IndividuoNavigation.AccessioneNavigation.id == id).ToListAsync();
            accessioni.Individui = ViewBag.list;
            ViewData["Risk"] = await _context.Specie.RiskDetails().FirstOrDefaultAsync(r => r.Id == accessioni.specie);
            
            




            if (accessioni == null)
            {
                return NotFound();
            }
            
            return View(accessioni);
        }

        public ActionResult UploadDoc(Guid? id, string tipo)
        {
            if (id == null)
            {
                return NotFound();
            }

            ViewBag.accessione = id;
            ViewBag.tipo = tipo;
            return PartialView();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadDoc(IEnumerable<IFormFile> files, Guid idaccessione, string descrizione, string tipo)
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
                    return RedirectToAction("Details", "Accessioni", new { id = idaccessione, tipo = tipo });
                }

                string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
                var allowedDocExtensions = GetAllowedDocExtensions();

                if (!allowedDocExtensions.Contains(extension))
                {
                    AddPageAlerts(PageAlertType.Error, _languageService.Getkey("Message_13").ToString());
                    TempData["MsgErr"] = _languageService.Getkey("Message_13").ToString();
                    return RedirectToAction("Details", "Accessioni", new { id = idaccessione, tipo = tipo });
                }

                var documentoId = Guid.NewGuid();
                var documento = new Documenti
                {
                    id = documentoId,
                    tipoEntita = "Accessione",
                    AccessioneId = idaccessione,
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

                string folder = Path.Combine(_opt.Value.Pathfile.DocumentsBasePath, _opt.Value.Pathfile.EntityDocsRootFolder, _opt.Value.Pathfile.AccessionDocsFolder, idaccessione.ToString());
                Directory.CreateDirectory(folder);
                string filePath = Path.Combine(folder, documento.nomefileFisico);
                await using var fileStream = new FileStream(filePath, FileMode.Create);
                await file.CopyToAsync(fileStream);
            }

            AddPageAlerts(PageAlertType.Success, _languageService.Getkey("Message_9").ToString());
            TempData["MsgSucc"] = _languageService.Getkey("Message_9").ToString();
            return RedirectToAction("Details", "Accessioni", new { id = idaccessione, tipo = tipo });
        }

        public async Task<IActionResult> DownloadDoc(Guid id, Guid accessione)
        {
            var documento = await _context.Documenti.FirstOrDefaultAsync(x => x.id == id && x.tipoEntita == "Accessione" && x.AccessioneId == accessione);
            if (documento == null)
            {
                return NotFound();
            }

            string path = Path.Combine(_opt.Value.Pathfile.DocumentsBasePath, _opt.Value.Pathfile.EntityDocsRootFolder, _opt.Value.Pathfile.AccessionDocsFolder, accessione.ToString(), documento.nomefileFisico);
            if (!System.IO.File.Exists(path))
            {
                return NotFound();
            }

            var fs = System.IO.File.OpenRead(path);
            return File(fs, string.IsNullOrWhiteSpace(documento.mimeType) ? "application/octet-stream" : documento.mimeType, documento.nomefile);
        }

        public async Task<IActionResult> ViewDoc(Guid id, Guid accessione)
        {
            var documento = await _context.Documenti.FirstOrDefaultAsync(x => x.id == id && x.tipoEntita == "Accessione" && x.AccessioneId == accessione);
            if (documento == null)
            {
                return NotFound();
            }

            string path = Path.Combine(_opt.Value.Pathfile.DocumentsBasePath, _opt.Value.Pathfile.EntityDocsRootFolder, _opt.Value.Pathfile.AccessionDocsFolder, accessione.ToString(), documento.nomefileFisico);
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

        public ActionResult DeleteDoc(Guid? id, Guid accessione, string tipo)
        {
            if (id == null)
            {
                return PartialView();
            }

            ViewBag.documento = id;
            ViewBag.accessione = accessione;
            ViewBag.tipo = tipo;
            return PartialView();
        }

        [HttpPost, ActionName("DeleteDoc")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteDocConfirmed(Guid id, Guid accessione, string tipo)
        {
            var documento = await _context.Documenti.FirstOrDefaultAsync(x => x.id == id && x.tipoEntita == "Accessione" && x.AccessioneId == accessione);
            if (documento != null)
            {
                string path = Path.Combine(_opt.Value.Pathfile.DocumentsBasePath, _opt.Value.Pathfile.EntityDocsRootFolder, _opt.Value.Pathfile.AccessionDocsFolder, accessione.ToString(), documento.nomefileFisico);
                if (System.IO.File.Exists(path))
                {
                    System.IO.File.Delete(path);
                }

                _context.Documenti.Remove(documento);
                await _context.SaveChangesAsync();
            }

            return RedirectToAction("Details", "Accessioni", new { id = accessione, tipo = tipo });
        }
        [Authorize(Roles = "Administrator,Operator")]
        // GET: Accessioni/Create
        public IActionResult Create()
        {
            var linguacorrente = _languageService.GetCurrentCulture();


            if (linguacorrente == "en-US")
            {
                ViewData["regione"] = new SelectList(_context.Regioni.OrderBy(a => a.descrizione).Select(a => new { a.codice, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "codice", "Desc");
                ViewData["nazione"] = new SelectList(_context.Nazioni.OrderBy(a => a.descrizione).Select(a => new { a.codice, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "codice", "Desc");
                ViewData["famiglia"] = new SelectList(_context.Famiglie.OrderBy(e => e.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc");
                ViewData["regno"] = new SelectList(_context.Regni.OrderBy(e => e.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc");
                ViewData["gradoIncertezza"] = new SelectList(_context.GradoIncertezza.OrderBy(a => a.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc");
                ViewData["provenienza"] = new SelectList(_context.Provenienze.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc");
                ViewData["statoMateriale"] = new SelectList(_context.StatoMateriale.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc");
                ViewData["tipoAcquisizione"] = new SelectList(_context.TipoAcquisizione.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc");
                ViewData["tipoMateriale"] = new SelectList(_context.TipiMateriale.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc");
                ViewData["fornitore"] = new SelectList(_context.Fornitori.Where(a => a.attivo && a.usaPerAccessioni).OrderBy(a => a.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc");
                ViewData["identificatore"] = new SelectList(_context.Identificatori.OrderBy(a => a.nominativo).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.nominativo_en) ? a.nominativo : a.nominativo_en }), "id", "Desc");
                ViewData["raccoglitore"] = new SelectList(_context.Raccoglitori.OrderBy(a => a.nominativo).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.nominativo_en) ? a.nominativo : a.nominativo_en }), "id", "Desc");
            } else
            {
                ViewData["regione"] = new SelectList(_context.Regioni.OrderBy(a => a.descrizione), "codice", "descrizione");
                ViewData["famiglia"] = new SelectList(_context.Famiglie.OrderBy(e => e.descrizione), "id", "descrizione");
                ViewData["regno"] = new SelectList(_context.Regni.OrderBy(e => e.ordinamento), "id", "descrizione");
                ViewData["gradoIncertezza"] = new SelectList(_context.GradoIncertezza.OrderBy(a => a.descrizione), "id", "descrizione");
                ViewData["nazione"] = new SelectList(_context.Nazioni.OrderBy(a => a.descrizione), "codice", "descrizione");
                ViewData["provenienza"] = new SelectList(_context.Provenienze.OrderBy(a => a.ordinamento), "id", "descrizione");
                ViewData["statoMateriale"] = new SelectList(_context.StatoMateriale.OrderBy(a => a.ordinamento), "id", "descrizione");
                ViewData["tipoAcquisizione"] = new SelectList(_context.TipoAcquisizione.OrderBy(a => a.ordinamento), "id", "descrizione");
                ViewData["tipoMateriale"] = new SelectList(_context.TipiMateriale.OrderBy(a => a.ordinamento), "id", "descrizione");
                ViewData["fornitore"] = new SelectList(_context.Fornitori.Where(a => a.attivo && a.usaPerAccessioni).OrderBy(a => a.descrizione), "id", "descrizione");
                ViewData["identificatore"] = new SelectList(_context.Identificatori.OrderBy(a => a.nominativo), "id", "nominativo");
                ViewData["raccoglitore"] = new SelectList(_context.Raccoglitori.OrderBy(a => a.nominativo), "id", "nominativo");
            }


            ViewData["provincia"] = new SelectList(_context.Province.OrderBy(a => a.descrizione), "codice", "descrizione");
            ViewData["areale"] = new SelectList(_context.Areali.OrderBy(e => e.descrizione), "id", "descrizione");
           
            ViewData["organizzazione"] = new SelectList(_context.Organizzazioni, "id", "descrizione");
            
            ViewData["specie"] = new SelectList(_context.Specie.OrderBy(a => a.nome_scientifico), "id", "nome_scientifico");
            ViewData["utenteAcquisizione"] = new SelectList(_context.Users, "Id", "CreatedBy");
            ViewData["utenteUltimaModifica"] = new SelectList(_context.Users, "Id", "CreatedBy");
            
            List<SelectListItem> x = new List<SelectListItem>();
            ViewBag.genere = new SelectList(x);
            ViewBag.specie = new SelectList(x);
            
            return View();
        }

        // POST: Accessioni/Create
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string dataAcquisizione, Guid identificatore, Guid tipoAcquisizione,
                                   Guid fornitore, Guid raccoglitore, Guid provenienza, Guid famiglia, Guid genere,// non mi serve la famiglia e il genere
                                   Guid specie,
                                   bool associatoErbario, string vouchercode,
                                   string nazione, string regione, string provincia,
                                   string localita,
                                   bool visualizzaLocalitaWeb,
                                   string altitudine,
                                   string habitat, Guid tipoMateriale,
                                   int numeroEsemplari, Guid statoMateriale, Guid gradoIncertezza, string note, string vecchioprogressivo, string longitudine, string latitudine, string dataraccolta, string ipendiprovenienza)
        {
            // string msgerr ;
            string risultato = "si";
            Accessioni accessioni = new Accessioni();
            
            string username = UPlant.Services.UserIdentityHelper.GetUsername(User);
            var oggettoutente = _context.Users.Where(a => a.UnipiUserName == username);
            
            var organizzazione = await _context.GetDefaultOrganizationIdAsync();
            Guid utente = oggettoutente.Select(a => a.Id).FirstOrDefault();
            string ruolo = _context.UserRole.Where(a => a.UserFK == utente).Select(a => a.RoleFKNavigation.Descr).FirstOrDefault();
            if (utente == Guid.Empty)
            {
                ModelState.AddModelError(string.Empty, "Utente non riconosciuto. Esci e accedi nuovamente.");
            }
            if (!organizzazione.HasValue)
                ModelState.AddModelError(string.Empty, Entities.MissingDefaultOrganization);
            accessioni.utenteAcquisizione = utente;
            accessioni.organizzazione = organizzazione ?? Guid.Empty;
            accessioni.utenteUltimaModifica = utente;
            accessioni.dataUltimaModifica = DateTime.Now;
            if (DateTime.TryParse(dataAcquisizione, out var acquisitionDate))
            {
                accessioni.dataAcquisizione = acquisitionDate;
            }
            else
            {
                ModelState.AddModelError(nameof(dataAcquisizione), "Inserisci una data di acquisizione valida.");
            }
            accessioni.progressivo = nextProg(accessioni);
            accessioni.longitudine = longitudine;
            accessioni.latitudine = latitudine;
            if (associatoErbario == true)
            {
                accessioni.associatoErbario = true;
                accessioni.vouchercode = vouchercode;
            }
            else
            {
                accessioni.associatoErbario = false;
                accessioni.vouchercode = null;
            }
            if (ruolo == "Administrator")
            {
                accessioni.validazione = true;
            }
            else
            {
                accessioni.validazione = false;
            }

            // TODO: da ricavare da dataAcquisizione...
            accessioni.vecchioprogressivo = vecchioprogressivo; // TODO: da inserire in form
            accessioni.identificatore = identificatore; //Not Null
            accessioni.fornitore = fornitore;
            accessioni.raccoglitore = raccoglitore;
            accessioni.provenienza = provenienza;
            // NOT NULL
            if (regione == null || regione == "-1")
            {
                accessioni.regione = "99";
            }
            else
            {
                accessioni.regione = regione;
            }
            if (provincia == null || provincia == "-1")
            {
                accessioni.provincia = "999";
            }
            else
            {
                accessioni.provincia = provincia;
            }

            accessioni.localita = localita;
            accessioni.visualizzaLocalitaWeb = string.IsNullOrWhiteSpace(localita) || visualizzaLocalitaWeb;
            accessioni.habitat = habitat;

            if (!String.IsNullOrEmpty(altitudine))
            {
                if (int.TryParse(altitudine, out var altitude))
                {
                    accessioni.altitudine = altitude;
                }
                else
                {
                    ModelState.AddModelError(nameof(altitudine), "Inserisci un'altitudine numerica valida.");
                }
            }
            else
            {
                accessioni.altitudine = null;
            }


            accessioni.statoMateriale = statoMateriale;
            accessioni.note = note;
            accessioni.nazione = nazione;
            accessioni.tipoMateriale = tipoMateriale; // NOT NULL
            accessioni.tipoAcquisizione = tipoAcquisizione;
            accessioni.numeroEsemplari = numeroEsemplari;
            if (String.IsNullOrEmpty(dataraccolta))
            {
                accessioni.dataraccolta = null;
            }
            else
            {
                if (DateTime.TryParse(dataraccolta, out var collectionDate))
                {
                    accessioni.dataraccolta = collectionDate;
                }
                else
                {
                    ModelState.AddModelError(nameof(dataraccolta), "Inserisci una data di raccolta valida.");
                }
            }
            accessioni.gradoIncertezza = gradoIncertezza;
            // || String.IsNullOrEmpty(nazione) || String.IsNullOrEmpty(tipoMateriale)  || String.IsNullOrEmpty(tipoAcquisizione)  || numeroEsemplari <= 0 || String.IsNullOrEmpty(gradoIncertezza)
            accessioni.specie = specie;
            if (!await _context.Specie.AnyAsync(x => x.id == specie))
            {
                ModelState.AddModelError(nameof(specie), "Seleziona una specie presente in archivio.");
            }


            //if singoli
            if (!String.IsNullOrEmpty(ipendiprovenienza))
            {
                accessioni.ipen = ipendiprovenienza;
            }
            else
            {
                accessioni.ipen = nextIpen(accessioni);
            }

            

                if (ModelState.IsValid)
                {
                    try
                    {
                        //  _context.Accessioni.Add(accessioni);
                        //  _context.SaveChanges();
                        _context.Add(accessioni);
                        await _context.SaveChangesAsync();
                        AddPageAlerts(PageAlertType.Success, _languageService.Getkey("Message_7").ToString());
                        TempData["MsgSucc"] = _languageService.Getkey("Message_7").ToString();
                        risultato = "si";

                    } catch (DbUpdateException ex) {
                        HttpContext.RequestServices.GetRequiredService<ILogger<AccessioniController>>()
                            .LogError(ex, "Errore durante la creazione dell'accessione");
                        ModelState.AddModelError(string.Empty, "Impossibile salvare l'accessione. Verifica i dati e riprova.");
                        AddPageAlerts(PageAlertType.Error, _languageService.Getkey("Message_14").ToString());
                        TempData["MsgErr"] = _languageService.Getkey("Message_14").ToString();
                        risultato = "no";
                    }
                } else { 

            

                AddPageAlerts(PageAlertType.Warning, _languageService.Getkey("Message_16").ToString());
                TempData["MsgAle"] = _languageService.Getkey("Message_16").ToString();
                risultato = "no";
            }

            if (risultato != "si")
            {
                var linguacorrente = _languageService.GetCurrentCulture();
                if (linguacorrente == "en-US")
                {
                    ViewData["regione"] = new SelectList(_context.Regioni.OrderBy(a => a.descrizione).Select(a => new { a.codice, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "codice", "Desc", accessioni.regione);
                    ViewData["nazione"] = new SelectList(_context.Nazioni.OrderBy(a => a.descrizione).Select(a => new { a.codice, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "codice", "Desc", accessioni.nazione);
                    ViewData["famiglia"] = new SelectList(_context.Famiglie.OrderBy(e => e.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", famiglia);
                    ViewData["regno"] = new SelectList(_context.Regni.OrderBy(e => e.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc");
                    ViewData["gradoIncertezza"] = new SelectList(_context.GradoIncertezza.OrderBy(a => a.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.gradoIncertezza);
                    ViewData["provenienza"] = new SelectList(_context.Provenienze.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.provenienza);
                    ViewData["statoMateriale"] = new SelectList(_context.StatoMateriale.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.statoMateriale);
                    ViewData["tipoAcquisizione"] = new SelectList(_context.TipoAcquisizione.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.tipoAcquisizione);
                    ViewData["tipoMateriale"] = new SelectList(_context.TipiMateriale.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.tipoMateriale);
                    ViewData["fornitore"] = new SelectList(_context.Fornitori.Where(a => a.attivo && a.usaPerAccessioni).OrderBy(a => a.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.fornitore);
                    ViewData["identificatore"] = new SelectList(_context.Identificatori.OrderBy(a => a.nominativo).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.nominativo_en) ? a.nominativo : a.nominativo_en }), "id", "Desc", accessioni.identificatore);
                    ViewData["raccoglitore"] = new SelectList(_context.Raccoglitori.OrderBy(a => a.nominativo).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.nominativo_en) ? a.nominativo : a.nominativo_en }), "id", "Desc", accessioni.raccoglitore);
                }
                else
                {
                    ViewData["regione"] = new SelectList(_context.Regioni.OrderBy(a => a.descrizione), "codice", "descrizione", accessioni.regione);
                    ViewData["famiglia"] = new SelectList(_context.Famiglie.OrderBy(e => e.descrizione), "id", "descrizione", famiglia);
                    ViewData["regno"] = new SelectList(_context.Regni.OrderBy(e => e.ordinamento), "id", "descrizione");
                    ViewData["gradoIncertezza"] = new SelectList(_context.GradoIncertezza.OrderBy(a => a.descrizione), "id", "descrizione", accessioni.gradoIncertezza);
                    ViewData["nazione"] = new SelectList(_context.Nazioni.OrderBy(a => a.descrizione), "codice", "descrizione", accessioni.nazione);
                    ViewData["provenienza"] = new SelectList(_context.Provenienze.OrderBy(a => a.ordinamento), "id", "descrizione", accessioni.provenienza);
                    ViewData["statoMateriale"] = new SelectList(_context.StatoMateriale.OrderBy(a => a.ordinamento), "id", "descrizione",accessioni.statoMateriale);
                    ViewData["tipoAcquisizione"] = new SelectList(_context.TipoAcquisizione.OrderBy(a => a.ordinamento), "id", "descrizione", accessioni.tipoAcquisizione);
                    ViewData["tipoMateriale"] = new SelectList(_context.TipiMateriale.OrderBy(a => a.ordinamento), "id", "descrizione", accessioni.tipoMateriale);
                    ViewData["fornitore"] = new SelectList(_context.Fornitori.Where(a => a.attivo && a.usaPerAccessioni).OrderBy(a => a.descrizione), "id", "descrizione", accessioni.fornitore);
                    ViewData["identificatore"] = new SelectList(_context.Identificatori.OrderBy(a => a.nominativo), "id", "nominativo", accessioni.identificatore);
                    ViewData["raccoglitore"] = new SelectList(_context.Raccoglitori.OrderBy(a => a.nominativo), "id", "nominativo", accessioni.raccoglitore);
                }



                
                
                

                ViewData["organizzazione"] = new SelectList(_context.Organizzazioni, "id", "descrizione", accessioni.organizzazione);
                ViewData["provincia"] = new SelectList(_context.Province.OrderBy(a => a.descrizione), "codice", "descrizione", accessioni.provincia);
                ViewData["raccoglitore"] = new SelectList(_context.Raccoglitori.OrderBy(a => a.nominativo), "id", "nominativo", accessioni.raccoglitore);
                ViewData["genere"] = new SelectList(_context.Generi.OrderBy(a => a.descrizione), "id", "descrizione",genere);
                ViewData["specie"] = new SelectList(_context.Specie.OrderBy(a => a.nome_scientifico), "id", "nome_scientifico", accessioni.specie);
                ViewData["utenteAcquisizione"] = new SelectList(_context.Users, "Id", "CreatedBy", accessioni.utenteAcquisizione);
                ViewData["utenteUltimaModifica"] = new SelectList(_context.Users, "Id", "CreatedBy", accessioni.utenteUltimaModifica);
                
                ViewData["areale"] = new SelectList(_context.Areali.OrderBy(e => e.descrizione), "id", "descrizione");
                


            }
            if (risultato == "si")
            {
                return RedirectToAction("Index", new { idaccessione = accessioni.id });

            }
            else { return View(accessioni); }



            
        }
        [Authorize(Roles = "Administrator,Operator")]
        // GET: Accessioni/Edit/5
        public async Task<IActionResult> Edit(Guid? id)
        {
            if (id == null || _context.Accessioni == null)
            {
                return NotFound();
            }

            var accessioni = await _context.Accessioni
                .Include(a => a.fornitoreNavigation)
                .Include(a => a.gradoIncertezzaNavigation)
                .Include(a => a.nazioneNavigation)
                .Include(a => a.organizzazioneNavigation)
                .Include(a => a.provenienzaNavigation)
                .Include(a => a.provinciaNavigation)
                .Include(a => a.raccoglitoreNavigation)
                .Include(a => a.regioneNavigation)
                .Include(a => a.statoMaterialeNavigation)
                .Include(a => a.tipoAcquisizioneNavigation)
                .Include(a => a.tipoMaterialeNavigation)
                .Include(a => a.utenteAcquisizioneNavigation)
                .Include(a => a.utenteUltimaModificaNavigation)
                .Include(a => a.identificatoreNavigation)
                .Include(a => a.specieNavigation).ThenInclude(a => a.genereNavigation).ThenInclude(a => a.famigliaNavigation).FirstOrDefaultAsync(i => i.id == id);
            if (accessioni == null)
            {
                return NotFound();
            }
            var linguacorrente = _languageService.GetCurrentCulture();
            if (linguacorrente == "en-US")
            {
                ViewData["regione"] = new SelectList(_context.Regioni.OrderBy(a => a.descrizione).Select(a => new { a.codice, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "codice", "Desc", accessioni.regione);
                ViewData["nazione"] = new SelectList(_context.Nazioni.OrderBy(a => a.descrizione).Select(a => new { a.codice, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "codice", "Desc", accessioni.nazione);
                ViewData["gradoIncertezza"] = new SelectList(_context.GradoIncertezza.OrderBy(a => a.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.gradoIncertezza);
                ViewData["provenienza"] = new SelectList(_context.Provenienze.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.provenienza);
                ViewData["statoMateriale"] = new SelectList(_context.StatoMateriale.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.statoMateriale);
                ViewData["tipoAcquisizione"] = new SelectList(_context.TipoAcquisizione.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.tipoAcquisizione);
                ViewData["tipoMateriale"] = new SelectList(_context.TipiMateriale.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.tipoMateriale);
            }
            else
            {

               ViewData["nazione"] = new SelectList(_context.Nazioni.OrderBy(a => a.descrizione), "codice", "descrizione", accessioni.nazione);
                ViewData["regione"] = new SelectList(_context.Regioni.OrderBy(a => a.descrizione), "codice", "descrizione", accessioni.regione);
                ViewData["gradoIncertezza"] = new SelectList(_context.GradoIncertezza.OrderBy(a => a.descrizione), "id", "descrizione", accessioni.gradoIncertezza);
                ViewData["provenienza"] = new SelectList(_context.Provenienze.OrderBy(a => a.ordinamento), "id", "descrizione", accessioni.provenienza);
                ViewData["statoMateriale"] = new SelectList(_context.StatoMateriale.OrderBy(a => a.ordinamento), "id", "descrizione", accessioni.statoMateriale);
                ViewData["tipoAcquisizione"] = new SelectList(_context.TipoAcquisizione.OrderBy(a => a.ordinamento), "id", "descrizione", accessioni.tipoAcquisizione);
                ViewData["tipoMateriale"] = new SelectList(_context.TipiMateriale.OrderBy(a => a.ordinamento), "id", "descrizione", accessioni.tipoMateriale);
            }

            ViewData["fornitore"] = new SelectList(_context.Fornitori.Where(a => a.attivo && a.usaPerAccessioni).OrderBy(a => a.descrizione), "id", "descrizione", accessioni.fornitore);
            ViewData["organizzazione"] = new SelectList(_context.Organizzazioni, "id", "descrizione", accessioni.organizzazione);
            ViewData["provincia"] = new SelectList(_context.Province.OrderBy(a => a.descrizione), "codice", "descrizione", accessioni.provincia);
            ViewData["raccoglitore"] = new SelectList(_context.Raccoglitori.OrderBy(a => a.nominativo), "id", "nominativo", accessioni.raccoglitore);
            ViewData["specie"] = new SelectList(_context.Specie.OrderBy(a => a.nome_scientifico), "id", "nome_scientifico", accessioni.specie);
            ViewData["utenteAcquisizione"] = new SelectList(_context.Users, "Id", "CreatedBy", accessioni.utenteAcquisizione);
            ViewData["utenteUltimaModifica"] = new SelectList(_context.Users, "Id", "CreatedBy", accessioni.utenteUltimaModifica);
            ViewData["identificatore"] = new SelectList(_context.Identificatori.OrderBy(a => a.nominativo), "id", "nominativo", accessioni.identificatore);


            return View(accessioni);
        }

        // POST: Accessioni/Edit/5
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [Authorize(Roles = "Administrator,Operator")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        
        public async Task<IActionResult> Edit(Guid id, string ipen, Guid identificatore, Guid tipoAcquisizione,
                                   Guid fornitore, Guid raccoglitore, Guid provenienza, // non mi serve la famiglia e il genere
                                   Guid specie, string nazione, string regione, string provincia,
                                   string localita, string altitudine, string habitat, Guid tipoMateriale,
                                   int numeroEsemplari, Guid statoMateriale, Guid gradoIncertezza, bool associatoErbario, string vouchercode, string note, string vecchioprogressivo, string longitudine, string latitudine, string dataraccolta)//,string ipendiprovenienza
        {
            Accessioni accessioni = _context.Accessioni.Find(id);
            if (accessioni == null)
            {
                return NotFound();
            }
            if (!await _context.Specie.AnyAsync(x => x.id == specie))
            {
                ModelState.AddModelError(nameof(specie), "Seleziona una specie presente in archivio.");
            }
            if (!ModelState.IsValid)
            {
                return await Edit((Guid?)id);
            }
            string msgerr = "";
            if (ModelState.IsValid)
            {
                string username = UPlant.Services.UserIdentityHelper.GetUsername(User);
                var oggettoutente = _context.Users.Where(a => a.UnipiUserName == username);
                Guid utente = oggettoutente.Select(a => a.Id).FirstOrDefault();
                if (utente == Guid.Empty)
                {
                    ModelState.AddModelError(string.Empty, "Utente o organizzazione non riconosciuti. Esci e accedi nuovamente.");
                    return await Edit((Guid?)id);
                }
                try
                {
                    accessioni.identificatore = identificatore;
                    accessioni.tipoAcquisizione = tipoAcquisizione;
                    accessioni.fornitore = fornitore;
                    accessioni.raccoglitore = raccoglitore;
                    accessioni.provenienza = provenienza;
                    accessioni.nazione = nazione;
                    if (regione == "")
                    {
                        accessioni.regione = null;
                        accessioni.provincia = null;
                    }
                    else
                    {
                        accessioni.regione = regione;
                        accessioni.provincia = provincia;
                    }
                    accessioni.localita = localita;
                    if (ipen.Length > 2 && ipen.Substring(5, 3) == "PI-")///da rivedere e sostituire PI con la substring dell'organizzazione
                    {
                        if (nazione == "NN")
                        {
                            accessioni.ipen = "XX" + ipen.Substring(2);
                        }
                        else
                        {
                            accessioni.ipen = nazione + ipen.Substring(2);
                        }

                    }
                    else
                    {
                        accessioni.ipen = ipen;
                    }


                    accessioni.habitat = habitat;
                    accessioni.tipoMateriale = tipoMateriale;
                    accessioni.numeroEsemplari = numeroEsemplari;
                    accessioni.statoMateriale = statoMateriale;
                    accessioni.gradoIncertezza = gradoIncertezza;
                    accessioni.specie = specie;
                    if (associatoErbario == true)
                    {
                        accessioni.associatoErbario = true;
                        accessioni.vouchercode = vouchercode;
                    }
                    else
                    {
                        accessioni.associatoErbario = false;
                        accessioni.vouchercode = null;
                    }


                    if (!String.IsNullOrEmpty(altitudine))
                    {
                        accessioni.altitudine = Convert.ToInt32(altitudine);
                    } else {
                        accessioni.altitudine = null;
                    }


                        accessioni.note = note;
                    accessioni.longitudine = longitudine;
                    accessioni.latitudine = latitudine;
                    accessioni.vecchioprogressivo = vecchioprogressivo;
                    // accessioni.ipendiprovenienza = ipendiprovenienza;
                    accessioni.utenteUltimaModifica = utente;
                    accessioni.dataUltimaModifica = DateTime.Now;
                    if (dataraccolta == "" || dataraccolta == null)
                    {
                        accessioni.dataraccolta = null;
                    }
                    else
                    {
                        accessioni.dataraccolta = DateTime.Parse(dataraccolta);
                    }

                    _context.Entry(accessioni).State = EntityState.Modified;

                    _context.SaveChanges();
                    AddPageAlerts(PageAlertType.Success, _languageService.Getkey("Message_8").ToString());
                    TempData["message"] = _languageService.Getkey("Message_8").ToString();
                  
              

                }
                catch (Exception e)
                {
                    msgerr = e.Message;
                    AddPageAlerts(PageAlertType.Success, _languageService.Getkey("Message_19").ToString());
                    TempData["message"] = msgerr + _languageService.Getkey("Message_19").ToString();





                    var linguacorrente = _languageService.GetCurrentCulture();

                    if (linguacorrente == "en-US")
                    {
                        ViewBag.regione = new SelectList(_context.Regioni.OrderBy(a => a.descrizione).Select(a => new { a.codice, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "codice", "Desc", accessioni.regione);
                        ViewBag.nazione = new SelectList(_context.Nazioni.OrderBy(a => a.descrizione).Select(a => new { a.codice, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "codice", "Desc", accessioni.nazione);
                        ViewBag.gradoIncertezza = new SelectList(_context.GradoIncertezza.OrderBy(a => a.descrizione).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.gradoIncertezza);
                        ViewBag.provenienza = new SelectList(_context.Provenienze.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.provenienza);
                        ViewBag.statoMateriale = new SelectList(_context.StatoMateriale.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.statoMateriale);
                        ViewBag.tipoAcquisizione = new SelectList(_context.TipoAcquisizione.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.tipoAcquisizione);
                        ViewBag.tipoMateriale = new SelectList(_context.TipiMateriale.OrderBy(a => a.ordinamento).Select(a => new { a.id, Desc = string.IsNullOrEmpty(a.descrizione_en) ? a.descrizione : a.descrizione_en }), "id", "Desc", accessioni.tipoMateriale);
                    }
                    else {
                        ViewBag.regione = new SelectList(_context.Regioni.OrderBy(a => a.descrizione), "codice", "descrizione", accessioni.regione);
                        ViewBag.nazione = new SelectList(_context.Nazioni.OrderBy(a => a.descrizione), "codice", "descrizione", accessioni.nazione);
                        ViewBag.gradoIncertezza = new SelectList(_context.GradoIncertezza.OrderBy(a => a.descrizione), "id", "descrizione", accessioni.gradoIncertezza);
                        ViewBag.provenienza = new SelectList(_context.Provenienze.OrderBy(a => a.descrizione), "id", "descrizione", accessioni.provenienza);
                        ViewBag.statoMateriale = new SelectList(_context.StatoMateriale.OrderBy(a => a.descrizione), "id", "descrizione", accessioni.statoMateriale);
                        ViewBag.tipoAcquisizione = new SelectList(_context.TipoAcquisizione.OrderBy(a => a.descrizione), "id", "descrizione", accessioni.tipoAcquisizione);
                        ViewBag.tipoMateriale = new SelectList(_context.TipiMateriale.OrderBy(a => a.descrizione), "id", "descrizione", accessioni.tipoMateriale);



                    }

                    ViewBag.fornitore = new SelectList(_context.Fornitori.Where(a => a.attivo && a.usaPerAccessioni).OrderBy(a => a.descrizione), "id", "descrizione", accessioni.fornitore);
                    ViewBag.organizzazione = new SelectList(_context.Organizzazioni.OrderBy(a => a.descrizione), "id", "descrizione", accessioni.organizzazione);
                    ViewBag.provincia = new SelectList(_context.Province.OrderBy(a => a.descrizione), "codice", "regione", accessioni.provincia);
                    ViewBag.raccoglitore = new SelectList(_context.Raccoglitori.OrderBy(a => a.nominativo), "id", "nominativo", accessioni.raccoglitore);
                    ViewBag.specie = new SelectList(_context.Specie.OrderBy(a => a.nome_scientifico), "id", "nome_scientifico", accessioni.specie);
                    ViewBag.utenteAcquisizione = new SelectList(_context.Users, "Id", "CreatedBy", accessioni.utenteAcquisizione);
                    ViewBag.utenteUltimaModifica = new SelectList(_context.Users, "Id", "CreatedBy", accessioni.utenteUltimaModifica);
                    ViewBag.identificatore = new SelectList(_context.Identificatori.OrderBy(a => a.nominativo), "id", "nominativo", accessioni.identificatore);

                    AddPageAlerts(PageAlertType.Warning, _languageService.Getkey("Message_17").ToString());
                    TempData["message"] = _languageService.Getkey("Message_17").ToString();


                    return View(accessioni);
                }

            }
             return RedirectToAction(nameof(Details),  new { id = accessioni.id });
        }
        [Authorize(Roles = "Administrator,Operator")]
        // GET: Accessioni/Delete/5
        public async Task<IActionResult> Delete(Guid? id)
        {
            
            if (id == null || _context.Accessioni == null)
            {
                return NotFound();
            }

            var accessioni = await _context.Accessioni
                .Include(a => a.fornitoreNavigation)
                .Include(a => a.gradoIncertezzaNavigation)
                .Include(a => a.nazioneNavigation)
                .Include(a => a.organizzazioneNavigation)
                .Include(a => a.provenienzaNavigation)
                .Include(a => a.provinciaNavigation)
                .Include(a => a.raccoglitoreNavigation)
                .Include(a => a.regioneNavigation)
                .Include(a => a.specieNavigation)
                .Include(a => a.statoMaterialeNavigation)
                .Include(a => a.tipoAcquisizioneNavigation)
                .Include(a => a.tipoMaterialeNavigation)
                .Include(a => a.utenteAcquisizioneNavigation)
                .Include(a => a.utenteUltimaModificaNavigation)
                .Include(a => a.identificatoreNavigation)
                .FirstOrDefaultAsync(m => m.id == id);
            if (accessioni == null)
            {
                return NotFound();
            }

            return View(accessioni);
        }
        [Authorize(Roles = "Administrator,Operator")]
        // POST: Accessioni/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(Guid id)
        {
            if (_context.Accessioni == null)
            {
                return Problem("Entity set 'Entities.Accessioni'  is null.");
            }
            var accessioni = await _context.Accessioni.FindAsync(id);
            if (accessioni != null)
            {
                _context.Accessioni.Remove(accessioni);
            }
            
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        private bool AccessioniExists(Guid id)
        {
          return _context.Accessioni.Any(e => e.id == id);
        }
        private string nextProg(Accessioni a)
        {
            Accessioni accessultima = ultima(a);
            string retnextprog;

            if (accessultima != null)
            {
                int ult;
                string ultimoprogressivo = accessultima.progressivo;
                Int32.TryParse(ultimoprogressivo.Substring(5, 4), out ult);
                ult++;

                retnextprog = accessultima.dataAcquisizione.Year.ToString() + "-" + ult.ToString().PadLeft(4, '0');
            }
            else
            {

                retnextprog = a.dataAcquisizione.Year.ToString() + "-0001";
            }
            return retnextprog;
        }
        private string nextIpen(Accessioni a)
        {
            string prefissoipen = _context.Organizzazioni.Where(item => item.id == a.organizzazione)
                .Select(item => item.prefissoIpen).FirstOrDefault();
            Accessioni accessultima = ultima(a);
            string retnextipen;
            if (a.nazione == "NN")
            {
                retnextipen = "XX-0-"+ prefissoipen + "-";// anche qui rendere universale non mettendo PI un domani potrebbe essere un altro orto
            }
            else
            {
                retnextipen = a.nazione + "-0-"+ prefissoipen + "-";// anche qui rendere universale non mettendo PI un domani potrebbe essere un altro orto
            }


            if (accessultima != null)
            {
                string ultimoprogressivo = accessultima.progressivo;
                int ult;

                Int32.TryParse(ultimoprogressivo.Substring(5, 4), out ult);

                ult++;

                retnextipen = retnextipen + accessultima.dataAcquisizione.Year.ToString() + "-" + ult.ToString().PadLeft(4, '0');
            }

            else
            {
                retnextipen += a.dataAcquisizione.Year.ToString() + "-" + "0001";
            }
            return retnextipen;

        }
        private Accessioni ultima(Accessioni a)
        {
            int anno = a.dataAcquisizione.Year;
            return _context.Accessioni.Where(c => c.dataAcquisizione.Year == anno && c.organizzazione == a.organizzazione)
                .OrderByDescending(c => c.progressivo).FirstOrDefault();
        }

        public async Task<IActionResult> ValidaAccessione(Guid? id)
        {
            if (id == null || _context.Accessioni == null)
            {
                return NotFound();
            }

            var accessioni = await _context.Accessioni
                .Include(a => a.fornitoreNavigation)
                .Include(a => a.gradoIncertezzaNavigation)
                .Include(a => a.nazioneNavigation)
                .Include(a => a.organizzazioneNavigation)
                .Include(a => a.provenienzaNavigation)
                .Include(a => a.provinciaNavigation)
                .Include(a => a.raccoglitoreNavigation)
                .Include(a => a.regioneNavigation)
                .Include(a => a.specieNavigation)
                .Include(a => a.statoMaterialeNavigation)
                .Include(a => a.tipoAcquisizioneNavigation)
                .Include(a => a.tipoMaterialeNavigation)
                .Include(a => a.utenteAcquisizioneNavigation)
                .Include(a => a.utenteUltimaModificaNavigation)
                .Include(a => a.identificatoreNavigation)
                .FirstOrDefaultAsync(m => m.id == id);
                 
            return View(accessioni);
        }



        public async Task<IActionResult> ShowHiddenLocalita(Guid id, string tipo)
        {
            if (!(User.IsInRole("Administrator") || User.IsInRole("Operator")))
            {
                return Forbid();
            }

            var accessioni = await _context.Accessioni.FirstOrDefaultAsync(m => m.id == id);
            if (accessioni == null)
            {
                return NotFound();
            }

            accessioni.visualizzaLocalitaWeb = !accessioni.visualizzaLocalitaWeb;
            _context.Entry(accessioni).State = EntityState.Modified;
            await _context.SaveChangesAsync();

            return RedirectToAction("Edit", "Accessioni", new { id });
        }

        [HttpPost, ActionName("ValidaAccessione")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidaAccessioneConfirmed(Guid id)
        {

            Accessioni accessioni = _context.Accessioni.Find(id);
            accessioni.validazione = true;
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }


    }
}
