using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Poe2BuildSync.Crafting;

namespace Poe2BuildSync.Trading;

internal static class FlipFeed
{
    private static readonly string[] Categories=["Currency","Runes","Fragments","Abyss","UncutGems",
        "LineageSupportGems","Essences","SoulCores","Idols","Ritual","Expedition","Delirium","Breach","Verisium","Forgemarks"];
    private static readonly HttpClient Ninja=new(new HttpClientHandler {AutomaticDecompression=DecompressionMethods.All})
        {Timeout=TimeSpan.FromSeconds(9),MaxResponseContentBufferSize=4*1024*1024};
    private sealed record Cached(DateTimeOffset Until,DateTimeOffset At,string? Tag,NinjaPrice[] Prices);
    private static readonly Dictionary<(string League,string Category),Cached> Cache=[];
    private static readonly SemaphoreSlim Gate=new(1);
    private static readonly Dictionary<long,ExchangeHour> Hours=[];
    private static DateTimeOffset _gggRetry,_ninjaRetry;

    internal static async Task<FlipMarket> Load(string league,CancellationToken token)
    {
        await Gate.WaitAsync(token);
        try
        {
            var hour=ExchangeHour.LastHour;
            List<string> alerts=[];
            // Use only adjacent, confirmed hourly buckets for the same league.
            // The newer bucket becomes the comparison hour on the next refresh.
            foreach(var stale in Hours.Keys.Where(h=>h!=hour && h!=hour-3600).ToArray()) Hours.Remove(stale);
            foreach(var h in new[]{hour,hour-3600})
            {
                if (DateTimeOffset.UtcNow<_gggRetry) break;
                if (Hours.ContainsKey(h)) continue;
                try
                {
                    var bytes=await ExchangeHour.DownloadHour(h,token);
                    Hours[h]=ExchangeHour.Parse(bytes,h,ExchangeItems.Names,allPairs:true);
                }
                catch(ExchangeDelay e) { _gggRetry=e.Retry; break; }
                catch(Exception e) when (Unavailable(e,token)) { _gggRetry=DateTimeOffset.UtcNow.AddMinutes(1); break; }
            }
            var pairs=Hours.GetValueOrDefault(hour)?.Markets.GetValueOrDefault(league);
            var previous=Hours.GetValueOrDefault(hour-3600)?.Markets.GetValueOrDefault(league);
            if (pairs==null) alerts.Add("No GGG history for this league and hour.");
            else if (previous==null) alerts.Add("Previous GGG hour unavailable.");
            List<NinjaPrice> prices=[];
            DateTimeOffset? at=null;
            int missing=0;
            foreach(string category in Categories)
            {
                token.ThrowIfCancellationRequested();
                Cache.TryGetValue((league,category),out var cached);
                if (DateTimeOffset.UtcNow>=_ninjaRetry && (cached==null || cached.Until<=DateTimeOffset.UtcNow))
                {
                    try
                    {
                        var result=await Fetch(league,category,cached,token);
                        Cache[(league,category)]=cached=result;
                        await Task.Delay(150,token);
                    }
                    catch(ExchangeDelay e) { _ninjaRetry=e.Retry; }
                    catch(HttpRequestException e) when(e.StatusCode==HttpStatusCode.NotFound && category!="Currency") {}
                    catch(Exception e) when(Unavailable(e,token)) { _ninjaRetry=DateTimeOffset.UtcNow.AddMinutes(1); }
                }
                if (cached==null || cached.Until<=DateTimeOffset.UtcNow) { missing++;continue; }
                prices.AddRange(cached.Prices);
                if (at==null || cached.At<at) at=cached.At;
            }
            if (missing>0) alerts.Add(missing==Categories.Length ? "poe.ninja unavailable." : $"poe.ninja missing {missing} categories.");
            if (_gggRetry>DateTimeOffset.UtcNow || _ninjaRetry>DateTimeOffset.UtcNow)
                alerts.Add($"Retry after {(_gggRetry>_ninjaRetry ? _gggRetry:_ninjaRetry):HH:mm:ss} UTC.");
            return new(pairs==null ? null : hour,pairs?.ToArray()??[],[..prices],at,string.Join(" ",alerts),previous?.ToArray());
        }
        finally { Gate.Release(); }
    }

    private static bool Unavailable(Exception e,CancellationToken token) => !token.IsCancellationRequested &&
        e is HttpRequestException or JsonException or IOException or InvalidOperationException or
            InvalidDataException or KeyNotFoundException or FormatException or OperationCanceledException;

    private static async Task<Cached> Fetch(string league,string category,Cached? old,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,
            $"https://poe.ninja/poe2/api/economy/exchange/current/overview?league={Uri.EscapeDataString(league)}&type={category}");
        var version=typeof(FlipFeed).Assembly.GetName().Version!.ToString(3);
        request.Headers.UserAgent.ParseAdd($"Waymark/{version} (contact: https://github.com/BelvedereHenrique/Poe2BuildSync/issues)");
        if (old?.Tag!=null) request.Headers.IfNoneMatch.ParseAdd(old.Tag);
        using var response=await Ninja.SendAsync(request,token);
        var now=DateTimeOffset.UtcNow;
        if (response.StatusCode==HttpStatusCode.TooManyRequests)
            throw new ExchangeDelay(response.Headers.RetryAfter?.Date ?? now.Add(
                response.Headers.RetryAfter?.Delta??TimeSpan.FromMinutes(5)));
        var until=now+(response.Headers.CacheControl?.MaxAge??TimeSpan.FromMinutes(10));
        if (old!=null && response.StatusCode==HttpStatusCode.NotModified) return old with {Until=until,At=now};
        response.EnsureSuccessStatusCode();
        return new(until,now,response.Headers.ETag?.ToString(),NinjaPrice.Read(await response.Content.ReadAsByteArrayAsync(token)));
    }
}
