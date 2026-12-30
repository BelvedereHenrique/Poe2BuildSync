using System.Text.Json;
using System.IO;
using Microsoft.Data.Sqlite;

namespace Poe2BuildSync.Trading;

internal sealed record TradeScope(Guid Profile,string League,string Realm="PC")
{
    internal string Key => $"{Profile:N}|{Realm}|{League}";
}
// Persisted as integers. Append new kinds only.
internal enum EntryKind { Start, Change, Seen, Stop, Relist, Received, Spent, Sale, Purchase, Exchange }
internal enum FlowStatus { Confirmed, Pending, Canceled, Corrected }
internal sealed record TradeEntry(Guid Id,int Revision,EntryKind Kind,DateTimeOffset At,Ask Price,
    string Name="",string Base="",string Fingerprint="",Guid? Previous=null,FlowStatus Status=FlowStatus.Confirmed,
    DateTimeOffset? Listed=null,string Zone="",string Evidence="",Ask? Paid=null,string? Receipt=null)
{
    internal bool Movement=>Kind is EntryKind.Received or EntryKind.Spent or EntryKind.Sale or EntryKind.Purchase or EntryKind.Exchange;
    internal bool InListings=>!Movement || Kind==EntryKind.Sale;
    internal long Sequence {get;init;}
    internal decimal Signed=>Kind is EntryKind.Spent or EntryKind.Purchase ? -Price.Amount : Price.Amount;
    internal decimal AmountIn(string unit)=>Price.Unit==unit ? Signed : Paid?.Unit==unit ? -Paid.Amount : 0;
    internal string TradeLabel=>Paid==null ? Price.Label : $"{Paid.Label} → {Price.Label}";
    internal static IEnumerable<TradeEntry> LatestMovements(IEnumerable<TradeEntry> history)=>
        history.Where(e=>e.Movement).GroupBy(e=>e.Id)
            .Select(g=>g.MaxBy(e=>e.Revision)! with { Sequence=g.Min(e=>e.Sequence) });
    internal string Code=>Id.ToString("N")[..6].ToUpperInvariant();
}

internal sealed record Listing(TradeEntry[] Events)
{
    internal TradeEntry First=>Events[0];
    internal TradeEntry Last=>Events[^1];
    internal bool Active=>Last.Kind is not (EntryKind.Stop or EntryKind.Sale);
    internal DateTimeOffset Started=>First.Listed ?? First.At;
    internal TradeEntry Sold(Ask actual,DateTimeOffset now)=>Next(actual,now) with
        { Kind=EntryKind.Sale,Zone=TimeZoneInfo.Local.Id };
    internal DateTimeOffset Since=>Events.Last(e=>e.Kind is EntryKind.Start or EntryKind.Relist or EntryKind.Change).At;
    internal TradeEntry Next(Ask price,DateTimeOffset now,bool close=false) =>
        Last with {Revision=Last.Revision+1,Kind=close ? EntryKind.Stop : price==Last.Price ? EntryKind.Seen : EntryKind.Change,
            At=now,Price=price,Evidence=""};
    internal TradeEntry Relist(Ask price,DateTimeOffset now) =>
        Last with {Id=Guid.NewGuid(),Previous=Last.Id,Revision=1,Kind=EntryKind.Relist,At=now,Listed=null,Price=price,Evidence=""};
    internal static string Age(DateTimeOffset since,DateTimeOffset now)
    {
        var elapsed=now-since;
        if (elapsed<TimeSpan.Zero) return "Check clock";
        if (elapsed.TotalDays>=1) return $"{elapsed.Days}d {elapsed.Hours}h";
        if (elapsed.TotalHours>=1) return $"{elapsed.Hours}h {elapsed.Minutes}m";
        return elapsed.TotalMinutes>=1 ? $"{elapsed.Minutes} min" : "<1 min";
    }
}

