using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UPlant.Mobile;

internal sealed class MobileSession(Uri server) : IDisposable
{
    private readonly HttpClient _client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        CookieContainer = new CookieContainer()
    })
    {
        BaseAddress = server,
        Timeout = TimeSpan.FromSeconds(15)
    };

    public static bool TryGetServer(string? address, out Uri server)
    {
        if (Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0
            && uri.Query.Length == 0 && uri.Fragment.Length == 0 && uri.Host.Length > 0)
        {
            server = new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
            return true;
        }

        server = null!;
        return false;
    }

    public static (string Verifier, string Challenge) CreateLogin()
    {
        var verifier = Encode(RandomNumberGenerator.GetBytes(32));
        return (verifier, Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    public Uri Page(string path, string culture) => new(server,
        $"{path}{(path.Contains('?') ? "&" : "?")}culture={Uri.EscapeDataString(culture)}");

    public async Task<MobileProfile?> ExchangeAsync(string verifier, CancellationToken cancellationToken)
    {
        using var response = await _client.PostAsJsonAsync("mobile/auth/exchange",
            new ExchangeRequest(verifier), MobileJson.Default.ExchangeRequest, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Accepted)
        {
            return null;
        }

        return await ReadProfileAsync(response, cancellationToken);
    }

    public async Task<MobileProfile> ProfileAsync()
    {
        using var response = await _client.GetAsync("mobile/auth/profile");
        return await ReadProfileAsync(response);
    }

    public async Task<IndividualFilters> IndividualFiltersAsync(string culture, CancellationToken cancellationToken) =>
        await _client.GetFromJsonAsync(Page("mobile/individuals/filters", culture), MobileJson.Default.IndividualFilters, cancellationToken)
        ?? throw new JsonException("Missing individual filters.");

    public async Task<IndividualResults> SearchIndividualsAsync(
        string name, Guid? sector, Guid? collection, int offset, string culture, CancellationToken cancellationToken)
    {
        var path = $"mobile/individuals?name={Uri.EscapeDataString(name)}&offset={offset}";
        if (sector.HasValue)
        {
            path += $"&sector={sector.Value:D}";
        }
        if (collection.HasValue)
        {
            path += $"&collection={collection.Value:D}";
        }
        return await _client.GetFromJsonAsync(Page(path, culture), MobileJson.Default.IndividualResults, cancellationToken)
            ?? throw new JsonException("Missing individual results.");
    }

    public bool TryReadIndividualQr(string text, out Guid id) => IndividualQrLink.TryParse(server, text, out id);

    public async Task<IndividualDetails> IndividualDetailsAsync(Guid id, string culture, CancellationToken token) =>
        await _client.GetFromJsonAsync(Page($"mobile/individuals/{id:D}", culture), MobileJson.Default.IndividualDetails, token)
        ?? throw new JsonException("Missing individual details.");

    public async Task<HistoryChoices> HistoryChoicesAsync(Guid id, string culture, CancellationToken token) =>
        await _client.GetFromJsonAsync(Page($"mobile/individuals/{id:D}/history/options", culture), MobileJson.Default.HistoryChoices, token)
        ?? throw new JsonException("Missing history options.");

    public Task AddHistoryAsync(Guid id, HistoryInput input, CancellationToken token) =>
        SendMobileWriteAsync($"mobile/individuals/{id:D}/history", JsonContent.Create(input, MobileJson.Default.HistoryInput), token);

    public Task UpdateCoordinatesAsync(Guid id, CoordinatesInput input, CancellationToken token) =>
        SendMobileWriteAsync($"mobile/individuals/{id:D}/coordinates",
            JsonContent.Create(input, MobileJson.Default.CoordinatesInput), token);

    public async Task<RouteSummary[]> RoutesAsync(string culture, CancellationToken token) =>
        await _client.GetFromJsonAsync(Page("mobile/routes", culture), MobileJson.Default.RouteSummaryArray, token)
        ?? throw new JsonException("Missing routes.");

    public async Task<RouteDetails> RouteAsync(Guid id, string culture, CancellationToken token) =>
        await _client.GetFromJsonAsync(Page($"mobile/routes/{id:D}", culture), MobileJson.Default.RouteDetails, token)
        ?? throw new JsonException("Missing route details.");

    public async Task<bool> AddRouteIndividualAsync(Guid routeId, Guid individualId, CancellationToken token) =>
        await SendMobileWriteAsync($"mobile/routes/{routeId:D}/individuals/{individualId:D}", null, token) == HttpStatusCode.OK;

    public Task RemoveRouteIndividualAsync(Guid routeId, Guid individualId, CancellationToken token) =>
        SendMobileWriteAsync($"mobile/routes/{routeId:D}/individuals/{individualId:D}", null, token, HttpMethod.Delete);

    public async Task<TreeResults> TreesAsync(string name, int offset, string culture, CancellationToken token) =>
        await _client.GetFromJsonAsync(Page($"mobile/trees?name={Uri.EscapeDataString(name)}&offset={offset}", culture),
            MobileJson.Default.TreeResults, token) ?? throw new JsonException("Missing trees.");

    public async Task<TreeDetails> TreeAsync(Guid id, string culture, CancellationToken token) =>
        await _client.GetFromJsonAsync(Page($"mobile/trees/{id:D}", culture), MobileJson.Default.TreeDetails, token)
        ?? throw new JsonException("Missing tree details.");

    public async Task<TreeChoices> TreeChoicesAsync(string culture, CancellationToken token) =>
        await _client.GetFromJsonAsync(Page("mobile/trees/options", culture), MobileJson.Default.TreeChoices, token)
        ?? throw new JsonException("Missing intervention options.");

    public Task SaveInterventionAsync(Guid treeId, Guid interventionId, TreeInput input, CancellationToken token) =>
        SendMobileWriteAsync($"mobile/trees/{treeId:D}/interventions/{interventionId:D}",
            JsonContent.Create(input, MobileJson.Default.TreeInput), token);

    public async Task AddAttachmentAsync(
        Guid id, bool image, FileResult file, string description, string credits, CancellationToken token)
    {
        var content = new MultipartFormDataContent();
        using (content)
        {
            var data = new StreamContent(await file.OpenReadAsync());
            if (MediaTypeHeaderValue.TryParse(file.ContentType, out var type))
            {
                data.Headers.ContentType = type;
            }
            content.Add(data, "file", file.FileName);
            content.Add(new StringContent(description), "description");
            if (image)
            {
                content.Add(new StringContent(credits), "credits");
            }
            await SendMobileWriteAsync($"mobile/individuals/{id:D}/{(image ? "images" : "documents")}", content, token);
        }
    }

    public async Task<string?> DownloadAttachmentAsync(Guid id, Guid attachmentId, bool image, Stream destination, CancellationToken token)
    {
        var path = $"mobile/individuals/{id:D}/{(image ? "images" : "documents")}/{attachmentId:D}";
        using var response = await _client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await response.Content.CopyToAsync(destination, token);
        return response.Content.Headers.ContentType?.MediaType;
    }

    private async Task<HttpStatusCode> SendMobileWriteAsync(string path, HttpContent? content, CancellationToken token,
        HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = content };
        request.Headers.Add("X-UPlant-Mobile", "1");
        using var response = await _client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        return response.StatusCode;
    }

    public async Task SignOutAsync()
    {
        using var response = await _client.PostAsync("mobile/auth/sign-out", null);
    }

    private static async Task<MobileProfile> ReadProfileAsync(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(MobileJson.Default.MobileProfile, cancellationToken)
            ?? throw new HttpRequestException("Missing UPlant profile.");
    }

    private static string Encode(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public void Dispose() => _client.Dispose();
}

internal sealed record ExchangeRequest(string Verifier);
internal sealed record MobileProfile(string DisplayName, string[] Roles, bool CanViewIndividual, bool CanUseLabels, bool CanViewTrees,
    bool CanViewRoutes = false);
internal sealed record RouteSummary(Guid Id, string Title, bool Active);
internal sealed record RouteDetails(string Title, string? Description, bool CanAddIndividuals, RouteIndividual[] Individuals,
    bool CanRemoveIndividuals = false);
internal sealed record RouteIndividual(Guid Id, string? ScientificName, string? Number, bool IsDead = false);
internal sealed record IndividualFilter(Guid? Id, string Name);
internal sealed record IndividualFilters(IndividualFilter[] Sectors, IndividualFilter[] Collections);
internal sealed record IndividualResults(IndividualResult[] Items, bool HasMore);
internal sealed record IndividualResult(Guid Id, string? ScientificName, string? Number, string? Sector, string? Collection,
    IndividualLabel? Label, bool IsDead = false, string? State = null);
internal sealed record IndividualLabel(string Name, string? Ipen, string Number, string Url);
internal sealed record IndividualDetails(string? ScientificName, string? Number, string? Ipen, string? Sector,
    string? Collection, DateTime PropagationDate, string? Notes, bool CanEdit, HistoryRow[] History,
    IndividualAttachment[] Documents, IndividualAttachment[] Images, string? Latitude = null, string? Longitude = null,
    bool CanEditCoordinates = false, bool IsDead = false);
internal sealed record CoordinatesInput(decimal Latitude, decimal Longitude);
internal sealed record HistoryRow(DateTime Date, string? Notes, string? State, string? Condition, string? User, Guid StateId, Guid ConditionId);
internal sealed record IndividualAttachment(string Name, string? Description, DateTime Date, Guid Id = default);
internal sealed record HistoryChoices(IndividualFilter[] States, IndividualFilter[] Conditions);
internal sealed record HistoryInput(Guid OperationId, Guid State, Guid Condition, string Notes);
internal sealed record TreeResults(TreeRow[] Items, bool HasMore);
internal sealed record TreeRow(Guid Id, string? ScientificName, string? Number, string? Sector, bool? Closed, string? Priority);
internal sealed record TreeDetails(string? ScientificName, string? Number, string? Sector, string? Collection,
    bool CanWrite, bool CanEditClosed, Guid? State, Guid? Condition, InterventionRow[] Interventions);
internal sealed record InterventionRow(Guid Id, DateTime OpenedAt, DateTime? ChangedAt, bool Closed,
    Guid Priority, Guid Type, Guid Provider, Guid State, Guid Condition, string? PriorityName,
    string? TypeName, string? ProviderName, string? Reason, string? Outcome);
internal sealed record TreeChoice(Guid Id, string Name, bool Active);
internal sealed record TreeChoices(TreeChoice[] Priorities, TreeChoice[] Types, TreeChoice[] Providers, TreeChoice[] States, TreeChoice[] Conditions);
internal sealed record TreeInput(bool Create, DateTime? ExpectedChangedAt, Guid Priority, Guid Type, Guid Provider,
    Guid State, Guid Condition, bool Closed, string Reason, string Outcome);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ExchangeRequest))]
[JsonSerializable(typeof(MobileProfile))]
[JsonSerializable(typeof(IndividualFilters))]
[JsonSerializable(typeof(IndividualResults))]
[JsonSerializable(typeof(IndividualDetails))]
[JsonSerializable(typeof(RouteSummary[]))]
[JsonSerializable(typeof(RouteDetails))]
[JsonSerializable(typeof(CoordinatesInput))]
[JsonSerializable(typeof(HistoryChoices))]
[JsonSerializable(typeof(HistoryInput))]
[JsonSerializable(typeof(TreeResults))]
[JsonSerializable(typeof(TreeDetails))]
[JsonSerializable(typeof(TreeChoices))]
[JsonSerializable(typeof(TreeInput))]
internal sealed partial class MobileJson : JsonSerializerContext
{
}
