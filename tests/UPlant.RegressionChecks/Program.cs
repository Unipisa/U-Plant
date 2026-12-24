using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UPlant.Controllers;
using UPlant.Extensions;
using UPlant.Models;
using UPlant.Models.DB;
using UPlant.Models.ViewModels;
using UPlant.Filters;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Routing;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using UPlant.Services;
using UPlant.Mobile;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("it-IT");
CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
var passed = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
    passed++;
}

var zenodo = new ZenodoStub();
var releaseClock = new ReleaseClock();
var releases = new WfoReleaseService(zenodo, releaseClock, NullLogger<WfoReleaseService>.Instance);
var concurrent = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => releases.GetAsync(default)));
Check(zenodo.Calls == 1 && concurrent.All(r => r.Matches("wfo_plantlist_2026-06.zip")),
    "Parallel WFO checks share one Zenodo lookup and ignore other ZIP formats");
releaseClock.Now = releaseClock.Now.AddHours(24).AddSeconds(-1);
zenodo.Version = "2026-12";
Check((await releases.GetAsync(default)).Label == "June 2026" && zenodo.Calls == 1,
    "WFO release is cached for 24 hours");
releaseClock.Now = releaseClock.Now.AddSeconds(1);
var updated = await releases.GetAsync(default);
Check(zenodo.Calls == 2 && updated.DownloadUrl == "https://zenodo.org/records/123/files/wfo_plantlist_2026-12.zip?download=1"
    && !updated.Matches(concurrent[0].FileName) && !updated.Matches(""),
    "WFO refreshes the archive at absolute expiry and rejects unidentified snapshots");
releaseClock.Now = releaseClock.Now.AddDays(1);
zenodo.Version = "2026-13";
Check(await releases.GetAsync(default) == null, "Malformed Zenodo data cannot mark a local ZIP current");
zenodo.Version = null;
releaseClock.Now = releaseClock.Now.AddMinutes(5);
Check(await releases.GetAsync(default) == null && await releases.GetAsync(default) == null && zenodo.Calls == 4,
    "Zenodo downtime is handled without repeated immediate requests");
releaseClock.Now = releaseClock.Now.AddMinutes(5);
zenodo.Version = "2027-06";
Check((await releases.GetAsync(default)).Label == "June 2027", "Zenodo recovers after the retry interval");

var zipFolder = Directory.CreateTempSubdirectory("UPlant-WfoTest-");
try
{
    using var updater = new WfoSnapshotUpdater(releases, zenodo, NullLogger<WfoSnapshotUpdater>.Instance, zipFolder.FullName);
    var first = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => updater.EnsureCurrentAsync(updated, default)));
    Check(zenodo.Downloads == 1 && first.All(x => x.FileToken == first[0].FileToken),
        "Simultaneous WFO downloads share the same verified ZIP");
    var next = await releases.GetAsync(default);
    zenodo.Incomplete = true;
    try
    {
        await updater.EnsureCurrentAsync(next, default);
        throw new InvalidOperationException("Incomplete WFO ZIP was accepted");
    }
    catch (InvalidDataException) { }
    Check((await updater.LatestAsync(default)).FileToken == first[0].FileToken &&
        !zipFolder.EnumerateFiles("*.part").Any(), "Incomplete WFO update preserves the previous snapshot");
    zenodo.Incomplete = false;
    var latest = await updater.EnsureCurrentAsync(next, default);
    Check(latest.FileName == next.FileName && File.Exists(Path.Combine(zipFolder.FullName, first[0].FileToken)),
        "New WFO release keeps the old archive available for interrupted imports");
}
finally
{
    foreach (var file in zipFolder.GetFiles()) file.Delete();
    zipFolder.Delete();
}

using (var riskContext = new Entities(new DbContextOptionsBuilder<Entities>()
    .UseSqlServer("Server=localhost;Database=QueryTranslationOnly").Options))
{
    var risks = riskContext.Specie.RiskDetails();
    var sql = riskContext.Individui.Select(i => SpeciesRiskInfo.Tooltip(
        risks.FirstOrDefault(r => r.Id == i.accessioneNavigation.specie), "{0} {1} {2}")).ToQueryString();
    Check(sql.Contains("[Alert]") && sql.Contains("[Iucn]") && sql.Contains("[Cites]"),
        "Species alerts translate to SQL Server through the individual accession");
}

var alertInfo = new[] { new Specie {
    iucn_globaleNavigation = new Iucn { codice = "EN", Alert = true },
    citesNavigation = new Cites { codice = "All. II" }
} }.AsQueryable().RiskDetails().Single();
Check(SpeciesRiskInfo.Tooltip(alertInfo, "{0}\n{1}\n{2}") == "EN\n—\nAll. II",
    "Risk tooltip includes unflagged codes and marks missing categories");
Check(SpeciesRiskInfo.Tooltip(null, "{0}") == null, "No risk tooltip without an alert");

for (int flags = 0; flags < 8; flags++)
{
    var species = new Specie
    {
        id = Guid.NewGuid(),
        iucn_globaleNavigation = new Iucn { Alert = (flags & 1) != 0 },
        iucn_italiaNavigation = new Iucn { Alert = (flags & 2) != 0 },
        citesNavigation = new Cites { Alert = (flags & 4) != 0 }
    };
    var ids = new[] { species, new Specie() }.AsQueryable().RiskDetails().Select(r => r.Id).ToArray();
    Check(flags == 0 ? ids.Length == 0 : ids.SequenceEqual(new[] { species.id }),
        $"Species alert respects global, Italian and CITES flags ({flags})");
}

Check(new AppSettings().LabelPrinting.ShowDialog, "Label printing defaults to a popup");
Check(!new AppSettings().LabelPrinting.BluetoothOnWindows, "Windows Bluetooth printing is opt-in");
Check(new AppSettings().LabelPrinting.BluetoothIndividualTapeMm == 24, "Individual labels keep 24 mm until narrow tape is configured");
var configuredDeveloper = new ClaimsPrincipal(new ClaimsIdentity(
    [new Claim("UnipiUserID", "developer@university.example")], "portal"));
var otherAdministrator = new ClaimsPrincipal(new ClaimsIdentity(
    [new Claim("UnipiUserID", "colleague"), new Claim("family_name", "Picconi"), new Claim(ClaimTypes.Role, "Administrator")], "portal"));
Check(DeveloperAccount.IsAuthorized(configuredDeveloper, "developer"), "The configured developer account can manage organizations");
Check(!DeveloperAccount.IsAuthorized(configuredDeveloper, null) && !DeveloperAccount.IsAuthorized(otherAdministrator, "developer"),
    "An administrator or a matching surname cannot manage organizations without the configured username");
Check(DeveloperAccount.IsAuthorized(configuredDeveloper, "developer@university.example")
    && !DeveloperAccount.IsAuthorized(configuredDeveloper, "developer@other.example"),
    "A developer username configured with a domain must match that exact domain");
