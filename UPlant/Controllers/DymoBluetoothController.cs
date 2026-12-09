using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using UPlant.Models;
using UPlant.Services;

namespace UPlant.Controllers;

[Route("dymo/bluetooth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DymoBluetoothController(DymoPrintTickets tickets, IOptions<AppSettings> settings) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [HttpPost("ticket")]
    [Authorize(Roles = "Administrator,Operator,TreeKeeper,Discover,Seminum,Utility")]
    [ValidateAntiForgeryToken]
    public IActionResult Issue([FromForm] string name, [FromForm] string ipen, [FromForm] string number,
        [FromForm] string url, [FromForm] int copies = 1, [FromForm] string format = null)
    {
        var printing = settings.Value.LabelPrinting;
        if (printing?.BluetoothOnWindows != true) return NotFound();
        if (!ModelState.IsValid || (printing.ShowDialog && copies is < 1 or > 20)) return BadRequest();
        name ??= "";
        ipen ??= "";
        number ??= "";
        if (!Valid(name, 240) || !Valid(ipen, 120) || !Valid(number, 80)
            || format is not (null or DymoTicketLabel.Individual19 or DymoTicketLabel.Individual12 or DymoTicketLabel.Seed12 or DymoTicketLabel.Seed12Qr)
            || (printing.ShowDialog && format != null)
            || (format == DymoTicketLabel.Individual19 && printing.BluetoothIndividualTapeMm != 19)
            || (format == DymoTicketLabel.Individual12 && printing.BluetoothIndividualTapeMm != 12)) return BadRequest();

        if (format == DymoTicketLabel.Seed12)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(ipen)
                || !string.IsNullOrEmpty(number) || !string.IsNullOrEmpty(url)) return BadRequest();
            return IssueTicket(new DymoTicketLabel(name, ipen, "", "", Format: format));
        }

        if (url is not { Length: <= 2048 } || !Uri.TryCreate(url, UriKind.Absolute, out var address)
            || address.Scheme != "https" || address.UserInfo.Length != 0 || address.Fragment.Length != 0
            || !Uri.TryCreate("https://" + Request.Host.Value, UriKind.Absolute, out var portal)
            || !address.GetLeftPart(UriPartial.Authority).Equals(portal.GetLeftPart(UriPartial.Authority),
                StringComparison.OrdinalIgnoreCase))
            return BadRequest();

        if (format is DymoTicketLabel.Seed12Qr or DymoTicketLabel.Individual12)
        {
            var portalPath = new Uri(portal, Request.PathBase.ToUriComponent().TrimEnd('/') + "/");
            var seed = format == DymoTicketLabel.Seed12Qr;
            if ((seed && (!printing.BluetoothSeedPacketQr || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(ipen)
                    || !string.IsNullOrEmpty(number)))
                || !CompactLabelQr.TryReadPath(portalPath, address, seed ? CompactLabelQr.SeedPath : CompactLabelQr.IndividualPath, out _))
                return BadRequest();
        }

        return IssueTicket(new DymoTicketLabel(name, ipen, number, address.AbsoluteUri,
            printing.ShowDialog ? copies : 1, printing.ShowDialog, format));
    }

    [HttpPost("redeem")]
    [AllowAnonymous]
    public IActionResult Redeem([FromBody] TicketInput input)
    {
        if (settings.Value.LabelPrinting?.BluetoothOnWindows != true) return NotFound();
        var label = tickets.Redeem(input?.Ticket);
        return label == null ? NotFound() : new JsonResult(label, JsonOptions);
    }

    private static bool Valid(string value, int max) => value.Length <= max && !value.Any(char.IsControl);

    private JsonResult IssueTicket(DymoTicketLabel label) => new(new { ticket = tickets.Issue(label) }, JsonOptions);

    public sealed record TicketInput(string Ticket);
}
