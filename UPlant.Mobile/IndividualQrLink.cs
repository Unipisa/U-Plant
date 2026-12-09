using UPlant.Services;

namespace UPlant.Mobile;

internal static class IndividualQrLink
{
    public static bool TryParse(Uri server, string text, out Guid id)
    {
        id = Guid.Empty;
        if (!Uri.TryCreate(text.Trim(), UriKind.Absolute, out var url) || url.UserInfo.Length != 0
            || url.Scheme != server.Scheme || url.Port != server.Port
            || !string.Equals(url.IdnHost, server.IdnHost, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (url.Fragment.Length == 0 && CompactLabelQr.TryReadPath(server, url, CompactLabelQr.IndividualPath, out id))
        {
            return true;
        }

        var details = new Uri(server, "Individui/Details").AbsolutePath;
        var path = url.AbsolutePath.TrimEnd('/');
        if (path.Equals(details, StringComparison.OrdinalIgnoreCase))
        {
            var queryId = url.Query.TrimStart('?').Split('&')
                .FirstOrDefault(part => part.StartsWith("id=", StringComparison.OrdinalIgnoreCase));
            return queryId != null && Guid.TryParse(queryId[3..], out id) && id != Guid.Empty;
        }
        return path.StartsWith(details + "/", StringComparison.OrdinalIgnoreCase)
            && Guid.TryParse(path[(details.Length + 1)..], out id) && id != Guid.Empty;
    }
}
