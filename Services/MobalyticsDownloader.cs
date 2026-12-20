using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Poe2BuildSync.Models;

namespace Poe2BuildSync.Services;

/// <summary>
/// Downloads the same .build files that the Mobalytics "Build Planner Export" widget produces,
/// by calling the site's GraphQL API directly (no browser needed).
/// </summary>
public sealed partial class MobalyticsDownloader : IDisposable
{
    private const string Endpoint = "https://mobalytics.gg/api/poe-2/v1/graphql/query";

    private const string DocumentFields = "error data { id version updatedAt data { name buildVariants { values { id } } } }";

    private const string ByIdQuery =
        "query($input: Poe2UserGeneratedDocumentInputById!) { poe2 { documents { userGeneratedDocumentById(input: $input) { " + DocumentFields + " } } } }";

    private const string BySlugQuery =
        "query($input: Poe2UserGeneratedDocumentInputBySlug!) { poe2 { documents { userGeneratedDocumentBySlug(input: $input) { " + DocumentFields + " } } } }";

    private const string VersionQuery =
        "query($input: Poe2UserGeneratedDocumentInputById!) { poe2 { documents { userGeneratedDocumentById(input: $input) { error data { id version updatedAt } } } } }";

    private const string ExportQuery =
        "query($input: Poe2UserGeneratedDocumentInputById!, $variantId: String!) { poe2 { documents { userGeneratedDocumentById(input: $input) { error errorMessage data { exportToGame(variantId: $variantId) } } } } }";

