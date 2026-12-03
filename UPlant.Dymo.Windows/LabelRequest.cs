using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace UPlant.Dymo.Windows;

internal sealed record LabelRequest(string Name, string Ipen, string Number, string Url, int Copies,
    bool AllowPrinterSelection)
{
    public const string Prefix = "uplant-dymo://print/v2/";

    public static async Task<LabelRequest> RedeemAsync(string launch, string portalAddress)
    {
        if (!launch.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            || launch.Length != Prefix.Length + 43 || !TryPortal(portalAddress, out var portal))
            throw new FormatException("Richiesta di stampa non valida.");

        var ticket = launch[Prefix.Length..];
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
            || !Uri.TryCreate(label.Url, UriKind.Absolute, out var url) || url.UserInfo.Length != 0
            || url.Fragment.Length != 0 || !portal!.GetLeftPart(UriPartial.Authority)
                .Equals(url.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)
            || !HasIndividualPath(portal, url))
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
