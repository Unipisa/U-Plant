using System.IO.Compression;
using System.Text.Json;

namespace UPlant.Services;

public sealed class WfoSnapshotUpdater(WfoReleaseService releases, IHttpClientFactory clients,
    ILogger<WfoSnapshotUpdater> logger, string directory) : BackgroundService
{
    private readonly SemaphoreSlim download = new(1, 1);
    public static string CacheDirectory => Path.Combine(Path.GetTempPath(), "UPlant", "WfoNomenclatureImports");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = TimeSpan.FromMinutes(5);
            try
            {
                var release = await releases.GetAsync(stoppingToken);
                if (release != null)
                {
                    await EnsureCurrentAsync(release, stoppingToken);
                    delay = releases.TimeUntilRefresh;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Aggiornamento ZIP WFO fallito. Mantengo la versione locale");
                delay = TimeSpan.FromHours(1);
            }
            await Task.Delay(delay, stoppingToken);
        }
    }

    public async Task<WfoSnapshotCacheInfo> LatestAsync(CancellationToken token)
    {
        if (!Directory.Exists(directory)) return null;
        foreach (var path in Directory.EnumerateFiles(directory, "*.snapshot.json")
                     .OrderByDescending(File.GetLastWriteTimeUtc))
        {
            try
            {
                await using var stream = File.OpenRead(path);
                var info = await JsonSerializer.DeserializeAsync<WfoSnapshotCacheInfo>(stream, cancellationToken: token);
                if (!string.IsNullOrWhiteSpace(info?.FileToken) && info.FileToken == Path.GetFileName(info.FileToken)
                    && File.Exists(Path.Combine(directory, info.FileToken)))
                    return info;
            }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "Metadati WFO non leggibili: {Path}", path);
            }
        }
        return null;
    }

    public async Task<WfoSnapshotCacheInfo> EnsureCurrentAsync(WfoRelease release, CancellationToken token)
    {
        await download.WaitAsync(token);
        try
        {
            var current = await LatestAsync(token);
            if (release.Matches(current?.FileName)) return current;
            if (current?.FileName?.StartsWith("wfo_plantlist_", StringComparison.OrdinalIgnoreCase) == true &&
                string.Compare(current.FileName, release.FileName, StringComparison.OrdinalIgnoreCase) > 0)
                throw new InvalidDataException("La versione locale risulta più recente di quella su Zenodo.");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(15));
            return await DownloadAsync(release, timeout.Token);
        }
        finally { download.Release(); }
    }

    private async Task<WfoSnapshotCacheInfo> DownloadAsync(WfoRelease release, CancellationToken token)
    {
        using var client = clients.CreateClient(nameof(WfoSnapshotUpdater));
        client.DefaultRequestHeaders.UserAgent.ParseAdd("UPlant/1.0");
        client.DefaultRequestHeaders.Referrer = new Uri(release.PageUrl);
        using var response = await client.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        var disposition = response.Content.Headers.ContentDisposition;
        var name = disposition?.FileNameStar ?? disposition?.FileName;
        if (name != null && !release.Matches(name.Trim('"')))
            throw new InvalidDataException("Nome archivio WFO inatteso.");

        Directory.CreateDirectory(directory);
        var id = Guid.NewGuid().ToString("N");
        var zip = Path.Combine(directory, id + ".zip");
        var metadata = Path.Combine(directory, id + ".snapshot.json");
        var info = new WfoSnapshotCacheInfo
        {
            FileToken = id + ".zip", FileName = release.FileName, SourceUrl = release.DownloadUrl
        };
        try
        {
            await using (var output = File.Create(zip + ".part"))
                await response.Content.CopyToAsync(output, token);

            using (var archive = ZipFile.OpenRead(zip + ".part"))
            {
                foreach (var required in new[] { "Name.tsv", "Taxon.tsv" })
                {
                    var entry = archive.Entries.FirstOrDefault(e => e.Name.Equals(required, StringComparison.OrdinalIgnoreCase));
                    if (entry == null || entry.Length == 0)
                        throw new InvalidDataException($"Archivio WFO incompleto: manca {required}.");
                    await using var input = entry.Open();
                    await input.CopyToAsync(Stream.Null, token);
                }
            }

            info.DownloadedAtUtc = DateTime.UtcNow;
            await File.WriteAllTextAsync(metadata + ".part", JsonSerializer.Serialize(info), token);
            token.ThrowIfCancellationRequested();
            File.Move(zip + ".part", zip);
            try { File.Move(metadata + ".part", metadata); }
            catch { File.Delete(zip); throw; }
            logger.LogInformation("Aggiornato archivio WFO locale: {FileName}", info.FileName);
            return info;
        }
        finally
        {
            File.Delete(zip + ".part");
            File.Delete(metadata + ".part");
        }
    }
}

public sealed class WfoSnapshotCacheInfo
{
    public string FileToken { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string FileUrl { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DateTime DownloadedAtUtc { get; set; }
}
