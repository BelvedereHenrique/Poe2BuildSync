using System.Text.Json;

namespace Poe2BuildSync.Crafting;

internal sealed record ForgeStep(int Parent,string Action,int Seed,ForgeItem Item,decimal? Cost,string? ModifierId=null)
{
    // Two cards can have identical rolled text on opposite sides of the item.
    internal bool Matches(CraftMethod method)=>method.Label==Action && method.MarkedId==ModifierId;
}
internal sealed record ForgeDraft(Guid Id,string Raw,ForgeStep[] Steps,int Cursor,string? Target,int? Minimum,string Budget)
{
    public bool Gamble {get;init;}
    public bool? AutoPick {get;init;}
    public decimal ConfirmedSpend {get;init;}
    public int RiskPercent {get;init;}=50;
}
internal sealed record ForgeEntry(Guid Id,string Name,long Changed)
{
    public override string ToString() => $"{Name}   ·   {DateTimeOffset.FromUnixTimeMilliseconds(Changed).LocalDateTime:dd MMM HH:mm}";
}

// Append-only branches. An undo followed by another roll keeps both futures.
internal sealed class ForgeHistory(ForgeRules rules)
{
    private readonly List<ForgeStep> _steps=[];
    internal int Cursor { get; private set; }=-1;
    internal ForgeItem Item => At(Cursor);
    internal ForgeItem Before => Cursor<0 ? Item : At(_steps[Cursor].Parent);
    internal int Count => _steps.Count;
    private ForgeItem At(int index) => index<0 ? rules.Initial : _steps[index].Item;
    internal IReadOnlyList<ForgeStep> Steps => _steps;
    internal IEnumerable<int> Path()
    {
        for (int i=Cursor;i>=0;i=_steps[i].Parent) yield return i;
    }
    internal decimal? Spend => Path().Aggregate((decimal?)0,(sum,i)=>sum+_steps[i].Cost);

    internal void Go(int index)
    {
        if (index< -1 || index>=Count) throw new ArgumentOutOfRangeException(nameof(index));
        Cursor=index;
    }
    internal void Undo() { if (Cursor>=0) Go(_steps[Cursor].Parent); }

    internal void Roll(CraftMethod method,int seed,decimal? price)
    {
        var next=rules.Apply(Item,method,new Random(seed)) ??
            throw new InvalidOperationException("This combination has no legal roll. Choose another currency.");
        _steps.Add(new(Cursor,method.Label,seed,next,price,method.MarkedId));
        Cursor=_steps.Count-1;
    }

    internal CraftMethod[] Sequence() => Path().Reverse().Select(i=>
        rules.Choices(At(_steps[i].Parent)).Single(_steps[i].Matches)).ToArray();

    internal static ForgeHistory Restore(ForgeRules rules,ForgeDraft draft)
    {
        var result=new ForgeHistory(rules);
        foreach (var step in draft.Steps)
        {
            result.Go(step.Parent);
            var method=rules.Choices(result.Item).SingleOrDefault(step.Matches);
            if (method==null) throw Changed();
            result.Roll(method,step.Seed,step.Cost);
            // Drafts from local.29 predate tier labels. Reconstruct their tiers
            // from the item copy and seeded rolls, checking every previous field.
            if (result.Item.Rarity!=step.Item.Rarity || result.Item.Mods.Length!=step.Item.Mods.Length ||
                result.Item.Corruption!=step.Item.Corruption || result.Item.Well!=step.Item.Well ||
                !result.Item.Offers.SequenceEqual(step.Item.Offers) ||
                result.Item.Mods.Zip(step.Item.Mods).Any(pair=>
                    pair.First != (pair.Second with {Tier=pair.Second.Tier ?? pair.First.Tier}))) throw Changed();
        }
        result.Go(draft.Cursor);
        return result;
        static InvalidDataException Changed()=>new("The roll rules changed. The saved branch is intact. Import a fresh copy to start another.");
    }
}

internal sealed partial class ProjectStore
{
    // Independent of the armour schema so older builds can still open the same projects.
    private static void EnsureDrafts(Microsoft.Data.Sqlite.SqliteConnection db)
    {
        using var cmd=db.CreateCommand();
        cmd.CommandText="""
            CREATE TABLE IF NOT EXISTS ForgeDrafts (
                profile TEXT NOT NULL, league TEXT NOT NULL, id TEXT NOT NULL, name TEXT NOT NULL,
                changed INTEGER NOT NULL, data TEXT NOT NULL, PRIMARY KEY(profile,league,id));
            """;
        cmd.ExecuteNonQuery();
    }

    internal void SaveDraft(Guid profile,string league,string name,ForgeDraft draft)
    {
        using var db=Open();
        EnsureDrafts(db);
        using var cmd=db.CreateCommand();
        cmd.CommandText="INSERT OR REPLACE INTO ForgeDrafts VALUES($profile,$league,$id,$name,$time,$data)";
        cmd.Parameters.AddWithValue("$profile",profile.ToString());
        cmd.Parameters.AddWithValue("$league",league);
        cmd.Parameters.AddWithValue("$id",draft.Id.ToString());
        cmd.Parameters.AddWithValue("$name",name);
        cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        cmd.Parameters.AddWithValue("$data",JsonSerializer.Serialize(draft));
        cmd.ExecuteNonQuery();
    }

    internal ForgeEntry[] Drafts(Guid profile,string league)
    {
        using var db=Open();
        EnsureDrafts(db);
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT id,name,changed FROM ForgeDrafts WHERE profile=$profile AND league=$league ORDER BY changed DESC";
        cmd.Parameters.AddWithValue("$profile",profile.ToString());
        cmd.Parameters.AddWithValue("$league",league);
        using var r=cmd.ExecuteReader();
        var rows=new List<ForgeEntry>();
        while (r.Read()) rows.Add(new(Guid.Parse(r.GetString(0)),r.GetString(1),r.GetInt64(2)));
        return rows.ToArray();
    }

    internal ForgeDraft? LoadDraft(Guid profile,string league,Guid id)
    {
        using var db=Open();
        EnsureDrafts(db);
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT data FROM ForgeDrafts WHERE profile=$profile AND league=$league AND id=$id";
        cmd.Parameters.AddWithValue("$profile",profile.ToString());
        cmd.Parameters.AddWithValue("$league",league);
        cmd.Parameters.AddWithValue("$id",id.ToString());
        return cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<ForgeDraft>(json) : null;
    }
}