internal sealed record Candle(DateOnly Start,decimal Open,decimal High,decimal Low,decimal Close,TradeEntry[] Entries)
{
    internal static Candle[] Build(IEnumerable<TradeEntry> history,string currency,TimeZoneInfo zone,
        DateOnly start,int count,int days,bool hourly=false)
    {
        // A later confirmation keeps the original movement's order among equal timestamps.
        // A single order carries both legs. Confirmation or reversal always affects both.
        var entries=TradeEntry.LatestMovements(history).Where(e=>e.AmountIn(currency)!=0)
            .Select(e=>(Local:TimeZoneInfo.ConvertTime(e.At,zone),Entry:e))
            .Select(x=>(Offset:DateOnly.FromDateTime(x.Local.DateTime).DayNumber-start.DayNumber,x.Local.Hour,x.Entry))
            .Where(x=>hourly ? x.Offset==0 : x.Offset>=0).ToLookup(x=>hourly ? x.Hour : x.Offset/days,x=>x.Entry);
        var result=new List<Candle>();
        decimal balance=0;
        for (int i=0;i<count;i++)
        {
            decimal open=balance,high=balance,low=balance;
            var group=entries[i].OrderBy(e=>e.At).ThenBy(e=>e.Sequence).ToArray();
            foreach (var e in group.Where(e=>e.Status==FlowStatus.Confirmed))
            {
                balance+=e.AmountIn(currency);
                high=Math.Max(high,balance);
                low=Math.Min(low,balance);
            }
            result.Add(new(hourly ? start : start.AddDays(i*days),open,high,low,balance,group));
        }
        return result.ToArray();
    }
}

