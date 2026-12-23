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

        public Uri? Find(string? baseType, string? uniqueName, bool magicName)
        {
            if (uniqueName is not null && Uniques.TryGetValue(uniqueName, out var variants))
            {
                var matching = variants.Where(variant => baseType is null ||
                    string.Equals(variant.BaseType, baseType, StringComparison.OrdinalIgnoreCase))
                    .Select(variant => variant.Url).Distinct().Take(2).ToArray();
                if (matching.Length == 1) return matching[0];
            }
            if (baseType is null) return null;
            if (Bases.TryGetValue(baseType, out var exact)) return exact;
            if (baseType.StartsWith("Runeforged ", StringComparison.OrdinalIgnoreCase))
            {
                var ordinary = Bases.GetValueOrDefault(baseType["Runeforged ".Length..]);
                if (ordinary != null) return ordinary;
            }
            if (magicName)
            {
                var padded = $" {baseType} ";
                var matches = Bases.Keys.Where(name => padded.Contains($" {name} ", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(name => name.Length).Take(2).ToArray();
                if (matches.Length > 0 && (matches.Length == 1 || matches[0].Length != matches[1].Length))
                    return Bases[matches[0]];
            }
            return null;
        }
    }

    public async Task<ImageSource?> GetAsync(string? baseType, string? uniqueName, CancellationToken cancellationToken, bool magicName = false)
    {
        var url = await GetUrlAsync(baseType, uniqueName, cancellationToken, magicName);
        return url is null ? null : await GetImageAsync(url, cancellationToken);
    }

    internal Task<ImageSource?> GetListingImageAsync(string? icon, CancellationToken token)
    {
        if (icon?.StartsWith("/gen/image/",StringComparison.Ordinal) == true ||
            icon?.StartsWith("/image/Art/",StringComparison.Ordinal) == true) icon = "https://web.poecdn.com" + icon;
        return Uri.TryCreate(icon, UriKind.Absolute, out var url) && IsGameIcon(url)
            ? GetImageAsync(url, token) : Task.FromResult<ImageSource?>(null);
    }

    private async Task<ImageSource?> GetImageAsync(Uri url, CancellationToken cancellationToken)
    {
        if (!_images.TryGetValue(url, out var image))
        {
            if (_images.Count >= 128) _images.Clear();
            image = LoadImageAsync(url);
            _images.Add(url, image);
        }
        return await image.WaitAsync(cancellationToken);
    }

    internal async Task<Uri?> GetUrlAsync(string? baseType, string? uniqueName, CancellationToken cancellationToken, bool magicName = false)
    {
        if (baseType is null && uniqueName is null) return null;
        if (_catalog is null || (_catalog.IsCompletedSuccessfully && _catalog.Result is null &&
                                 DateTimeOffset.UtcNow >= _retryCatalogAfter))
        {
            _retryCatalogAfter = DateTimeOffset.UtcNow.AddMinutes(2);
            _catalog = LoadCatalogAsync();
        }

        var catalog = await _catalog.WaitAsync(cancellationToken);
        return catalog?.Find(baseType, uniqueName, magicName);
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

    internal static bool IsGameIcon(Uri url) =>
        url.Scheme == Uri.UriSchemeHttps && url.Host == "web.poecdn.com" && url.IsDefaultPort &&
        url.UserInfo.Length == 0 && (url.AbsolutePath.StartsWith("/gen/image/", StringComparison.Ordinal) ||
            url.AbsolutePath.StartsWith("/image/Art/", StringComparison.Ordinal)) &&
        url.AbsolutePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

    internal async Task<ImageSource?> TabletAsync(string name, bool online)
    {
        // Only catalog base names reach this cache. Offline fixtures never contact the CDN.
        var root = online ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Poe2BuildSync","IconCache") : AppContext.BaseDirectory;
        var path = Path.Combine(root,Path.GetFileName(name));
        var large = path + ".webp";
        var small = path + ".png";
        if (await CachedTablet(large) is {} original) return original;
        var fallback = await CachedTablet(small);
        if (!online) return fallback;
        var url = await GetUrlAsync(name,null,CancellationToken.None);
        if (url == null) return fallback;
        // The game's generated inventory thumbnails are only 47 px. PoE2DB exposes
        // the 108 px artwork under the same asset name. Never reuse a thumbnail as HD.
        var stem = Path.GetFileNameWithoutExtension(url.AbsolutePath);
        if (stem.StartsWith("PrecursorTablet",StringComparison.Ordinal) && stem.All(char.IsAsciiLetter))
        {
            var source = new Uri($"https://cdn.poe2db.tw/image/Art/2DItems/Currency/PrecursorTablets/{stem}.webp");
            if (await LoadImageAsync(source,large) is {} full) return full;
        }
        return fallback ?? await LoadImageAsync(url,small);
    }

    private static async Task<ImageSource?> CachedTablet(string path)
    {
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length <= 512*1024)
                return Decode(await File.ReadAllBytesAsync(path),native:true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or NotSupportedException) { }
        return null;
    }

    private static async Task<ImageSource?> LoadImageAsync(Uri url,string? cache=null)
    {
        try
        {
            using var response = await Http.GetAsync(url);
            var mime = cache?.EndsWith(".webp",StringComparison.Ordinal)==true ? "image/webp" : "image/png";
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != mime)
                return null;
            var bytes = await response.Content.ReadAsByteArrayAsync();
            if (bytes.Length == 0 || bytes.Length > 512 * 1024) return null;
            var image = Decode(bytes,native:cache!=null);
            if (cache != null)
            {
                try { await File.WriteAllBytesAsync(cache,bytes); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            return image;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
            or FormatException or NotSupportedException)
        {
            return null;
        }
    }

    private static BitmapImage Decode(byte[] bytes,bool native=false)
    {
            using var stream = new MemoryStream(bytes, writable: false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            if (!native) bitmap.DecodePixelWidth = 144;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
    }
}