var selectedOrganization = Guid.NewGuid();
using (var db = new CheckContext(Options.Create(new AppSettings { DefaultOrganizationId = selectedOrganization })))
{
    ((QuerySet<Organizzazioni>)db.Organizzazioni).Rows.AddRange([
        new Organizzazioni { id = Guid.NewGuid(), attivo = true },
        new Organizzazioni { id = selectedOrganization, attivo = true }
    ]);
    var controller = new SettoriController(db);
    var sector = new Settori { settore = "Vivaio", organizzazione = Guid.NewGuid() };
    Check(await controller.Create(sector) is RedirectToActionResult && sector.organizzazione == selectedOrganization,
        "Creating a sector uses the installation organization instead of the one posted by the form");
}
using (var db = new CheckContext())
{
    ((QuerySet<Organizzazioni>)db.Organizzazioni).Rows.AddRange([
        new Organizzazioni { id = Guid.NewGuid(), attivo = true },
        new Organizzazioni { id = Guid.NewGuid(), attivo = true }
    ]);
    var controller = new SettoriController(db);
    Check(await controller.Create(new Settori { settore = "Vivaio" }) is ViewResult && db.SaveCalls == 0,
        "An installation with multiple active organizations requires an explicit default before saving");
}
using (var tickets = new DymoPrintTickets())
{
    var label = new DymoTicketLabel("Quercus ilex", "IT-UPlant", "0001", "https://portal.example/Individui/Details/test");
    var ticket = tickets.Issue(label);
    var redeemed = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => tickets.Redeem(ticket))));
    Check(redeemed.Count(item => item == label) == 1 && tickets.Redeem(ticket) == null,
        "A Bluetooth print ticket returns the label exactly once, including concurrent redemption");
    Check(tickets.Redeem("not-a-ticket") == null, "A foreign Bluetooth print request cannot redeem a label");

    var settings = new AppSettings { LabelPrinting = new LabelPrintingSettings { BluetoothOnWindows = true, ShowDialog = false } };
    var controller = new DymoBluetoothController(tickets, Options.Create(settings))
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
    };
    controller.Request.Host = new HostString("portal.example");
    var seed = controller.Issue(label.Name, label.Ipen, null, null, 2, DymoTicketLabel.Seed12) as JsonResult;
    var seedTicket = JsonSerializer.SerializeToElement(seed?.Value).GetProperty("ticket").GetString();
    Check(tickets.Redeem(seedTicket) is { Format: DymoTicketLabel.Seed12, Url: "", Number: "", Copies: 1, AllowPrinterSelection: false },
        "A 12 mm seed packet sends one direct copy without QR data");
    Check(controller.Issue(label.Name, label.Ipen, null, label.Url, 1, DymoTicketLabel.Seed12) is BadRequestResult,
        "A seed packet rejects a QR URL");
    var seedAccession = Guid.NewGuid();
    var seedCode = CompactLabelQr.Encode(seedAccession);
    var seedUrl = "https://portal.example/s/" + seedCode;
    Check(CompactLabelQr.TryDecode(seedCode, out var accessionFromQr) && accessionFromQr == seedAccession
        && !CompactLabelQr.TryDecode(seedCode + "=", out _), "The compact seed QR identifies its accession");
    Check(controller.Issue(label.Name, label.Ipen, null, seedUrl, 1, DymoTicketLabel.Seed12Qr) is BadRequestResult,
        "A 12 mm seed QR requires its test setting");
    settings.LabelPrinting.BluetoothSeedPacketQr = true;
    var seedQr = controller.Issue(label.Name, label.Ipen, null, seedUrl, 1, DymoTicketLabel.Seed12Qr) as JsonResult;
    var qrTicket = JsonSerializer.SerializeToElement(seedQr?.Value).GetProperty("ticket").GetString();
    Check(tickets.Redeem(qrTicket) is { Format: DymoTicketLabel.Seed12Qr, Number: "", Copies: 1 } qrLabel && qrLabel.Url == seedUrl,
        "A seed QR prints one direct 12 mm label with the compact accession link");
    Check(controller.Issue(label.Name, label.Ipen, null, label.Url, 1, DymoTicketLabel.Seed12Qr) is BadRequestResult,
        "A seed QR rejects a URL outside the accession QR route");
    Check(controller.Issue(label.Name, label.Ipen, label.Number, label.Url, 1, DymoTicketLabel.Individual19) is BadRequestResult,
        "A 19 mm individual label requires the configured tape width");
    settings.LabelPrinting.BluetoothIndividualTapeMm = 19;
    var narrow = controller.Issue(label.Name, label.Ipen, label.Number, label.Url, 1, DymoTicketLabel.Individual19) as JsonResult;
    var narrowTicket = JsonSerializer.SerializeToElement(narrow?.Value).GetProperty("ticket").GetString();
    Check(tickets.Redeem(narrowTicket) is { Format: DymoTicketLabel.Individual19 } narrowLabel && narrowLabel.Url == label.Url,
        "A 19 mm individual label keeps its individual QR URL");
    Check(controller.Issue(label.Name, label.Ipen, label.Number, "https://different.example/Individui/Details/test", 1,
        DymoTicketLabel.Individual19) is BadRequestResult, "A 19 mm individual label rejects QR URLs on other portals");
    var individualUrl = "https://portal.example/i/" + CompactLabelQr.Encode(Guid.NewGuid());
    settings.LabelPrinting.BluetoothSeedPacketQr = false;
    Check(controller.Issue(label.Name, label.Ipen, label.Number, individualUrl, 1, DymoTicketLabel.Individual12) is BadRequestResult,
        "A 12 mm individual QR requires the seed button QR setting");
    settings.LabelPrinting.BluetoothSeedPacketQr = true;
    var tiny = controller.Issue(label.Name, label.Ipen, label.Number, individualUrl, 1, DymoTicketLabel.Individual12) as JsonResult;
    var tinyTicket = JsonSerializer.SerializeToElement(tiny?.Value).GetProperty("ticket").GetString();
    Check(tickets.Redeem(tinyTicket) is { Format: DymoTicketLabel.Individual12 } tinyLabel && tinyLabel.Url == individualUrl
        && tinyLabel.Number == label.Number && settings.LabelPrinting.BluetoothIndividualTapeMm == 19,
        "The 12 mm seed button can print an individual QR alongside the 19 mm printer button");
    Check(controller.Issue(label.Name, label.Ipen, label.Number, seedUrl, 1, DymoTicketLabel.Individual12) is BadRequestResult,
        "A 12 mm individual label rejects seed packet links");
    settings.LabelPrinting.ShowDialog = true;
    Check(controller.Issue(label.Name, label.Ipen, null, null, 1, DymoTicketLabel.Seed12) is BadRequestResult
        && controller.Issue(label.Name, label.Ipen, label.Number, label.Url, 2) is JsonResult,
        "The existing popup keeps legacy printing and copies");
}
var noPrintingConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
{
    ["AppSettings:Application:NomeAppShort"] = "Test"
}).Build().GetSection("AppSettings").Get<AppSettings>();
Check(noPrintingConfiguration.LabelPrinting.ShowDialog, "Missing label printing configuration preserves popup mode");
var directPrintingConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
{
    ["AppSettings:LabelPrinting:ShowDialog"] = "false",
    ["AppSettings:LabelPrinting:PrinterName"] = "640CB USB"
}).Build().GetSection("AppSettings").Get<AppSettings>();
Check(!directPrintingConfiguration.LabelPrinting.ShowDialog && directPrintingConfiguration.LabelPrinting.PrinterName == "640CB USB",
    "Explicit label printing configuration enables direct printing and binds the printer name");