// Append-only streams. The unique (scope, stream, revision) key rejects stale editor submissions.
internal sealed class TradeLedger(string path)
{
    internal static readonly TradeLedger Local=new(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"Poe2BuildSync","WaymarkTools.db"));
    private SqliteConnection Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var db=new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource=path,ForeignKeys=true,Pooling=false,DefaultTimeout=1 }.ToString());
        try
        {
            db.Open();
            using var cmd=db.CreateCommand();
            cmd.CommandText="PRAGMA user_version";
            long version=(long)cmd.ExecuteScalar()!;
            if (version>1) throw new InvalidDataException("This history requires a newer Waymark version.");
            if (version==0)
            {
                cmd.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table'";
                if ((long)cmd.ExecuteScalar()!>0) throw new InvalidDataException("Unrecognized trading database.");
                using var tx=db.BeginTransaction();
                cmd.Transaction=tx;
                cmd.CommandText="""
                    CREATE TABLE TradeEvents (
                        seq INTEGER PRIMARY KEY AUTOINCREMENT, scope TEXT NOT NULL, stream TEXT NOT NULL,
                        rev INTEGER NOT NULL, op TEXT NOT NULL UNIQUE, utc INTEGER NOT NULL, payload TEXT NOT NULL,
                        relistedFrom TEXT, UNIQUE(scope,stream,rev), UNIQUE(scope,relistedFrom));
                    CREATE INDEX TradeScopeOrder ON TradeEvents(scope,seq);
                    PRAGMA user_version=1;
                    """;
                cmd.ExecuteNonQuery();
                tx.Commit();
            }
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    internal TradeEntry[] Read(TradeScope scope)
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT seq,payload FROM TradeEvents WHERE scope=$scope ORDER BY seq";
        cmd.Parameters.AddWithValue("$scope",scope.Key);
        using var reader=cmd.ExecuteReader();
        var entries=new List<TradeEntry>();
        while (reader.Read())
        {
            var row=JsonSerializer.Deserialize<TradeEntry>(reader.GetString(1)) ?? throw new InvalidDataException();
            if (row.Price==null || !row.Price.Valid || !ValidDetails(row)) throw new InvalidDataException();
            entries.Add(row with {Sequence=reader.GetInt64(0)});
        }
        return entries.ToArray();
    }

    private static bool ValidDetails(TradeEntry e)
    {
        if (e.Kind==EntryKind.Exchange)
            return e.Paid is {Valid:true,Lot:1} paid && e.Price.Lot==1 && paid.Unit!=e.Price.Unit &&
                decimal.Truncate(paid.Amount)==paid.Amount && decimal.Truncate(e.Price.Amount)==e.Price.Amount &&
                e.Receipt is null or { Length:<=1000000 };
        return e.Paid==null && e.Receipt==null && (e.Kind is EntryKind.Received or EntryKind.Spent ||
            !string.IsNullOrWhiteSpace(e.Name));
    }

    internal bool Append(TradeScope scope,TradeEntry entry,Guid operation)
    {
        if (scope.Profile==Guid.Empty || string.IsNullOrWhiteSpace(scope.League) || entry.Id==Guid.Empty ||
            operation==Guid.Empty || !entry.Price.Valid || entry.Listed>entry.At || entry.Revision<1 ||
            !ValidDetails(entry)) throw new ArgumentException("Invalid entry.");
        using var db=Open();
        using var tx=db.BeginTransaction();
        using var cmd=db.CreateCommand();
        cmd.Transaction=tx;
        cmd.Parameters.AddWithValue("$op",operation.ToString());
        cmd.CommandText="SELECT 1 FROM TradeEvents WHERE op=$op";
        if (cmd.ExecuteScalar()!=null) return false;
        TradeEntry? Latest(Guid id)
        {
            cmd.Parameters.Clear();
            cmd.Parameters.AddWithValue("$scope",scope.Key);
            cmd.Parameters.AddWithValue("$id",id.ToString());
            cmd.CommandText="SELECT payload FROM TradeEvents WHERE scope=$scope AND stream=$id ORDER BY rev DESC LIMIT 1";
            return cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<TradeEntry>(json) : null;
        }
        var prior=Latest(entry.Id);
        bool valid;
        if (prior==null)
        {
            valid=entry.Revision==1 && (entry.Kind==EntryKind.Start && entry.Previous==null ||
                entry.Movement && entry.Kind!=EntryKind.Sale && entry.Status is FlowStatus.Confirmed or FlowStatus.Pending ||
                entry.Kind==EntryKind.Relist && entry.Previous is Guid parent &&
                Latest(parent) is {Kind:EntryKind.Stop} stopped && stopped.Fingerprint==entry.Fingerprint);
            if (valid && entry.Kind==EntryKind.Relist)
            {
                cmd.CommandText="SELECT 1 FROM TradeEvents WHERE scope=$scope AND relistedFrom=$id LIMIT 1";
                valid=cmd.ExecuteScalar()==null;
            }
        }
        else if (prior.Movement)
        {
            valid=prior.Revision+1==entry.Revision &&
                (entry with {Status=prior.Status,Revision=prior.Revision,Sequence=0})==prior &&
                (prior.Status==FlowStatus.Confirmed && entry.Status==FlowStatus.Corrected ||
                 prior.Status==FlowStatus.Pending && entry.Status is FlowStatus.Confirmed or FlowStatus.Canceled);
        }
        else
        {
            valid=prior.Kind!=EntryKind.Stop && entry.Revision==prior.Revision+1 && entry.At>=prior.At &&
                entry.Name==prior.Name && entry.Fingerprint==prior.Fingerprint && entry.Previous==prior.Previous &&
                entry.Listed==prior.Listed && (entry.Kind==EntryKind.Change && entry.Price!=prior.Price ||
                entry.Kind is EntryKind.Seen or EntryKind.Stop && entry.Price==prior.Price ||
                entry.Kind==EntryKind.Sale && entry.Status==FlowStatus.Confirmed && entry.Price.Lot==prior.Price.Lot);
        }
        if (!valid) throw new InvalidOperationException("This record changed. Reopen it before saving.");
        cmd.CommandText="INSERT INTO TradeEvents(scope,stream,rev,op,utc,payload,relistedFrom) VALUES ($scope,$stream,$rev,$op,$utc,$entry,$parent)";
        cmd.Parameters.AddWithValue("$parent",entry.Kind==EntryKind.Relist ? entry.Previous!.Value.ToString() : DBNull.Value);
        cmd.Parameters.AddWithValue("$stream",entry.Id.ToString());
        cmd.Parameters.AddWithValue("$rev",entry.Revision);
        cmd.Parameters.AddWithValue("$op",operation.ToString());
        cmd.Parameters.AddWithValue("$utc",entry.At.ToUnixTimeMilliseconds());
        cmd.Parameters.AddWithValue("$entry",JsonSerializer.Serialize(entry with {At=entry.At.ToUniversalTime(),Sequence=0}));
        cmd.ExecuteNonQuery();
        tx.Commit();
        return true;
    }
}
