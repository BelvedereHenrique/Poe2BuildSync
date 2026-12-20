using System.Net.Http;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Poe2BuildSync.Services;

internal sealed class ItemIconService
{
    // Exiled Exchange 2's MIT-licensed English item index. The index contains URLs, not artwork.
    private const string CatalogUrl = "https://raw.githubusercontent.com/Kvan7/Exiled-Exchange-2/a025aebee21c7cda8076186806df482bba791204/renderer/public/data/en/items.ndjson";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(8),
        MaxResponseContentBufferSize = 4 * 1024 * 1024
    };

    private readonly Dictionary<Uri, Task<ImageSource?>> _images = [];
    private Task<Catalog?>? _catalog;
    private DateTimeOffset _retryCatalogAfter;

    private sealed record UniqueIcon(string? BaseType, Uri Url);

    private sealed class Catalog
    {
        public Dictionary<string, Uri> Bases { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<UniqueIcon>> Uniques { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Uri? Find(string? baseType, string? uniqueName)
        {
            if (uniqueName is not null && Uniques.TryGetValue(uniqueName, out var variants))
            {
                var matching = variants.Where(variant => baseType is null ||
                    string.Equals(variant.BaseType, baseType, StringComparison.OrdinalIgnoreCase))
                    .Select(variant => variant.Url).Distinct().Take(2).ToArray();
                if (matching.Length == 1) return matching[0];
            }
            return baseType is not null ? Bases.GetValueOrDefault(baseType) : null;
        }
    }

    public async Task<ImageSource?> GetAsync(string? baseType, string? uniqueName, CancellationToken cancellationToken)
    {
        var url = await GetUrlAsync(baseType, uniqueName, cancellationToken);
        if (url is null) return null;
        if (!_images.TryGetValue(url, out var image))
        {
            if (_images.Count >= 128) _images.Clear();
            image = LoadImageAsync(url);
            _images.Add(url, image);
        }
        return await image.WaitAsync(cancellationToken);
    }

    internal async Task<Uri?> GetUrlAsync(string? baseType, string? uniqueName, CancellationToken cancellationToken)
    {
        if (baseType is null && uniqueName is null) return null;
        if (_catalog is null || (_catalog.IsCompletedSuccessfully && _catalog.Result is null &&
                                 DateTimeOffset.UtcNow >= _retryCatalogAfter))
        {
            _retryCatalogAfter = DateTimeOffset.UtcNow.AddMinutes(2);
            _catalog = LoadCatalogAsync();
        }

        var catalog = await _catalog.WaitAsync(cancellationToken);
        return catalog?.Find(baseType, uniqueName);
    }

    private static async Task<Catalog?> LoadCatalogAsync()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Poe2BuildSync", "IconCache");
        var path = Path.Combine(directory, "items-a025aeb.ndjson");
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length <= Http.MaxResponseContentBufferSize)
            {
                var cached = ParseCatalog(await File.ReadAllTextAsync(path));
                if (cached is not null) return cached;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The overlay can still use the online catalog during this session.
        }

        try
        {
            var text = await Http.GetStringAsync(CatalogUrl);
            var catalog = ParseCatalog(text);
            if (catalog is null) return null;
            try
            {
                Directory.CreateDirectory(directory);
                await File.WriteAllTextAsync(path, text);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Keep using the in-memory copy if the cache cannot be written.
            }
            return catalog;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return null;
        }
    }

    private static Catalog? ParseCatalog(string text)
    {
        var catalog = new Catalog();
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                using var document = JsonDocument.Parse(line);
                var entry = document.RootElement;
                var name = ReadString(entry, "name");
                if (string.IsNullOrWhiteSpace(name) ||
                    !Uri.TryCreate(ReadString(entry, "icon"), UriKind.Absolute, out var url) ||
                    !IsGameIcon(url)) continue;

                switch (ReadString(entry, "namespace"))
                {
                    case "ITEM":
                        catalog.Bases.TryAdd(name, url);
                        break;
                    case "UNIQUE":
                        if (!catalog.Uniques.TryGetValue(name, out var variants))
                            catalog.Uniques[name] = variants = [];
                        var baseType = entry.TryGetProperty("unique", out var unique) ? ReadString(unique, "base") : null;
                        variants.Add(new UniqueIcon(baseType, url));
                        break;
                }
            }
            catch (JsonException)
            {
                // Individual malformed records should not affect the rest of the catalog.
            }
        }
        return catalog.Bases.Count > 0 ? catalog : null;
    }

    private static string? ReadString(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) &&
        field.ValueKind == JsonValueKind.String ? field.GetString() : null;

    private static bool IsGameIcon(Uri url) =>
        url.Scheme == Uri.UriSchemeHttps && url.Host == "web.poecdn.com" && url.IsDefaultPort &&
        url.UserInfo.Length == 0 && url.AbsolutePath.StartsWith("/gen/image/", StringComparison.Ordinal) &&
        url.AbsolutePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

    private static async Task<ImageSource?> LoadImageAsync(Uri url)
    {
        try
        {
            using var response = await Http.GetAsync(url);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != "image/png")
                return null;
            var bytes = await response.Content.ReadAsByteArrayAsync();
            if (bytes.Length == 0 || bytes.Length > 512 * 1024) return null;
            using var stream = new MemoryStream(bytes, writable: false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 144;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
            or FormatException or NotSupportedException)
        {
            return null;
        }
    }
}