using (var approvals = new MobileLoginApprovals())
{
    var secret = RandomNumberGenerator.GetBytes(32);
    var verifier = WebEncoders.Base64UrlEncode(secret);
    var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    var user = Guid.NewGuid();

    Check(approvals.Redeem(verifier) == null, "Mobile sign-in requires portal approval");
    Check(approvals.Approve(challenge, user), "Mobile sign-in accepts portal approval");
    Check(approvals.Redeem(challenge) == null, "The browser challenge cannot redeem its own approval");
    Check(!approvals.Approve(challenge, Guid.NewGuid()), "A second account cannot replace a mobile approval");
    var redemptions = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => approvals.Redeem(verifier))));
    Check(redemptions.Count(id => id == user) == 1, "Only one concurrent request can redeem the mobile approval");
    Check(!approvals.Approve(challenge, user), "Reposting an approval does not reissue it");
}

using (var db = new CheckContext())
using (var approvals = new MobileLoginApprovals())
{
    var user = new Users { Id = Guid.NewGuid(), UnipiUserName = "mobile-test", IsEnabled = true };
    ((QuerySet<Users>)db.Users).Rows.Add(user);
    var http = new DefaultHttpContext
    {
        User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, user.UnipiUserName)], "portal"))
    };
    var controller = new MobileAuthController(db, approvals)
    {
        ControllerContext = new ControllerContext { HttpContext = http },
        Url = new ApprovalUrlHelper()
    };
    var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    Check(await controller.Approve(challenge, true, CancellationToken.None) is ViewResult
        { Model: MobileAuthController.ApprovalPage { ReturnToApp: true, Approved: false } }
        && approvals.Redeem(verifier) == null, "Opening the confirmation page cannot approve the app");
    Check(await controller.Confirm(challenge, true, CancellationToken.None) is StatusCodeResult { StatusCode: 303 }
        && http.Response.Headers.Location.ToString() ==
            "intent://login-complete/#Intent;scheme=it.unipi.uplant.mobile;package=it.unipi.uplant.mobile;"
            + "S.browser_fallback_url=https%3A%2F%2Fportal.example%2Fuplant%2Fmobile%2Fauth%2Fcomplete%3Fculture%3Dit-IT;end"
        && approvals.Redeem(verifier) == user.Id, "Approval returns to Android without disclosing the login proof");
    http.Response.Headers.Remove("Location");
    Check(await controller.Confirm(challenge, true, CancellationToken.None) is ViewResult
        { Model: MobileAuthController.ApprovalPage { Approved: false } }
        && !http.Response.Headers.ContainsKey("Location"), "A consumed approval cannot trigger another return redirect");
    var legacyChallenge = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    Check(await controller.Confirm(legacyChallenge, false, CancellationToken.None) is ViewResult
        { Model: MobileAuthController.ApprovalPage { Approved: true, AppLink: null } },
        "Earlier mobile builds keep the browser confirmation page");
    Check(controller.Complete() is ViewResult
        { Model: MobileAuthController.ApprovalPage { AppLink: not null } },
        "The browser fallback page provides a manual link back to Android");
}

using (var db = new CheckContext())
using (var approvals = new MobileLoginApprovals())
{
    var user = new Users { Id = Guid.NewGuid(), Name = "Mobile", LastName = "Test", IsEnabled = true };
    ((QuerySet<Users>)db.Users).Rows.Add(user);
    var assignedRoles = ((QuerySet<UserRole>)db.UserRole).Rows;
    var controller = new MobileAuthController(db, approvals)
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString("D"))], MobileLoginApprovals.SessionScheme))
            }
        }
    };

    foreach (var (roles, labels, trees) in new[]
    {
        (new[] { "Reader" }, false, false),
        (new[] { "Reader", "TreeManager" }, false, true),
        (new[] { "Operator" }, true, true),
        (new[] { "Administrator" }, true, true)
    })
    {
        assignedRoles.Clear();
        assignedRoles.AddRange(roles.Select(role => new UserRole
        {
            UserFK = user.Id,
            RoleFKNavigation = new Roles { Descr = role }
        }));
        var result = await controller.Profile(CancellationToken.None);
        Check(result is JsonResult { Value: MobileAuthController.MobileProfile profile }
            && profile.DisplayName == "Mobile Test" && profile.Roles.SequenceEqual(roles)
            && profile.CanViewIndividual && profile.CanUseLabels == labels && profile.CanViewTrees == trees,
            "The mobile menu matches the portal profile for " + string.Join("+", roles));
    }

    user.IsEnabled = false;
    Check(await controller.Profile(CancellationToken.None) is StatusCodeResult { StatusCode: 403 },
        "A disabled user loses access to the mobile profile");
}

