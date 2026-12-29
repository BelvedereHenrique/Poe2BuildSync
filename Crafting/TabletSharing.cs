using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace Poe2BuildSync.Crafting;

internal record TabletImport(string Digest,string Label);

// The exchange format is a read-only report, never a worker checkpoint. Only
// evidence shown in the report is shared. Sample IDs are local to the file.
internal static class TabletSharing
{
    private const int MaxBytes=32*1024*1024;
    private record Sample(string[] Lines,decimal Amount,string Currency,int? Quantity,DateTimeOffset Collected);
    private record Observation(TabletResult Row,int Attempts,bool Failed,bool Skipped=false);
    private record Report(int Format,string Context,string Base,string League,int Algorithm,
        DateTimeOffset Started,DateTimeOffset Ended,int SampleSize,TabletRates Rates,
        bool FullScan,bool Local,int Requests,int RateLimits,TabletValidation? Validation,
        Sample[] Samples,Observation[] Observations,Dictionary<string,int> Incidental,bool FinishedEarly=false,
        Dictionary<string,string[]>? CombinationSamples=null);

    internal static byte[] Encode(TabletRun run)
    {
        if (run.Status is not (TabletStatus.Completed or TabletStatus.Errors) || run.Ended is not {} ended)
            throw new InvalidOperationException("Wait for the report to finish before exporting.");
        var ids=new Dictionary<string,string>();
        var samples=new List<Sample>();
        string AddSample(string id)
        {
            if (ids.TryGetValue(id,out var mapped)) return mapped;
            var o=run.Offers[id];
            mapped=samples.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            samples.Add(new(o.Lines,o.Amount,o.Currency,o.Quantity,o.Collected));
            return ids[id]=mapped;
        }
        var rows=run.Searches.Values.OrderBy(s=>s.Key,StringComparer.Ordinal).Select(s=>
        {
            var row=run.Results[s.Key];
            var failed=s.Status==SearchStatus.Failed;
            return new Observation(row with { Sample=row.Sample.Select(AddSample).ToArray(),
                Reason=failed?"Search failed":row.Reason },s.Attempts,failed,s.Skipped);
        }).ToArray();
        var combinations=run.Results.Values.Where(r=>r.Size>2 && r.Sample.Length>0)
            .ToDictionary(r=>r.Key,r=>r.Sample.Select(AddSample).ToArray());
        var report=new Report(1,run.Plan.Context,run.Plan.Base,run.Plan.League,run.Algorithm,run.Started,ended,
            run.SampleSize,run.Rates,run.FullScan,run.Local,run.Requests,run.RateLimits,run.Validation,
            samples.ToArray(),rows,run.Results.Values.Where(r=>r.Size>2 && r.Incidental>0).ToDictionary(r=>r.Key,r=>r.Incidental),run.FinishedEarly,combinations);
        var data=JsonSerializer.SerializeToUtf8Bytes(report);
        if (data.Length>MaxBytes) throw new InvalidDataException("This report exceeds the 32 MB sharing limit.");
        return data;
    }

