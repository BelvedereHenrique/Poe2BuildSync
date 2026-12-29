using System.ComponentModel;
using System.Windows.Media;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;

namespace Poe2BuildSync;

internal sealed class PriceListingCard(MarketListing listing) : INotifyPropertyChanged
{
    private static readonly ItemIconService Icons = new();
    public string Name => string.IsNullOrWhiteSpace(listing.Name) ? listing.Base : listing.Name;
    public string? Subtitle => Name == listing.Base ? null : listing.Base;
    public string Treatment => BannerTreatment(listing);
    public string RarityTreatment => RarityOf(listing);
    public string Price => $"{listing.Amount:0.##}";
    public string Currency => listing.CurrencyName;
    internal static string Unit(string currency) => currency switch
    {
        "exalted"=>"Ex", "divine"=>"Div", "chaos"=>"Chaos", _=>TradeMarket.CurrencyName(currency)
    };
    public string Ask => $"{Price} {Unit(listing.Currency)}";
    public string SocketSummary => string.Join("\n",listing.Details.Sockets
        .GroupBy(s=>s.Name ?? (s.Occupied?"Augment":"Empty socket"))
        .Select(g=>g.Count()==1?g.Key:$"{g.Count()} × {g.Key}"));

    internal static string Summarize(MarketListing[] listings)
    {
        if (listings.Length==0) return "";
        var currency=listings[0].Currency;
        if (listings.Any(l=>l.Currency!=currency)) return "Mixed currencies · See individual asking prices";
        var amounts=listings.Select(l=>l.Amount).Order().ToArray();
        int mid=amounts.Length/2;
        decimal median=amounts.Length%2==1 ? amounts[mid] : amounts[mid-1]+(amounts[mid]-amounts[mid-1])/2;
        return $"Lowest ask  {amounts[0]} {Unit(currency)}     ·     Median ask  {median} {Unit(currency)}";
    }
    public string? Seller => listing.Seller;
    public string? ListingAge => FormatAge(listing.Indexed, DateTimeOffset.UtcNow);
    public string? IndexedTooltip => listing.Indexed == default ? null : $"Indexed by trade {listing.Indexed.ToLocalTime():g}";

    internal static string? FormatAge(DateTimeOffset indexed, DateTimeOffset now)
    {
        if (indexed == default) return null;
        var elapsed = now - indexed;
        if (elapsed.TotalMinutes < 1) return "<1 min";
        if (elapsed.TotalHours < 1) return $"{elapsed.Minutes} min";
        if (elapsed.TotalDays < 1) return $"{elapsed.Hours}h";
        return $"{elapsed.Days}d";
    }

    internal void RefreshAge() => PropertyChanged?.Invoke(this, new(nameof(ListingAge)));
    public string? ItemLevel => listing.Level > 0 ? $"Item level {listing.Level}" : null;
    public string[] Properties => listing.Details.Properties;
    public string Requirements => string.Join("  ·  ", listing.Details.Requirements);
    public string States => string.Join("  ·  ", listing.Details.States);
    private static bool IsImplicit(TradeModifier mod) => mod.Source is "Implicit" or "Enchant";
    public TradeModifier[] Implicits { get; } = listing.Details.Modifiers.Where(IsImplicit).ToArray();
    public TradeModifier[] SocketEffects { get; } = listing.Details.Modifiers.Where(mod=>mod.IsSocketEffect).ToArray();
    public TradeModifier[] Modifiers { get; } = listing.Details.Modifiers.Where(mod=>!mod.IsSocketEffect && !IsImplicit(mod))
        .OrderBy(mod=>mod.Side switch { "Prefix" => 1, "Suffix" => 2, _ => 3 }).ToArray();
    public bool DivideAugments => Implicits.Length>0 && SocketEffects.Length>0;
    public bool DivideAffixes => (Implicits.Length>0 || SocketEffects.Length>0) && Modifiers.Length>0;
    public SocketArtwork[] Sockets { get; } = listing.Details.Sockets.Select(socket=>new SocketArtwork(socket)).ToArray();
    public ImageSource? ItemImage { get; private set; }
    public ImageSource? CurrencyImage { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;

    internal static string BannerTreatment(MarketListing listing)
    {
        if (IsRuneforged(listing.BaseType) || IsRuneforged(listing.Base)) return "Runeforged";
        return RarityOf(listing);
        static bool IsRuneforged(string? name) => name?.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Contains("Runeforged",StringComparer.OrdinalIgnoreCase) == true;
    }

    private static string RarityOf(MarketListing listing) =>
        listing.Rarity?.ToLowerInvariant() switch
        {
            "magic" => "Magic", "rare" => "Rare", "unique" or "uniquefoil" => "Unique",
            _ => listing.FrameType switch { 1 => "Magic", 2 => "Rare", 3 or 9 => "Unique", _ => "Normal" }
        };

    internal Task LoadAsync(CancellationToken token) =>
        Task.WhenAll(Sockets.Select(socket=>socket.LoadAsync(token)).Append(LoadItemAsync(token)).Append(LoadCurrencyAsync(token)));

    private async Task LoadItemAsync(CancellationToken token)
    {
        ItemImage = await Icons.GetListingImageAsync(listing.Icon,token) ??
            await Icons.GetAsync(listing.BaseType ?? listing.Base,RarityTreatment == "Unique" ? listing.Name : null,token,
                magicName: RarityTreatment == "Magic");
        PropertyChanged?.Invoke(this,new(nameof(ItemImage)));
    }

    private async Task LoadCurrencyAsync(CancellationToken token)
    {
        CurrencyImage = await Icons.GetAsync(Currency,null,token,fullSize:false);
        PropertyChanged?.Invoke(this,new(nameof(CurrencyImage)));
    }

    internal sealed class SocketArtwork(TradeSocket socket) : INotifyPropertyChanged
    {
        public bool Occupied => socket.Occupied;
        public string Label => socket.Name is { } name ? $"Socket {socket.Index + 1} · {name}" :
            $"Socket {socket.Index + 1} · {(Occupied ? "Socketed augment" : "Empty")}";
        public ImageSource? Image { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;

        internal async Task LoadAsync(CancellationToken token)
        {
            Image = await Icons.GetListingImageAsync(socket.Icon,token,fullSize:false) ??
                await Icons.GetAsync(socket.Name,null,token,fullSize:false);
            PropertyChanged?.Invoke(this,new(nameof(Image)));
        }
    }
}