using (var db = new CheckContext())
{
    var user = new Users { Id = Guid.NewGuid(), IsEnabled = true };
    ((QuerySet<Users>)db.Users).Rows.Add(user);
    var role = new Roles { Descr = "Reader" };
    ((QuerySet<UserRole>)db.UserRole).Rows.Add(new UserRole { UserFK = user.Id, RoleFKNavigation = role });
    var sector = new Settori { id = Guid.NewGuid(), settore = "Bosco", settore_en = "Woodland" };
    var collection = new Collezioni { id = Guid.NewGuid(), collezione = "Querce" };
    ((QuerySet<Settori>)db.Settori).Rows.Add(sector);
    ((QuerySet<Collezioni>)db.Collezioni).Rows.Add(collection);
    var rows = ((QuerySet<Ricercaind>)db.Ricercaind).Rows;
    for (var i = 1; i <= 21; i++)
    {
        rows.Add(new Ricercaind
        {
            id = Guid.NewGuid(), idsettore = sector.id, idcollezione = collection.id,
            settore = sector.settore, settore_en = sector.settore_en, collezione = collection.collezione,
            nome_scientifico = "Quercus ilex L.", genere = "Quercus", nome = "ilex",
            progressivo = $"0000000000{i:0000}", ipen = "IT-UPlant-21"
        });
    }
    rows.Add(new Ricercaind { nome_scientifico = "Quercus robur", idsettore = sector.id });
    var http = new DefaultHttpContext
    {
        User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString("D"))], MobileLoginApprovals.SessionScheme))
    };
    http.Request.Scheme = "https";
    var controller = new MobileIndividualsController(db)
    {
        ControllerContext = new ControllerContext { HttpContext = http },
        Url = new ApprovalUrlHelper()
    };

    Check((await controller.Search("", null, null, 0, default)).Result is BadRequestResult,
        "Mobile search requires a name or an advanced filter");
    var reader = (JsonResult)(await controller.Search("  QUERCUS  ", sector.id, collection.id, 0, default)).Result;
    Check(reader.Value is MobileIndividualsController.IndividualResults { HasMore: true } first
        && first.Items.Length == 20 && first.Items[0].Number == "00000000000021"
        && first.Items.All(item => item.Label == null),
        "Native search matches the scientific name and both filters, pages results, and hides printing from readers");
    role.Descr = "Operator";
    var next = (JsonResult)(await controller.Search("ilex", null, collection.id, 20, default)).Result;
    Check(next.Value is MobileIndividualsController.IndividualResults { HasMore: false } last
        && last.Items.Single().Label is { Name: "Quercus ilex", Ipen: "IT-UPlant-21", Number: "0001" } label
        && label.Url == $"https://portal.example/uplant/Individui/Details/{rows[0].id}",
        "Operators receive the desktop label fields and the individual detail URL");
    var json = JsonSerializer.SerializeToElement(next.Value, (JsonSerializerOptions)next.SerializerSettings);
    Check(json.GetProperty("items").ValueKind == JsonValueKind.Array,
        "The mobile endpoint serializes plain arrays for Android");

    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
    var filters = (JsonResult)(await controller.Filters(default)).Result;
    Check(filters.Value is MobileIndividualsController.IndividualFilters localized
        && localized.Sectors.Single().Name == "Woodland" && localized.Collections.Single().Name == "Querce",
        "Mobile filters use English names with Italian fallback");
    CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
    user.IsEnabled = false;
    Check((await controller.Search("ilex", null, null, 0, default)).Result is ForbidResult,
        "A disabled user loses access to native individual search");
}

using (var db = new CheckContext())
{
    var roles = new[] { "Administrator", "Operator", "Reader", "Discover", "TreeManager" }
        .ToDictionary(name => name, name => new Roles { Id = Guid.NewGuid(), Descr = name });
    ((QuerySet<Roles>)db.Roles).Rows.AddRange(roles.Values);
    var controller = new UsersController(db, null);
    var normalize = typeof(UsersController).GetMethod("NormalizeRoleSelectionAsync", BindingFlags.NonPublic | BindingFlags.Instance);
    foreach (var selected in new[] { new[] { "Reader" }, new[] { "Reader", "Discover" }, new[] { "Reader", "TreeManager" }, new[] { "Reader", "Discover", "TreeManager" }, new[] { "Operator", "Discover", "TreeManager" }, new[] { "Administrator", "Reader", "Discover" }, new[] { "Discover" } })
    {
        var ids = selected.Select(name => roles[name].Id).ToArray();
        var actual = await (Task<List<Guid>>)normalize.Invoke(controller, new object[] { ids });
        var expected = selected.Contains("Administrator") ? new[] { roles["Administrator"].Id } :
            selected.Any(name => name == "Reader" || name == "Operator") ? ids : Array.Empty<Guid>();
        Check(actual.ToHashSet().SetEquals(expected), "User role selection preserves explicit support tools: " + string.Join("+", selected));
    }
}

foreach (var module in new[]
{
    (Controller: typeof(U_Plant.Controllers.PercorsiController), Role: "Discover", OperatorRead: false),
    (Controller: typeof(InterventiAlberiController), Role: "TreeManager", OperatorRead: true),
    (Controller: typeof(IndividuiPercorsoController), Role: "Discover", OperatorRead: false)
})
{
    var filter = module.Controller.GetCustomAttribute<SupportToolAccessAttribute>();
    foreach (var roles in new[] { new[] { "Reader" }, new[] { "Reader", module.Role }, new[] { "Operator" }, new[] { "Operator", module.Role }, new[] { module.Role }, new[] { "Administrator" } })
    foreach (var action in new[] { "Index", "Details", "Create", "Edit", "Delete", "ShowHidden", "Inserisciindividuopercorso", "UploadImg", "DeleteImgConfirmed" })
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(roles.Select(r => new Claim(ClaimTypes.Role, r)), "test")) };
        var descriptor = new ActionDescriptor { RouteValues = new Dictionary<string, string> { ["action"] = action } };
        var context = new ActionExecutingContext(new ActionContext(http, new RouteData(), descriptor), new List<IFilterMetadata>(), new Dictionary<string, object>(), new object());
        filter.OnActionExecuting(context);
        var read = action == "Index" || action == "Details";
        var expected = roles.Contains("Administrator") ||
            (roles.Contains("Operator") && (roles.Contains(module.Role) || (read && module.OperatorRead))) ||
            (roles.Contains("Reader") && roles.Contains(module.Role) && read);
        Check((context.Result == null) == expected, module.Controller.Name + " " + string.Join("+", roles) + " " + action);
    }
}

foreach (var culture in new[] { "it-IT", "en-US" })
{
    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
    var row = new RisultatoRicercaInd { datainserimento = new DateTime(2026, 4, 3, 14, 30, 0) };
    var expectedDate = culture == "it-IT" ? "03/04/2026" : "4/3/2026";
    Check(DateLocalizationExtensions.LocalizedDate((Microsoft.AspNetCore.Mvc.Rendering.IHtmlHelper)null, row.datainserimento) == expectedDate,
        "Individual search preserves day and month when formatting last modification (" + culture + ")");
    Check(row.datainserimento?.ToString("yyyyMMdd", CultureInfo.InvariantCulture) == "20260403",
        "Individual search date sorting is culture independent (" + culture + ")");
    Check(DateLocalizationExtensions.LocalizedDate((Microsoft.AspNetCore.Mvc.Rendering.IHtmlHelper)null, (DateTime?)null) == string.Empty,
        "Missing individual search date remains empty (" + culture + ")");
}
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("it-IT");

foreach (var culture in new[] { "it-IT", "en-US" })
{
    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
    using var fixture = new Fixture();
    var controller = fixture.Individual();
    var result = controller.Create(Fixture.AccessionId, "nursery") as ViewResult;
    Check(result?.Model is StoricoIndividuo { individuoNavigation: not null } &&
        controller.ViewData["accessione"] is Guid id && id == Fixture.AccessionId,
        "Individual GET returns the view model and accession context (" + culture + ")");
}
CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("it-IT");

