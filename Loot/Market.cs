using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using Poe2BuildSync.Crafting;

namespace Poe2BuildSync.Loot;

internal sealed record Slot(int X,int Y,int Size,string Name,string Variant);
internal sealed record LootPack(Dictionary<string,Slot[]> Tabs,Dictionary<string,string> Market)
{
    internal static readonly LootPack Data=Read();
    internal static readonly string[] Names=Data.Market.Values.Distinct().Order().ToArray();
    private static LootPack Read()
    {
        using var stream=typeof(LootPack).Assembly.GetManifestResourceStream("Poe2BuildSync.Loot.Slots.json");
        return JsonSerializer.Deserialize<LootPack>(stream!)!;
    }
}

internal sealed record PriceBook(ExchangeHour? Snapshot,string League,string Unit,string Issue="")
{
    internal bool Fresh=>Snapshot?.Current==true && Snapshot.Markets.ContainsKey(League);
    internal string Currency=>Unit switch {"Divine Orb"=>"Div","Chaos Orb"=>"Chaos",_=>"Ex"};
    internal string Source=>Snapshot==null ? "No prices" : $"{(Fresh?"":"Stale · ")}GGG Exchange · {Snapshot.Stamp}";
    internal decimal? Price(string? name)
    {
        if (name==null || Snapshot==null || !Snapshot.Markets.ContainsKey(League)) return null;
        return Snapshot.Rate(League,name,Unit,out _);
    }
    internal static string Short(decimal? value)=>value switch
    {
        null=>"—", <0.001m=>"<.001", >=1000000m=>(value.Value/1000000).ToString("0.#",CultureInfo.InvariantCulture)+"m",
        >=1000m=>(value.Value/1000).ToString("0.#",CultureInfo.InvariantCulture)+"k",
        _=>value.Value.ToString(value>=100?"0":value>=1?"0.##":"0.###",CultureInfo.InvariantCulture)
    };
}

// One all-league snapshot, independent of the smaller set of crafting materials.
internal static class LootMarket
{
    private static readonly SemaphoreSlim Gate=new(1,1);
    private static ExchangeHour? _cache;
    private static DateTimeOffset _retry;
    private static string _reason="";
    internal static string Resolve(ExchangeHour hour,string requested)
    {
        if (requested!="") return requested;
        var seasonal=TradeMarket.SeasonCandidates(hour.Markets.Keys);
        return seasonal.Length==1 ? seasonal[0] : "";
    }
    internal static async Task<PriceBook> Load(string requested,string unit,CancellationToken cancel)
    {
        await Gate.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            if (_cache==null)
            {
                try { _cache=LootFiles.Read<ExchangeHour>("prices"); }
                catch (Exception ex) when (LootFiles.Invalid(ex)) { _cache=null; }
                if (_cache!=null && (_cache.Markets==null || _cache.Markets.Values.Any(p=>p==null ||
                    p.Any(pair=>pair==null || pair.UnitsA<0 || pair.UnitsB<0)) || _cache.Hour<0 ||
                    _cache.Hour>ExchangeHour.LastHour || _cache.Hour%3600!=0)) _cache=null;
            }
            if (_cache?.Current!=true && DateTimeOffset.UtcNow>=_retry)
            {
                try
                {
                    var hour=await ExchangeHour.Download(LootPack.Data.Market,cancel).ConfigureAwait(false);
                    if (!hour.Current || !hour.Markets.Values.Any(p=>p.Count>0)) throw new InvalidDataException();
                    _cache=hour;
                    _reason="";
                    try { LootFiles.Save("prices",hour); }
                    catch (Exception ex) when (LootFiles.Invalid(ex)) { _reason="Prices available for this session only."; }
                }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
                catch (Exception ex) when (LootFiles.Invalid(ex) || ex is HttpRequestException or OperationCanceledException
                    or KeyNotFoundException or FormatException or InvalidOperationException)
                {
                    _retry=ex is ExchangeDelay limit ? limit.Retry : DateTimeOffset.UtcNow.AddMinutes(1);
                    _reason=$"Exchange unavailable. Retry after {_retry.ToLocalTime():HH:mm:ss}.";
                }
            }
            var league=_cache==null ? requested : Resolve(_cache,requested);
            if (_cache!=null && league=="")
                return new(null,league,unit,"Couldn’t identify the current league. Choose one in Settings → Trade and crafting.");
            if (_cache!=null && !_cache.Markets.ContainsKey(league))
                return new(null,league,unit,"No prices for this league. Check the league in Settings.");
            return new(_cache,league,unit,_reason);
        }
        finally { Gate.Release(); }
    }
}

internal static class LootFiles
{
    private static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Poe2BuildSync","Loot");
    internal static bool Invalid(Exception ex)=>ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException;
    // Keep diagnostics local and small. Never include screenshot data, recognized
    // text, player names or corrections.
    internal static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var file=new FileInfo(Path.Combine(Folder,"activity.log"));
            if(file.Exists && file.Length>128*1024) File.Move(file.FullName,file.FullName+".1",true);
            File.AppendAllText(file.FullName,$"{DateTimeOffset.UtcNow:O} {message}\n");
        }
        catch(Exception ex) when(Invalid(ex)) {}
    }
    internal static T? Read<T>(string key) where T:class
    {
        var path=Path.Combine(Folder,key+".json");
        return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : null;
    }
    internal static void Save<T>(string key,T value)
    {
        Directory.CreateDirectory(Folder);
        var path=Path.Combine(Folder,key+".json");
        File.WriteAllText(path+".tmp",JsonSerializer.Serialize(value));
        File.Move(path+".tmp",path,true);
    }
}