    internal static void Export(TabletRun run,string path)
    {
        var bytes=Encode(run);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllBytes(temp,bytes);
            File.Move(temp,path,overwrite:true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static byte[] Read(string path)
    {
        using var stream=File.OpenRead(path);
        if (stream.Length is <=0 or >MaxBytes) throw new InvalidDataException("Choose a Tablet report up to 32 MB.");
        var bytes=new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    internal static TabletRun Decode(byte[] data)
    {
        try
        {
            if (data.Length is <=0 or >MaxBytes) throw new InvalidDataException("Invalid report size.");
            var file=JsonSerializer.Deserialize<Report>(data);
            if (file is not { Format:1 } || file.Algorithm is <1 or >TabletPricing.Version)
                throw new InvalidDataException("Unsupported Tablet report version. Check for an app update.");
            var catalog=TabletCatalog.Current;
            var item=catalog.Bases.SingleOrDefault(b=>b.Name==file.Base);
            if (item==null || string.IsNullOrWhiteSpace(file.League) || file.League.Length>128 || file.League.Any(char.IsControl))
                throw new InvalidDataException("Unknown Tablet base or league.");
            var plan=catalog.Plan(item,file.League);
            if (plan.Context!=file.Context)
                throw new InvalidDataException("The report uses a different Tablet catalog or comparison conditions.");
            return Restore(file,plan);
        }
        catch (Exception ex) when (ex is JsonException or NullReferenceException or ArgumentException or
            InvalidOperationException or OverflowException or KeyNotFoundException)
        {
            throw new InvalidDataException("Invalid or incomplete Tablet report.",ex);
        }
    }

    private static TabletRun Restore(Report file,TabletPlan plan)
    {
        static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("Invalid or incomplete Tablet evidence.");
        }
        var keys=plan.Combinations(1).Concat(plan.Combinations(2)).ToHashSet();
        var combinations=file.CombinationSamples??new();
        Require(combinations.Count<=plan.Combinations(3).Count()+plan.Combinations(4).Count());
        Require(file.SampleSize is >=1 and <=20 && file.Ended>=file.Started && file.Requests>=0 &&
            file.RateLimits>=0 && file.Rates.League==plan.League && file.Rates.Values.GetValueOrDefault("Exalted Orb")==1 &&
            file.Rates.Values.Values.All(v=>v>0) && file.Observations.Length==keys.Count &&
            file.Samples.Length<=(keys.Count+combinations.Count)*file.SampleSize);
        var offers=ImmutableDictionary.CreateBuilder<string,TabletOffer>();
        foreach (var sample in file.Samples)
        {
            Require(sample.Lines.Length<=64 && sample.Lines.All(l=>l.Length<=2048) &&
                !string.IsNullOrEmpty(sample.Currency) && sample.Currency.Length<=128);
            var id=offers.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var offer=new TabletOffer(id,null,plan.Base,plan.Uses,sample.Lines,[],sample.Amount,
                sample.Currency,sample.Quantity,sample.Collected).Normalize(file.Rates);
            Require(offer.Ex>0);
            offers.Add(id,offer);
        }
        var results=ImmutableDictionary.CreateBuilder<string,TabletResult>();
        var searches=ImmutableDictionary.CreateBuilder<string,TabletSearch>();
        foreach (var observation in file.Observations)
        {
            var r=observation.Row;
            Require(keys.Remove(r.Key) && r.Sample.Length<=file.SampleSize &&
                r.Sample.Distinct().Count()==r.Sample.Length && r.Raw>=r.Eligible && r.Eligible>=r.Sellers &&
                r.Sellers>=r.Sample.Length && Enum.IsDefined(r.Quality) && r.Reason.Length<=512 &&
                observation.Attempts>=0 && (!observation.Failed || r.Price==null) &&
                (!observation.Skipped || file.FinishedEarly && !observation.Failed && r.Truncated));
            var observed=TabletPricing.Observe(r.Key,r.Sample.Select(id=>offers[id]),file.SampleSize,r.Truncated,r.At,results);
            Require(observed.Price==r.Price);
            results.Add(r.Key,r);
            searches.Add(r.Key,new TabletSearch(r.Key,observation.Failed?SearchStatus.Failed:SearchStatus.Done,
                Attempts:observation.Attempts,Truncated:r.Truncated,At:r.At){ Ids=r.Sample.ToImmutableHashSet(),Skipped=observation.Skipped });
        }
        // Never import a search plan, cursor or precomputed ranking from another machine.
        for (int n=3;n<=4;n++)
        foreach (var key in plan.Combinations(n))
        {
            int count=file.Incidental.GetValueOrDefault(key);
            Require(count>=0);
            TabletResult? listings=null;
            if (combinations.Remove(key,out var ids))
            {
                Require(ids.Length>0 && ids.Length<=file.SampleSize && ids.Length<=count && ids.Distinct().Count()==ids.Length);
                // The exported sample has already been filtered to one offer per seller.
                listings=TabletPricing.Observe(key,ids.Select(id=>offers[id]),file.SampleSize,true,file.Ended,results);
            }
            results.Add(key,TabletPricing.Infer(key,results,file.Ended,count,listings));
        }
        Require(combinations.Count==0);
        return new TabletRun(Guid.NewGuid(),plan,file.Rates,file.Started,file.SampleSize)
        {
            FinishedEarly=file.FinishedEarly,
            Status=!file.FinishedEarly && searches.Values.Any(s=>s.Status==SearchStatus.Failed)?TabletStatus.Errors:TabletStatus.Completed,
            Phase=5,Ended=file.Ended,Saved=file.Ended,Requests=file.Requests,RateLimits=file.RateLimits,
            Local=file.Local,FullScan=file.FullScan,Validation=file.Validation,
            Offers=offers.ToImmutable(),Results=results.ToImmutable(),Searches=searches.ToImmutable(),
            Maxima=results.Values.Where(r=>r.Price>0).GroupBy(r=>r.Size).ToImmutableDictionary(g=>g.Key,g=>g.Max(r=>r.Price!.Value))
        };
    }
}

internal sealed partial class ProjectStore
{
    internal TabletImport[] SharedReports()
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT digest,label FROM TabletImports ORDER BY rowid DESC";
        using var reader=cmd.ExecuteReader();
        var files=new List<TabletImport>();
        while (reader.Read()) files.Add(new(reader.GetString(0),reader.GetString(1)));
        return files.ToArray();
    }

    internal TabletRun ImportReport(string path)
    {
        var bytes=TabletSharing.Read(path);
        var run=TabletSharing.Decode(bytes);
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="INSERT OR IGNORE INTO TabletImports VALUES($id,$label,$data)";
        cmd.Parameters.AddWithValue("$id",Convert.ToHexString(SHA256.HashData(bytes)));
        cmd.Parameters.AddWithValue("$label",$"{run.Plan.Base} · {run.Plan.League} · {run.Ended:yyyy-MM-dd HH:mm} UTC"+
            (run.FinishedEarly?" · Finished early":""));
        cmd.Parameters.AddWithValue("$data",bytes);
        cmd.ExecuteNonQuery();
        return run;
    }

    internal TabletRun OpenSharedReport(string digest)
    {
        byte[] bytes;
        using (var db=Open())
        using (var cmd=db.CreateCommand())
        {
            cmd.CommandText="SELECT data FROM TabletImports WHERE digest=$id";
            cmd.Parameters.AddWithValue("$id",digest);
            bytes=cmd.ExecuteScalar() as byte[] ?? throw new InvalidDataException("Import the report again.");
        }
        return TabletSharing.Decode(bytes);
    }
}