foreach (var failure in new[] { "date", "coordinates", "collection", "database" })
{
    using var fixture = new Fixture();
    fixture.Db.FailSave = failure == "database";
    var controller = fixture.Individual();
    var result = await fixture.Submit(controller,
        date: failure == "date" ? "not-a-date" : "2026-11-25",
        collection: failure == "collection" ? Guid.NewGuid() : Fixture.CollectionId,
        latitude: failure == "coordinates" ? "999" : "",
        longitude: failure == "coordinates" ? "11" : "");
    Check(result is ViewResult { Model: StoricoIndividuo { individuoNavigation.note: "preserved note" } } &&
        !controller.ModelState.IsValid && controller.ViewData["collezione"] != null &&
        controller.ViewData["tipo"] as string == "nursery",
        "Individual form survives " + failure + " error");
    Check(fixture.Db.SaveCalls == (failure == "database" ? 1 : 0),
        "Individual save count for " + failure);
    if (failure == "database")
        Check(fixture.Db.SavedTypes.Contains(typeof(Individui)) &&
            fixture.Db.SavedTypes.Contains(typeof(StoricoIndividuo)),
            "Both records belong to the same save attempt");
}
using (var fixture = new Fixture())
{
    var result = await fixture.Submit(fixture.Individual());
    Check(result is RedirectToActionResult { ControllerName: "Accessioni" } &&
        fixture.Db.SaveCalls == 1 && fixture.Db.SavedTypes.Length == 2,
        "Successful individual creation uses one save for both records");
}
using (var fixture = new Fixture())
{
    fixture.Db.FailSave = true;
    var controller = fixture.Accession();
    var result = await fixture.SubmitAccession(controller);
    Check(result is ViewResult && !controller.ModelState.IsValid &&
        new[] { "famiglia", "genere", "specie", "fornitore", "nazione", "regione" }
            .All(key => controller.ViewData[key] != null),
        "Accession SQL failure restores all required dropdowns");
}
using (var fixture = new Fixture())
{
    var controller = fixture.Accession();
    controller.ModelState.AddModelError("numeroEsemplari", "Invalid number");
    controller.ModelState.SetModelValue("note", "attempted note", "attempted note");
    var result = await controller.Edit(Fixture.AccessionId, "IPEN", Guid.NewGuid(),
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Fixture.SpeciesId,
        "IT", "99", "999", "locality", "", "", Guid.NewGuid(), 1, Guid.NewGuid(),
        Guid.NewGuid(), false, "", "attempted note", "", "", "", "");
    Check(result is ViewResult && fixture.Db.SaveCalls == 0 &&
        controller.ViewData["specie"] != null &&
        controller.ModelState["note"].AttemptedValue == "attempted note",
        "Invalid accession edit returns the form with attempted values");
}
using (var fixture = new Fixture())
{
    ((QuerySet<Users>)fixture.Db.Users).Rows.Clear();
    var controller = fixture.Attach(new SpecieController(fixture.Db, null, null, null,
        NullLogger<SpecieController>.Instance, null));
    var result = await controller.ApplyWfoDecision(new ApplyWfoDecisionInput
    {
        SpecieId = Fixture.SpeciesId,
        ReturnToAudit = true
    });
    Check(result is RedirectToActionResult { ActionName: "ReviewWfo" } &&
        fixture.Db.SaveCalls == 0 && controller.TempData.ContainsKey("WfoError"),
        "WFO refuses an unknown user without writing an empty validation ID");
}
using (var fixture = new Fixture())
{
    fixture.Db.FailSave = true;
    var controller = fixture.Attach(new SettoriController(fixture.Db));
    var result = await controller.Edit(Fixture.SectorId, new Settori
    {
        id = Fixture.SectorId, settore = "Sector", organizzazione = Fixture.OrganizationId
    });
    Check(result is ViewResult && !controller.ModelState.IsValid && !controller.ViewData.ContainsKey("organizzazione")
        && !fixture.Db.ChangeTracker.Entries<Settori>().Single().Property(item => item.organizzazione).IsModified,
        "Sector update reports SQL errors without exposing or updating its organization");
}
using (var fixture = new Fixture())
{
    var controller = fixture.Attach(new CollezioniController(fixture.Db));
    var result = await controller.Create(new Collezioni
    {
        collezione = "Collection", organizzazione = Fixture.OrganizationId, settore = Guid.NewGuid()
    });
    Check(result is ViewResult && !controller.ModelState.IsValid && fixture.Db.SaveCalls == 0,
        "Collection creation refuses an unknown sector before saving");
}
using (var fixture = new Fixture())
{
    var accession = ((QuerySet<Accessioni>)fixture.Db.Accessioni).Rows.Single();
    var species = accession.specieNavigation;
    species.nome_scientifico = "Achillea clypeolata Sm.";
    species.genereNavigation = new Generi { famigliaNavigation = new Famiglie { descrizione = "Asteraceae" } };
    species.arealeNavigation = new Areali { descrizione = "Angola, Namibia" };
    species.regnoNavigation = new Regni { descrizione = "Olartico" };
    var individual = new Individui { id = Guid.NewGuid(), accessioneNavigation = accession };
    ((QuerySet<Individui>)fixture.Db.Individui).Rows.Add(individual);
    var controller = fixture.Individual();

    Check(await controller.EsportaGravoStyle(individual.id, true, default) is FileContentResult file
        && file.FileDownloadName == "Achillea clypeolata Sm.txt"
        && Encoding.UTF8.GetString(file.FileContents) == "\uFEFFAchillea clypeolata Sm.;;Asteraceae;Angola, Namibia;(Olartico);Angola, Namibia",
        "GravoStyle export writes a UTF-8 data row, retaining empty fields and commas in values");

    species.arealeNavigation.descrizione = "Angola; Namibia";
    species.nome_scientifico = "Achillea clypeolata Sm. / aff.";
    species.regnoNavigation.descrizione = "(Olartico)";
    Check(await controller.EsportaGravoStyle(individual.id, false, default) is FileContentResult pipe
        && pipe.FileDownloadName == "Achillea clypeolata Sm. _ aff-pipe.txt"
        && Encoding.UTF8.GetString(pipe.FileContents) == "\uFEFFAchillea clypeolata Sm. / aff.||Asteraceae|Angola; Namibia|Olartico|Angola; Namibia",
        "GravoStyle export sanitizes the filename and preserves punctuation and the optional parentheses in the data");

    species.nome_scientifico = "Hypericum elodes L.";
    species.nome_comune = "Erba di San Giovanni delle torbiere, Iperico delle torbiere";
    species.genereNavigation.famigliaNavigation.descrizione = "Hypericaceae";
    species.arealeNavigation.descrizione = "W Europa";
    Check(await controller.EsportaGravoStyle(individual.id, true, default) is FileContentResult firstName
        && Encoding.UTF8.GetString(firstName.FileContents) == "\uFEFFHypericum elodes L.;Erba di San Giovanni delle torbiere;Hypericaceae;W Europa;(Olartico);W Europa",
        "GravoStyle exports only the first comma-separated common name");

    foreach (var (areale, regno, expected) in new[]
    {
        (" Non Definito ", "Olartico", ";(Olartico);"),
        ("W Europa", "(not defined)", "W Europa;;W Europa"),
        ("NOT DEFINED", "non definito", ";;")
    })
    {
        species.arealeNavigation.descrizione = areale;
        species.regnoNavigation.descrizione = regno;
        Check(await controller.EsportaGravoStyle(individual.id, true, default) is FileContentResult result
            && Encoding.UTF8.GetString(result.FileContents) == "\uFEFFHypericum elodes L.;Erba di San Giovanni delle torbiere;Hypericaceae;" + expected,
            $"GravoStyle keeps empty columns for undefined values ({areale}, {regno})");
    }

    accession.organizzazione = Guid.NewGuid();
    Check(await controller.EsportaGravoStyle(individual.id, false, default) is NotFoundResult,
        "GravoStyle export is scoped to the user's organization");
}

