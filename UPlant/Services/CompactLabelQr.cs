namespace UPlant.Services;

public static class CompactLabelQr
{
    public const string SeedPath = "s/";
    public const string IndividualPath = "i/";
    public const string SeedRouteName = "SeedPacketQr";
    public const string IndividualRouteName = "CompactIndividualQr";

    public static string Encode(Guid id) => Convert.ToBase64String(id.ToByteArray())[..22].Replace('+', '-').Replace('/', '_');

    public static bool TryDecode(string code, out Guid id)
    {
        id = Guid.Empty;
        if (code is not { Length: 22 } || !code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) return false;
        Span<byte> bytes = stackalloc byte[16];
        if (!Convert.TryFromBase64String(code.Replace('-', '+').Replace('_', '/') + "==", bytes, out var length) || length != bytes.Length)
            return false;
        id = new Guid(bytes);
        return id != Guid.Empty && Encode(id) == code;
    }

    public static bool TryReadPath(Uri portal, Uri url, string relativePath, out Guid id)
    {
        id = Guid.Empty;
        var prefix = new Uri(portal, relativePath).AbsolutePath;
        return url.Query.Length == 0 && url.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && TryDecode(url.AbsolutePath[prefix.Length..], out id);
    }
}
