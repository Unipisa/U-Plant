using System.Globalization;
using System.Text.RegularExpressions;

namespace UPlant.Services;

public sealed record WfoRelease(string PageUrl, string FileName, string Label)
{
    public const string LatestPage = "https://zenodo.org/records/18007552/latest";
    public string DownloadUrl => $"{PageUrl}/files/{FileName}?download=1";

    public bool Matches(string fileName) =>
        string.Equals(Path.GetFileName(fileName), FileName, StringComparison.OrdinalIgnoreCase);

    public static WfoRelease Parse(Uri page, string html)
    {
        if (page == null || page.GetLeftPart(UriPartial.Authority) != "https://zenodo.org" ||
            !Regex.IsMatch(page.AbsolutePath, @"^/records/[0-9]+/?$"))
            throw new InvalidDataException("Record Zenodo non riconosciuto.");

        // Use the actual archive link, not dates in the release notes or other formats.
        var path = page.AbsolutePath.TrimEnd('/');
        var links = Regex.Matches(html,
            $"""href\s*=\s*["'](?:https://zenodo\.org)?{Regex.Escape(path)}/files/(?<file>wfo_plantlist_(?<version>20[0-9][0-9]-[0-9][0-9])\.zip)(?=[?"'])""",
            RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        var match = links.FirstOrDefault();
        if (match == null || links.Any(m => m.Groups["file"].Value != match.Groups["file"].Value) ||
            !DateTime.TryParseExact(match.Groups["version"].Value, "yyyy-MM", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var version))
            throw new InvalidDataException("Archivio WFO Plant List non identificato.");

        return new WfoRelease("https://zenodo.org" + path, match.Groups["file"].Value,
            version.ToString("MMMM yyyy", CultureInfo.InvariantCulture));
    }
}

// One lookup per application instance, including when several pages open together.
public sealed class WfoReleaseService(IHttpClientFactory clients, TimeProvider clock,
    ILogger<WfoReleaseService> logger)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private DateTimeOffset expires;
    private WfoRelease cached;
    internal TimeSpan TimeUntilRefresh => TimeSpan.FromSeconds(
        Math.Max(1, (expires - clock.GetUtcNow()).TotalSeconds));

    public async Task<WfoRelease> GetAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (clock.GetUtcNow() < expires) return cached;
            using var client = clients.CreateClient(nameof(WfoReleaseService));
            client.Timeout = TimeSpan.FromSeconds(5);
            client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("UPlant/1.0");
            using var response = await client.GetAsync(WfoRelease.LatestPage, cancellationToken);
            response.EnsureSuccessStatusCode();
            cached = WfoRelease.Parse(response.RequestMessage?.RequestUri,
                await response.Content.ReadAsStringAsync(cancellationToken));
            expires = clock.GetUtcNow().AddHours(24);
            return cached;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
            ex is HttpRequestException or OperationCanceledException or InvalidDataException or RegexMatchTimeoutException)
        {
            logger.LogWarning(ex, "Verifica versione WFO su Zenodo non riuscita");
            expires = clock.GetUtcNow().AddMinutes(5);
            return cached = null;
        }
        finally
        {
            gate.Release();
        }
    }
}