var qrBase = new Uri("https://portal.example/uplant/");
var qrId = Guid.NewGuid();
Check(IndividualQrLink.TryParse(qrBase, $"https://portal.example/uplant/Individui/Details/{qrId}", out var readId)
    && readId == qrId, "A PC label opens the mobile detail of the same individual");
Check(IndividualQrLink.TryParse(qrBase, $"https://portal.example/uplant/Individui/Details?tipo=ricerca&id={qrId}", out readId)
    && readId == qrId, "Mobile QR reading supports a query-string individual ID");
Check(!IndividualQrLink.TryParse(qrBase, $"https://other.example/uplant/Individui/Details/{qrId}", out _)
    && !IndividualQrLink.TryParse(qrBase, $"https://portal.example/other/Individui/Details/{qrId}", out _),
    "A QR cannot send the mobile session to another server or application");

using (var db = new CheckContext())
{
    var user = new Users { Id = Guid.NewGuid(), Name = "Mobile", LastName = "Test", IsEnabled = true };
    var individual = new Individui
    {
        id = Guid.NewGuid(), progressivo = "00000000000021", propagatoData = new DateTime(2026, 1, 1),
        accessioneNavigation = new Accessioni { ipen = "IT-UPlant-21" },
        settoreNavigation = new Settori { settore = "Bosco" },
        collezioneNavigation = new Collezioni { collezione = "Querce" }
    };
    var state = new StatoIndividuo { id = Guid.NewGuid(), stato = "Vivo" };
    var condition = new Condizioni { id = Guid.NewGuid(), condizione = "Buona" };
    var role = new Roles { Descr = "Reader" };
    ((QuerySet<Users>)db.Users).Rows.Add(user);
    ((QuerySet<Individui>)db.Individui).Rows.Add(individual);
    ((QuerySet<Ricercaind>)db.Ricercaind).Rows.Add(new Ricercaind { id = individual.id, nome_scientifico = "Quercus ilex" });
    ((QuerySet<UserRole>)db.UserRole).Rows.Add(new UserRole { UserFK = user.Id, RoleFKNavigation = role });
    ((QuerySet<StatoIndividuo>)db.StatoIndividuo).Rows.Add(state);
    ((QuerySet<Condizioni>)db.Condizioni).Rows.Add(condition);
    var http = new DefaultHttpContext
    {
        User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString("D"))], MobileLoginApprovals.SessionScheme))
    };
    var root = Path.Combine(Path.GetTempPath(), "uplant-mobile-test-" + Guid.NewGuid().ToString("N"));
    var controller = new MobileIndividualDetailsController(db, Options.Create(new AppSettings
    {
        Pathfile = new Pathfile
        {
            DocumentsBasePath = root, DocumentsMaxUploadBytes = "1024", AllowedDocExtensions = [".txt"],
            ImagesBasePath = root, ImagesMaxUploadBytes = "1024"
        }
    })) { ControllerContext = new ControllerContext { HttpContext = http } };
    var entry = new MobileIndividualDetailsController.HistoryInput(Guid.NewGuid(), state.id, condition.id, "  Irrigazione  ");
    Check(await controller.Details(individual.id, default) is JsonResult
        { Value: MobileIndividualDetailsController.IndividualDetails { ScientificName: "Quercus ilex", CanEdit: false } },
        "A reader can open the mobile record without write actions");
    Check(await controller.AddHistory(individual.id, entry, default) is ForbidResult, "A reader cannot add history");
    role.Descr = "Operator";
    Check(await controller.AddHistory(individual.id, entry, default) is ForbidResult,
        "A mobile write requires the native request header");
    http.Request.Headers["X-UPlant-Mobile"] = "1";
    Check(await controller.AddHistory(individual.id, entry, default) is NoContentResult
        && db.ChangeTracker.Entries<StoricoIndividuo>().Single().Entity is
            { operazioniColturali: "Irrigazione" } saved && saved.utente == user.Id && saved.individuo == individual.id,
        "History saves the operation against the selected individual and authenticated user");
    Check(await controller.AddHistory(individual.id, entry with { Condition = Guid.NewGuid() }, default) is BadRequestResult,
        "History rejects invalid reference data");

    try
    {
        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes("Campione"));
        var input = new MobileIndividualDetailsController.AttachmentInput
        {
            File = new FormFile(bytes, 0, bytes.Length, "file", @"..\scheda.txt"),
            Description = "Scheda di prova"
        };
        Check(await controller.AddDocument(individual.id, input, default) is NoContentResult,
            "The document upload succeeds with an allowed file type");
        var document = db.ChangeTracker.Entries<Documenti>().Single().Entity;
        var folder = Path.Combine(root, "EntityDocs", "Individui", individual.id.ToString());
        Check(document.nomefile == "scheda.txt" && document.utenteAcquisizione == user.Id
            && File.ReadAllText(Path.Combine(folder, document.nomefileFisico)) == "Campione",
            "The document is stored under the individual's configured folder, with its author and original name");
        ((QuerySet<Documenti>)db.Documenti).Rows.Add(document);
        role.Descr = "Reader";
        var details = (JsonResult)await controller.Details(individual.id, default);
        Check(((MobileIndividualDetailsController.IndividualDetails)details.Value).Documents.Single().Id == document.id,
            "The mobile document list exposes the ID needed to open it");
        var download = await controller.DownloadDocument(individual.id, document.id, default) as FileStreamResult;
        using (var downloaded = new StreamReader(download.FileStream))
        {
            Check(download.FileDownloadName == "scheda.txt" && download.ContentType == "text/plain"
                && await downloaded.ReadToEndAsync() == "Campione", "A reader can open the original document with its MIME type");
        }
        Check(await controller.DownloadDocument(Guid.NewGuid(), document.id, default) is NotFoundResult,
            "A document ID cannot be downloaded through another individual");
        ((QuerySet<Documenti>)db.Documenti).Rows.Add(new Documenti
        {
            id = Guid.NewGuid(), nomefileFisico = "../" + document.nomefileFisico, IndividuoId = individual.id, tipoEntita = "Individuo"
        });
        var invalidDocument = ((QuerySet<Documenti>)db.Documenti).Rows[^1];
        Check(await controller.DownloadDocument(individual.id, invalidDocument.id, default) is NotFoundResult,
            "An invalid stored document path is rejected");
        role.Descr = "Operator";
        if (OperatingSystem.IsWindows())
        {
            using var png = new MemoryStream();
            using (var bitmap = new System.Drawing.Bitmap(12, 8))
            {
                bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            }
            var photo = new MobileIndividualDetailsController.AttachmentInput
            {
                File = new FormFile(png, 0, png.Length, "file", "foto.png"), Credits = "Orto botanico"
            };
            Check(await controller.AddImage(individual.id, photo, default) is NoContentResult,
                "The mobile endpoint uploads a valid image");
            var photoRecord = db.ChangeTracker.Entries<ImmaginiIndividuo>().Single().Entity;
            var photoFolder = Path.Combine(root, individual.id.ToString());
            Check(File.Exists(Path.Combine(photoFolder, photoRecord.nomefile))
                && File.Exists(Path.Combine(photoFolder, "thumb", photoRecord.nomefile))
                && photoRecord is { visibile: false, credits: "Orto botanico", autore: "Mobile Test" },
                "The image and thumbnail use the existing server folder and private visibility");
            ((QuerySet<ImmaginiIndividuo>)db.ImmaginiIndividuo).Rows.Add(photoRecord);
            role.Descr = "Reader";
            details = (JsonResult)await controller.Details(individual.id, default);
            Check(((MobileIndividualDetailsController.IndividualDetails)details.Value).Images.Single().Id == photoRecord.id,
                "The mobile image list exposes the ID needed for the preview");
            var image = await controller.DownloadImage(individual.id, photoRecord.id, default) as FileStreamResult;
            await using (var stream = image.FileStream)
            {
                Check(image.ContentType == "image/jpeg" && stream.ReadByte() == 0xff && stream.ReadByte() == 0xd8,
                    "A reader can load the full image for the selected individual");
            }
            Check(await controller.DownloadImage(Guid.NewGuid(), photoRecord.id, default) is NotFoundResult,
                "An image ID cannot be previewed through another individual");
            role.Descr = "Operator";
        }
        user.IsEnabled = false;
        Check(await controller.DownloadDocument(individual.id, document.id, default) is ForbidResult,
            "A disabled account cannot open a mobile attachment");
        user.IsEnabled = true;
        db.FailSave = true;
        try { await controller.AddDocument(individual.id, input, default); }
        catch (DbUpdateException) { }
        Check(Directory.GetFiles(folder).Length == 1, "A failed database save removes the new document file");
    }
    finally
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
using (var db = new CheckContext())
{
    var user = new Users { Id = Guid.NewGuid(), IsEnabled = true, Name = "Operator" };
    var plant = new Individui
    {
        id = Guid.NewGuid(), progressivo = "1234", settoreNavigation = new Settori { settore = "Bosco" },
        collezioneNavigation = new Collezioni { collezione = "Querce" },
        accessioneNavigation = new Accessioni { specieNavigation = new Specie { nome_scientifico = "Quercus ilex" } }
    };
    var state = new StatoIndividuo { id = Guid.NewGuid(), stato = "Vivo" };
    var condition = new Condizioni { id = Guid.NewGuid(), condizione = "Buona" };
    var priority = new TipoPrioritaAlberi { id = Guid.NewGuid(), livello = 2, descrizione = "Media" };
    var type = new TipoInterventiAlberi { id = Guid.NewGuid(), descrizione = "Potatura" };
    var provider = new Fornitori { id = Guid.NewGuid(), attivo = true, usaPerInterventiAlberi = true, descrizione = "Squadra" };
    var roles = ((QuerySet<UserRole>)db.UserRole).Rows;
    roles.Add(new UserRole { UserFK = user.Id, RoleFKNavigation = new Roles { Descr = "Operator" } });
    ((QuerySet<Users>)db.Users).Rows.Add(user);
    ((QuerySet<Individui>)db.Individui).Rows.Add(plant);
    ((QuerySet<Ricercaind>)db.Ricercaind).Rows.Add(new Ricercaind
        { id = plant.id, progressivo = plant.progressivo, nome_scientifico = "Quercus ilex" });
    ((QuerySet<StatoIndividuo>)db.StatoIndividuo).Rows.Add(state);
    ((QuerySet<Condizioni>)db.Condizioni).Rows.Add(condition);
    ((QuerySet<TipoPrioritaAlberi>)db.TipoPrioritaAlberi).Rows.Add(priority);
    ((QuerySet<TipoInterventiAlberi>)db.TipoInterventiAlberi).Rows.Add(type);
    ((QuerySet<Fornitori>)db.Fornitori).Rows.Add(provider);
    var http = new DefaultHttpContext
    {
        User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString("D"))], MobileLoginApprovals.SessionScheme))
    };
    http.Request.Headers["X-UPlant-Mobile"] = "1";
    var controller = new MobileTreesController(db) { ControllerContext = new ControllerContext { HttpContext = http } };
    var interventionId = Guid.NewGuid();
    var input = new MobileTreesController.TreeInput(true, null, priority.id, type.id, provider.id, state.id, condition.id, false, "Ramo secco", "");
    Check(await controller.List("1234", 0, default) is JsonResult { Value: MobileTreesController.TreeResults matches }
        && matches.Items.Single().Id == plant.id, "The native trees search supports an individual number");
    Check(await controller.Save(plant.id, interventionId, input, default) is ForbidResult,
        "An operator without TreeManager may read but cannot write tree interventions");
    roles.Add(new UserRole { UserFK = user.Id, RoleFKNavigation = new Roles { Descr = "TreeManager" } });
    Check(await controller.Save(plant.id, interventionId, input, default) is NoContentResult,
        "TreeManager can open an intervention");
    var tracked = db.ChangeTracker.Entries<InterventiAlberi>().Single().Entity;
    tracked.individuoNavigation = plant;
    tracked.interventoNavigation = type;
    tracked.fornitoreNavigation = provider;
    tracked.prioritaNavigation = priority;
    ((QuerySet<InterventiAlberi>)db.InterventiAlberi).Rows.Add(tracked);
    Check(await controller.List("", 0, default) is JsonResult { Value: MobileTreesController.TreeResults initial }
        && initial.Items.Single() is { Closed: false, Priority: "Media" }, "The trees list shows the open intervention and its priority");
    Check(await controller.Save(plant.id, interventionId, input with { Create = false }, default) is ConflictResult,
        "An outdated intervention edit is rejected");
    var closing = input with { Create = false, ExpectedChangedAt = tracked.dataultimamodifica, Closed = true };
    Check(await controller.Save(plant.id, interventionId, closing, default) is BadRequestResult,
        "Closing an intervention requires the outcome");
    Check(await controller.Save(plant.id, interventionId, closing with { Outcome = "Ramo rimosso" }, default) is NoContentResult,
        "TreeManager can close an open intervention");
    var history = db.ChangeTracker.Entries<StoricoIndividuo>().Single().Entity;
    Check(tracked.storicoIndividuoId == history.id && history.individuo == plant.id && history.utente == user.Id
        && history.operazioniColturali == "Ramo rimosso",
        "Closing an intervention saves its outcome in the individual history with the authenticated author");
    Check(await controller.Save(plant.id, interventionId, closing with { ExpectedChangedAt = tracked.dataultimamodifica }, default)
        is ForbidResult, "A TreeManager operator cannot change a closed intervention");
}
Console.WriteLine(passed + " regression checks passed. No database connection was opened.");