    private static readonly string EquipmentQuery =
        "query($input: Poe2UserGeneratedDocumentInputById!) { poe2 { documents { userGeneratedDocumentById(input: $input) { " +
        "data { version updatedAt data { buildVariants { values { id equipment { " + MobalyticsEquipment.Selection +
        " } } } } } } } } }";

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };

    public MobalyticsDownloader()
    {
        // Cloudflare rejects requests without a browser-like user agent.
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36");
        _http.DefaultRequestHeaders.Add("Origin", "https://mobalytics.gg");
        _http.DefaultRequestHeaders.Referrer = new Uri("https://mobalytics.gg/");
    }

    /// <summary>The result of downloading a build guide.</summary>
    public sealed record DownloadedVariant(string Path, BuildVariant Variant);
    public sealed record DownloadResult(IReadOnlyList<DownloadedVariant> Files, string DocumentId, string VersionStamp);

    /// <summary>
    /// Returns the guide's document id and a stamp that changes every time its author edits it.
    /// With a known <paramref name="documentId"/> this is a single small request.
    /// </summary>
    public async Task<(string DocumentId, string VersionStamp)> GetVersionAsync(string url, string? documentId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(documentId))
        {
            var (_, data) = await LoadDocumentAsync(url, cancellationToken);
            return (data["id"]!.GetValue<string>(), StampOf(data));
        }

        var node = (await PostAsync(VersionQuery, new JsonObject { ["input"] = new JsonObject { ["id"] = documentId } },
                cancellationToken))
            ?["data"]?["poe2"]?["documents"]?["userGeneratedDocumentById"]?["data"];
        if (node is null) throw new InvalidOperationException("Mobalytics could not find that build.");
        return (documentId, StampOf(node));
    }

    private static string StampOf(JsonNode documentData) =>
        $"{documentData["version"]}|{documentData["updatedAt"]}";

    /// <summary>Finds the document behind a Mobalytics build URL.</summary>
    private async Task<(Uri Uri, JsonNode Data)> LoadDocumentAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
            !(uri.Host.Equals("mobalytics.gg", StringComparison.OrdinalIgnoreCase) ||
              uri.Host.EndsWith(".mobalytics.gg", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Please provide a valid Mobalytics URL.");

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
            throw new InvalidOperationException("The URL does not point to a Mobalytics build guide.");

        var last = segments[^1];
        var isId = Guid.TryParse(last, out _);
        var lookupId = isId ? last : null;

        // Profile URLs (/profile/<user>/builds/<slug>) use the document's own slugified name, which the
        // by-slug lookup doesn't know about, so find the document in the author's build list instead.
        var profileIndex = Array.FindIndex(segments, s => s.Equals("profile", StringComparison.OrdinalIgnoreCase));
        if (lookupId is null && profileIndex >= 0 && profileIndex + 3 < segments.Length)
        {
            lookupId = await FindProfileDocumentIdAsync(segments[profileIndex + 1], last, cancellationToken);
            isId = lookupId is not null;
        }

        var input = isId
            ? new JsonObject { ["id"] = lookupId }
            : new JsonObject { ["slug"] = last, ["type"] = segments[^2] };

        var document = (await PostAsync(isId ? ByIdQuery : BySlugQuery, new JsonObject { ["input"] = input }, cancellationToken))
            ?["data"]?["poe2"]?["documents"]?[isId ? "userGeneratedDocumentById" : "userGeneratedDocumentBySlug"];

        var documentData = document?["data"];
        if (documentData is null)
            throw new InvalidOperationException(
                $"Mobalytics could not find that build ({document?["error"]?.GetValue<string>() ?? "not found"}).");
        return (uri, documentData);
    }

    /// <summary>Downloads every build variant as a .build file into <paramref name="outputDirectory"/>.</summary>
    public async Task<DownloadResult> DownloadAsync(string url, string outputDirectory,
        CancellationToken cancellationToken = default)
    {
        var (uri, documentData) = await LoadDocumentAsync(url, cancellationToken);
        Directory.CreateDirectory(outputDirectory);

        var documentId = documentData["id"]!.GetValue<string>();
        var variantIds = documentData["data"]?["buildVariants"]?["values"]?.AsArray()
            .Select(v => v?["id"]?.GetValue<string>())
            .Where(id => !string.IsNullOrEmpty(id))
            .Select(id => id!)
            .Distinct(StringComparer.Ordinal)
            .ToList() ?? [];

        if (variantIds.Count == 0)
            throw new InvalidOperationException("This build guide has no build variants to export.");

        var files = new List<DownloadedVariant>();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var variantId in variantIds)
        {
            var export = (await PostAsync(ExportQuery,
                    new JsonObject { ["input"] = new JsonObject { ["id"] = documentId }, ["variantId"] = variantId },
                    cancellationToken))
                ?["data"]?["poe2"]?["documents"]?["userGeneratedDocumentById"];

            var payload = export?["data"]?["exportToGame"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(payload))
                throw new InvalidOperationException(
                    $"Mobalytics failed to export variant '{variantId}' ({export?["error"] ?? export?["errorMessage"]}).");

            // Mirror the website: add the source link to the file and name it after the variant.
            var name = "MyBuild";
            try
            {
                if (JsonNode.Parse(payload) is JsonObject build)
                {
                    if (build["name"]?.GetValue<string>() is { Length: > 0 } n) name = n;
                    build["link"] = uri.GetLeftPart(UriPartial.Path);
                    payload = build.ToJsonString();
                }
            }
            catch (JsonException) { /* keep payload as-is */ }

            var fileName = InvalidFileChars().Replace(name, "").Trim();
            if (fileName.EndsWith(".build", StringComparison.OrdinalIgnoreCase)) fileName = fileName[..^6].Trim();
            if (fileName.Length == 0) fileName = "MyBuild";

            var unique = fileName;
            for (var i = 2; !usedNames.Add(unique); i++) unique = $"{fileName} ({i})";

            var path = Path.Combine(outputDirectory, unique + ".build");
            await File.WriteAllTextAsync(path, payload, cancellationToken);
            files.Add(new DownloadedVariant(path, ItemAnalysis.ReadVariant(variantId, unique, payload)));
        }

        var stamp = StampOf(documentData);
        var equipment = await TryLoadEquipmentAsync(documentId, stamp, cancellationToken);
        for (var index = 0; index < files.Count; index++)
        {
            var file = files[index];
            if (equipment.TryGetValue(file.Variant.Id, out var gear))
                files[index] = file with { Variant = file.Variant with { ReferenceGear = gear } };
        }

        return new DownloadResult(files, documentId, stamp);
    }

    private async Task<Dictionary<string, IReadOnlyList<GuideEquipment>>> TryLoadEquipmentAsync(
        string documentId, string stamp, CancellationToken cancellationToken)
    {
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            var response = await PostAsync(EquipmentQuery,
                new JsonObject { ["input"] = new JsonObject { ["id"] = documentId } }, requestTimeout.Token);
            var document = response?["data"]?["poe2"]?["documents"]?["userGeneratedDocumentById"]?["data"];
            if (document is null || StampOf(document) != stamp) return [];
            return MobalyticsEquipment.ReadVariants(document["data"]?["buildVariants"]?["values"]);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return [];
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            // Equipment is optional. The exported guide notes are still available.
            return [];
        }
    }

    private const string ProfileAuthorQuery =
        "query($input: NgfProfileInput!) { poe2 { profiles { userProfile(input: $input) { error profile { author { id } } } } } }";

    private const string AuthorDocumentsQuery =
        "query($input: Poe2UserGeneratedDocumentsListInput!, $page: Poe2UserGeneratedDocumentsListPage!) { poe2 { documents { userGeneratedDocuments(input: $input, page: $page) { error pageInfo { cursor hasMoreItems } documents { id slugifiedName } } } } }";

    /// <summary>Finds the id of the build whose profile-URL slug is <paramref name="slug"/> among a user's builds.</summary>
    private async Task<string?> FindProfileDocumentIdAsync(string profileName, string slug, CancellationToken cancellationToken)
    {
        var profile = await PostAsync(ProfileAuthorQuery,
            new JsonObject { ["input"] = new JsonObject { ["profileName"] = profileName } }, cancellationToken);
        var authorId = profile?["data"]?["poe2"]?["profiles"]?["userProfile"]?["profile"]?["author"]?["id"]?.GetValue<string>();
        if (string.IsNullOrEmpty(authorId)) return null;

        string? cursor = null;
        while (true)
        {
            var page = new JsonObject { ["limit"] = 50 };
            if (cursor is not null) page["cursor"] = cursor;

            var list = (await PostAsync(AuthorDocumentsQuery, new JsonObject
                {
                    ["input"] = new JsonObject { ["type"] = "builds", ["authorId"] = authorId },
                    ["page"] = page
                }, cancellationToken))
                ?["data"]?["poe2"]?["documents"]?["userGeneratedDocuments"];

            if (list?["documents"] is JsonArray docs)
                foreach (var doc in docs)
                    if (string.Equals(doc?["slugifiedName"]?.GetValue<string>(), slug, StringComparison.OrdinalIgnoreCase))
                        return doc!["id"]?.GetValue<string>();

            if (list?["pageInfo"]?["hasMoreItems"]?.GetValue<bool>() != true) return null;
            cursor = list["pageInfo"]?["cursor"]?.GetValue<string>();
            if (cursor is null) return null;
        }
    }

    private async Task<JsonNode?> PostAsync(string query, JsonObject variables, CancellationToken cancellationToken)
    {
        using var response = await _http.PostAsJsonAsync(Endpoint, new { query, variables }, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Mobalytics API returned {(int)response.StatusCode} {response.ReasonPhrase}.");

        var node = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (node?["errors"] is JsonArray { Count: > 0 } errors)
            throw new InvalidOperationException($"Mobalytics API error: {errors[0]?["message"]}");
        return node;
    }

    [GeneratedRegex("[\\\\/:*?\"<>|]")]
    private static partial Regex InvalidFileChars();

    public void Dispose() => _http.Dispose();
}
