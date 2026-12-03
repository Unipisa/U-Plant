using System.Text.Json;
using System.Text.Json.Serialization;

namespace UPlant.Dymo.Windows;

internal sealed record LabelRequest(string Name, string Ipen, string Number, string Url)
{
    public const string Prefix = "uplant-dymo://print/v1/";

    public static LabelRequest Parse(string launch, string portalAddress)
    {
        if (!launch.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || launch.Length > 4096)
            throw new FormatException("Richiesta di stampa non valida.");

        var payload = launch[Prefix.Length..];
        if (payload.Length == 0 || !payload.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new FormatException("Dati dell'etichetta non validi.");

        var base64 = payload.Replace('-', '+').Replace('_', '/');
        var label = JsonSerializer.Deserialize(Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '=')),
            LabelJson.Default.LabelRequest);
        if (label == null || !ValidText(label.Name, 240) || !ValidText(label.Ipen, 120)
            || !ValidText(label.Number, 80) || !TryPortal(portalAddress, out var portal)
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

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LabelRequest))]
internal sealed partial class LabelJson : JsonSerializerContext;