sealed class ApprovalUrlHelper : IUrlHelper
{
    public ActionContext ActionContext => throw new NotSupportedException();
    public string Action(UrlActionContext context) => context.Controller == "Individui"
        ? $"https://portal.example/uplant/Individui/Details/{new RouteValueDictionary(context.Values)["id"]}"
        : "https://portal.example/uplant/mobile/auth/complete?culture=it-IT";
    public string Content(string contentPath) => throw new NotSupportedException();
    public bool IsLocalUrl(string url) => throw new NotSupportedException();
    public string Link(string routeName, object values) => throw new NotSupportedException();
    public string RouteUrl(UrlRouteContext context) => throw new NotSupportedException();
}

sealed class Fixture : IDisposable
{
    public static readonly Guid AccessionId = Guid.NewGuid();
    public static readonly Guid SpeciesId = Guid.NewGuid();
    public static readonly Guid SectorId = Guid.NewGuid();
    public static readonly Guid CollectionId = Guid.NewGuid();
    public static readonly Guid OrganizationId = Guid.NewGuid();
    public CheckContext Db { get; } = new();
    readonly ServiceProvider services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
    LanguageService Language => new(services.GetRequiredService<IStringLocalizerFactory>());

    public Fixture()
    {
        var species = new Specie { id = SpeciesId, nome_scientifico = "Test species" };
        ((QuerySet<Specie>)Db.Specie).Rows.Add(species);
        ((QuerySet<Users>)Db.Users).Rows.Add(new Users
        {
            Id = Guid.NewGuid(), UnipiUserName = "pietro.picconi", IsEnabled = true,
            Organizzazione = OrganizationId
        });
        ((QuerySet<Organizzazioni>)Db.Organizzazioni).Rows.Add(new Organizzazioni { id = OrganizationId, attivo = true });
        ((QuerySet<Accessioni>)Db.Accessioni).Rows.Add(new Accessioni
        {
            id = AccessionId, specie = SpeciesId, specieNavigation = species,
            progressivo = "2026-0001", dataAcquisizione = new DateTime(2026, 11, 25),
            organizzazione = OrganizationId
        });
        ((QuerySet<Settori>)Db.Settori).Rows.Add(new Settori { id = SectorId, organizzazione = OrganizationId });
        ((QuerySet<Collezioni>)Db.Collezioni).Rows.Add(new Collezioni
        {
            id = CollectionId, settore = SectorId, organizzazione = OrganizationId
        });
    }

