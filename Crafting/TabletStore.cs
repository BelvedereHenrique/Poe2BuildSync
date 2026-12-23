using Microsoft.Data.Sqlite;
using System.Collections.Immutable;
using System.Text.Json;

namespace Poe2BuildSync.Crafting;

internal sealed partial class ProjectStore
{
    internal bool Exists => File.Exists(path);
    internal static readonly ProjectStore Tablets = new(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Poe2BuildSync", "crafting.db"));

    internal const string TabletSchema = """
        BEGIN IMMEDIATE;
        CREATE TABLE IF NOT EXISTS TabletSamples(context TEXT,id TEXT,data TEXT,PRIMARY KEY(context,id));
        CREATE TABLE IF NOT EXISTS TabletSampleScopes(context TEXT PRIMARY KEY,scope TEXT);
        CREATE TABLE IF NOT EXISTS TabletRuns(id TEXT PRIMARY KEY,context TEXT,revision INTEGER,
            owner TEXT,active INTEGER, published INTEGER,data TEXT);
        CREATE UNIQUE INDEX IF NOT EXISTS TabletActive ON TabletRuns(context) WHERE active=1;
        CREATE UNIQUE INDEX IF NOT EXISTS TabletPublished ON TabletRuns(context) WHERE published=1;
        CREATE INDEX IF NOT EXISTS TabletHistory ON TabletRuns(context);
        CREATE TABLE IF NOT EXISTS TabletRows(run TEXT REFERENCES TabletRuns(id),key TEXT,data TEXT,PRIMARY KEY(run,key));
        PRAGMA user_version=7;
        COMMIT;
        """;

    // Capture only the priced item fields from an explicitly requested "available" search.
    internal int CaptureTablets(MarketCheck check) => CaptureForPlan(check,null).Count;

    internal HashSet<string> CaptureForPlan(MarketCheck check, TabletPlan? selected)
    {
        var catalog = TabletCatalog.Current;
        using var db = Open();
        using var tx = db.BeginTransaction();
        var captured = new HashSet<string>();
        foreach (var listing in check.Listings)
        {
            var item = catalog.Bases.FirstOrDefault(b => b.Name == (listing.BaseType ?? listing.Base));
            if (item == null) continue;
            var plan = catalog.Plan(item, check.League);
            if (selected!=null && selected.Context!=plan.Context) continue;
            if (TabletMarket.Offer(plan,listing,check.Checked) is not {} sample) continue;
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.Parameters.AddWithValue("$c",plan.Context);
            // Scope the staging pseudonym to one base and league. Re-key on every run.
            cmd.CommandText = """
                INSERT OR IGNORE INTO TabletSampleScopes VALUES($c,$scope);
                SELECT scope FROM TabletSampleScopes WHERE context=$c;
                """;
            cmd.Parameters.AddWithValue("$scope",Guid.NewGuid().ToString());
            var scope = Guid.Parse((string)cmd.ExecuteScalar()!);
            var offer = sample with { Seller=TabletOffer.Alias(scope,listing.Seller) };
            cmd.CommandText = "INSERT OR REPLACE INTO TabletSamples VALUES($c,$id,$data)";
            cmd.Parameters.AddWithValue("$id",offer.Id);
            cmd.Parameters.AddWithValue("$data",JsonSerializer.Serialize(offer));
            cmd.ExecuteNonQuery();
            captured.Add(offer.Id);
        }
        tx.Commit();
        return captured;
    }

    internal TabletOffer[] Samples(TabletPlan plan)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT data FROM TabletSamples WHERE context=$c ORDER BY id";
        cmd.Parameters.AddWithValue("$c",plan.Context);
        using var reader = cmd.ExecuteReader();
        var rows = new List<TabletOffer>();
        while (reader.Read()) rows.Add(JsonSerializer.Deserialize<TabletOffer>(reader.GetString(0))!);
        return rows.ToArray();
    }

    internal IDisposable Claim(string context)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(context)));
        return new FileStream(path + "." + hash + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    internal string[] RunningContexts()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT context FROM TabletRuns WHERE active=1 AND owner<>''";
        using var reader = cmd.ExecuteReader();
        var contexts = new List<string>();
        while (reader.Read()) contexts.Add(reader.GetString(0));
        return contexts.ToArray();
    }

    internal TabletRun? ReadTablet(string context, bool published = false, bool summary = false)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(deferred:true);
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT data FROM TabletRuns WHERE context=$c AND ($p=0 OR published=1) ORDER BY rowid DESC LIMIT 1";
        cmd.Parameters.AddWithValue("$c",context);
        cmd.Parameters.AddWithValue("$p",published);
        if (cmd.ExecuteScalar() is not string json) return null;
        var run = JsonSerializer.Deserialize<TabletRun>(json)!;
        cmd.CommandText = "SELECT data FROM TabletRows WHERE run=$id" + (summary ? """
             ORDER BY json_extract(data,'$.Price') DESC, json_extract(data,'$.Quality') DESC, key LIMIT 4
            """ : "");
        cmd.Parameters.AddWithValue("$id",run.Id.ToString());
        using var reader = cmd.ExecuteReader();
        var results = ImmutableDictionary.CreateBuilder<string,TabletResult>();
        while (reader.Read())
        {
            var row = JsonSerializer.Deserialize<TabletResult>(reader.GetString(0))!;
            results.Add(row.Key,row);
        }
        return run with { Results = results.ToImmutable() };
    }

    internal void CommitTablet(TabletRun? prior, TabletRun run, IEnumerable<TabletResult> changed, bool reset)
    {
        var json = JsonSerializer.Serialize(run);
        var rows = changed.Select(row => (row.Key, Json:JsonSerializer.Serialize(row))).ToArray();
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$c",run.Plan.Context);
        cmd.Parameters.AddWithValue("$id",run.Id.ToString());
        cmd.Parameters.AddWithValue("$rev",run.Revision);
        cmd.Parameters.AddWithValue("$owner",run.Owner);
        cmd.Parameters.AddWithValue("$active",run.Active);
        cmd.Parameters.AddWithValue("$published",run.Status == TabletStatus.Completed);
        cmd.Parameters.AddWithValue("$data",json);
        cmd.Parameters.AddWithValue("$old",prior?.Owner ?? "");
        if (run.Status == TabletStatus.Completed)
        {
            cmd.CommandText = "UPDATE TabletRuns SET published=0 WHERE context=$c AND published=1";
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = prior == null ?
            "INSERT INTO TabletRuns VALUES($id,$c,$rev,$owner,$active,$published,$data)" : """
            UPDATE TabletRuns SET revision=$rev,owner=$owner,active=$active,published=$published,data=$data
            WHERE id=$id AND revision=$rev-1 AND owner=$old AND context=$c
            AND rowid=(SELECT max(rowid) FROM TabletRuns WHERE context=$c)
            """;
        if (cmd.ExecuteNonQuery()!=1) throw new InvalidOperationException("Run changed. Reopen Tablet Analysis.");
        if (reset)
        {
            cmd.CommandText = "DELETE FROM TabletRows WHERE run=$id";
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = "INSERT OR REPLACE INTO TabletRows VALUES($id,$key,$row)";
        var key = cmd.Parameters.Add("$key", SqliteType.Text);
        var data = cmd.Parameters.Add("$row", SqliteType.Text);
        foreach (var row in rows)
        {
            key.Value = row.Key;
            data.Value = row.Json;
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }
}
