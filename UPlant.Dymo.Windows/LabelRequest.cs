using System.Net.Http.Json;
using System.Text.Json.Serialization;
using UPlant.Services;

namespace UPlant.Dymo.Windows;

internal sealed record LabelRequest(string Name, string Ipen, string Number, string Url, int Copies,
    bool AllowPrinterSelection, string? Format = null)
{
    private const string LegacyPrefix = "uplant-dymo://print/v2/";
    private const string TapePrefix = "uplant-dymo://print/v3/";
    public const string Individual19 = "individual-19";
    public const string Individual12 = "individual-12";
    public const string Seed12 = "seed-12";
    public const string Seed12Qr = "seed-12-qr";

    public static async Task<LabelRequest> RedeemAsync(string launch, string portalAddress)
    {
        var tapeFormat = launch.StartsWith(TapePrefix, StringComparison.OrdinalIgnoreCase);
        var prefix = tapeFormat ? TapePrefix : LegacyPrefix;
        if (!launch.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || launch.Length != prefix.Length + 43 || !TryPortal(portalAddress, out var portal))
            throw new FormatException("Richiesta di stampa non valida.");

        var ticket = launch[prefix.Length..];
        if (!ticket.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new FormatException("Dati dell'etichetta non validi.");

        using var client = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(10) };
        using var response = await client.PostAsJsonAsync(new Uri(portal!, "dymo/bluetooth/redeem"),
            new TicketInput(ticket), LabelJson.Default.TicketInput);
        if (!response.IsSuccessStatusCode)
            throw new FormatException("La richiesta di stampa è scaduta o è già stata usata. Riprova dal portale.");
        var label = await response.Content.ReadFromJsonAsync(LabelJson.Default.LabelRequest);
        if (label == null || !ValidText(label.Name, 240) || !ValidText(label.Ipen, 120)
            || !ValidText(label.Number, 80) || label.Copies is < 1 or > 20
            || (!label.AllowPrinterSelection && label.Copies != 1)
            || (tapeFormat ? label.AllowPrinterSelection || label.Format is not (Individual19 or Individual12 or Seed12 or Seed12Qr) : label.Format != null)
            || !HasLabelContent(label, portal!))
            throw new FormatException("L'etichetta non appartiene al portale UPlant configurato o contiene dati non validi.");
        return label;
    }

    public static bool TryPortal(string address, out Uri? portal)
    {
        return Uri.TryCreate(address.TrimEnd('/') + "/", UriKind.Absolute, out portal)
            && portal.Scheme == "https" && portal.UserInfo.Length == 0 && portal.Query.Length == 0 && portal.Fragment.Length == 0;
    }

    private static bool ValidText(string? value, int max) =>
        value != null && value.Length <= max && !value.Any(char.IsControl);

    private static bool HasLabelContent(LabelRequest label, Uri portal)
    {
        var seed = label.Format is Seed12 or Seed12Qr;
        if (seed && (string.IsNullOrWhiteSpace(label.Name) || string.IsNullOrWhiteSpace(label.Ipen) || label.Number != ""))
            return false;
        if (label.Format == Seed12) return label.Url == "";
        if (!Uri.TryCreate(label.Url, UriKind.Absolute, out var address) || address.UserInfo.Length != 0
            || address.Fragment.Length != 0 || !portal.GetLeftPart(UriPartial.Authority)
                .Equals(address.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)) return false;
        return label.Format switch
        {
            Seed12Qr => CompactLabelQr.TryReadPath(portal, address, CompactLabelQr.SeedPath, out _),
            Individual12 => CompactLabelQr.TryReadPath(portal, address, CompactLabelQr.IndividualPath, out _),
            _ => HasIndividualPath(portal, address)
        };
    }

    private static bool HasIndividualPath(Uri portal, Uri url)
    {
        var action = new Uri(portal, "Individui/Details").AbsolutePath;
        var path = url.AbsolutePath.TrimEnd('/');
        if (path.Equals(action, StringComparison.OrdinalIgnoreCase))
        {
            return url.Query.TrimStart('?').Split('&').Any(pair =>
                pair.StartsWith("id=", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(pair[3..], out var id) && id != Guid.Empty);
        }
        return path.StartsWith(action + "/", StringComparison.OrdinalIgnoreCase)
            && Guid.TryParse(path[(action.Length + 1)..], out var pathId) && pathId != Guid.Empty;
    }
}

internal sealed record TicketInput(string Ticket);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LabelRequest))]
[JsonSerializable(typeof(TicketInput))]
internal sealed partial class LabelJson : JsonSerializerContext;