    public T Attach<T>(T controller) where T : Controller
    {
        var http = new DefaultHttpContext { RequestServices = services };
        http.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("UnipiUserID", "pietro.picconi@muse.it")], "Check"));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = http,
            RouteData = new Microsoft.AspNetCore.Routing.RouteData(),
            ActionDescriptor = new Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor()
        };
        controller.Url = new Microsoft.AspNetCore.Mvc.Routing.UrlHelper(controller.ControllerContext);
        controller.TempData = new TempDataDictionary(http, new MemoryTempData());
        return controller;
    }
    public IndividuiController Individual() =>
        Attach(new IndividuiController(Db, Options.Create(new AppSettings()), null, Language));
    public AccessioniController Accession() => Attach(new AccessioniController(Db,
        new ConfigurationBuilder().Build(), Options.Create(new UPlant.Models.Application()),
        Options.Create(new MapSettings()), Options.Create(new AppSettings()), Language));
    public Task<IActionResult> Submit(IndividuiController controller, string date = "2026-11-25",
        Guid? collection = null, string latitude = "", string longitude = "") =>
        controller.Create(AccessionId, Guid.Empty, "", Guid.NewGuid(), date, Guid.NewGuid(),
            SectorId, collection ?? CollectionId, false, "destination", "preserved note",
            Guid.NewGuid(), Guid.NewGuid(), "operation", Guid.NewGuid(), Guid.NewGuid(),
            "", "", latitude, longitude, "nursery");
    public Task<IActionResult> SubmitAccession(AccessioniController controller) =>
        controller.Create("2026-11-25", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, Guid.Empty, SpeciesId, false, "",
            "IT", "99", "999", "locality", true, "", "habitat", Guid.NewGuid(), 1,
            Guid.NewGuid(), Guid.NewGuid(), "note", "", "", "", "", "IPEN");
    public void Dispose() { Db.Dispose(); services.Dispose(); }
}

sealed class ReleaseClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
    public override DateTimeOffset GetUtcNow() => Now;
}

sealed class ZenodoStub : HttpMessageHandler, IHttpClientFactory
{
    public int Downloads { get; private set; }
    public bool Incomplete { get; set; }
    public int Calls { get; private set; }
    public string Version { get; set; } = "2026-06";
    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri.AbsolutePath.EndsWith(".zip"))
        {
            Downloads++;
            await Task.Yield();
            using var buffer = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(buffer, System.IO.Compression.ZipArchiveMode.Create, true))
            {
                foreach (var name in Incomplete ? new[] { "Name.tsv" } : new[] { "Name.tsv", "Taxon.tsv" })
                {
                    using var entry = zip.CreateEntry("data/" + name).Open();
                    entry.WriteByte(65);
                }
            }
            return new HttpResponseMessage { Content = new ByteArrayContent(buffer.ToArray()) };
        }
        Calls++;
        await Task.Yield();
        if (Version == null) throw new HttpRequestException("Offline");
        request.RequestUri = new Uri("https://zenodo.org/records/123");
        return new HttpResponseMessage
        {
            RequestMessage = request,
            Content = new StringContent($"""
                <a href="/records/123/files/plant_list_{Version}.json.zip">JSON</a>
                <a href="/records/123/files/wfo_plantlist_{Version}.zip?download=1">Download</a>
                """)
        };
    }
}

sealed class MemoryTempData : ITempDataProvider
{
    public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
    public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
}
