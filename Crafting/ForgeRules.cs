using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

internal sealed record ForgeMod(string Id,bool Prefix,string Text,int? Value,int? Tier=null)
{
    public int? MarkFloor { get; init; }
    public bool Fractured { get; init; }
    public bool Crafted { get; init; }
    public bool LockedOriginal { get; init; }
    public bool Desecrated { get; init; }
}
internal sealed record ForgeItem(string Rarity,ForgeMod[] Mods)
{
    public string? Corruption { get; init; }
    public WellState? Well { get; init; }
    public ForgeMod[] Offers { get; init; }=[];
    internal int Count(bool prefix) => Mods.Count(m=>m.Prefix==prefix);
    internal bool Hits(string family,int minimum) => Mods.Any(m=>m.Id==family && m.Value>=minimum);
}

internal sealed record ForgeTrial(int Hits,int Blocked,int Count);

// The sandbox keeps the complete natural pool. A removal can make a previously
// occupied group legal again, including during the same Chaos Orb.
internal sealed partial class ForgeRules(ForgeItem initial,SaleFamily[] families,SaleGrant[] grants,ForgeEquipment? equipment=null)
{
    internal ForgeItem Initial => initial;
    internal SaleFamily[] OpenFamilies()=>Available(initial,BootActions.Exalt).ToArray();
    internal bool Blocked(ForgeItem item,SaleFamily goal)=>item.Count(goal.Prefix)>=3 ||
        item.Mods.Any(m=>_byId[m.Id].Groups.Intersect(goal.Groups).Any());
    internal IEnumerable<string> Materials()=>_actions
        .Where(m=>initial.Rarity=="Normal" || m.From==initial.Rarity || m.From=="Rare")
        .SelectMany(m=>m.Materials).Concat(SpecialMaterials()).Distinct();
    private readonly Dictionary<string,SaleFamily> _byId=families.Concat(equipment?.Abyss ?? []).ToDictionary(x=>x.Id);
    private readonly CraftMethod[] _actions=BootActions.All.Where(m=>
        m.Grants==null && !m.Reveals && m.Omen!="Omen of Light")
        .Concat(grants.Select(g=>BootActions.Regal with {Currency=g.Currency,Grants=g.Family,Floor=g.Level})).ToArray();

    internal IEnumerable<CraftMethod> Choices(ForgeItem item)
    {
        if (item.Corruption!=null) return [];
        if (item.Well!=null || item.Mods.Any(x=>x.MarkFloor!=null)) return SpecialChoices(item);
        return _actions.Where(a=>Possible(item,a)).OrderBy(a=>a.Removes).ThenBy(a=>a.Omen!=null)
            .Concat(SpecialChoices(item));
    }

    private bool Possible(ForgeItem item,CraftMethod m)
    {
        if (m.From!=item.Rarity) return false;
        if (m.Removes) return Victims(item,m).Length>=m.Draws;
        int cap=m.To=="Magic" ? 1 : 3;
        if (item.Mods.Length+m.Draws>2*cap) return false;
        return Available(item,m).Any();
    }

    private ForgeMod[] Victims(ForgeItem item,CraftMethod m)
    {
        var candidates=item.Mods.Where(x=>!x.Fractured && (m.Side==null || x.Prefix==(m.Side=="prefix"))).ToArray();
        if (m.Omen!="Omen of Whittling" || candidates.Length==0) return candidates;
        int? Level(ForgeMod x)=>x.Desecrated ? 1 :
            x.Tier is {} rank ? _byId[x.Id].Tiers.FirstOrDefault(t=>t.Rank==rank)?.Level : null;
        var levels=candidates.Select(x=>(Mod:x,Level:Level(x))).ToArray();
        if (levels.Any(x=>x.Level==null)) return [];
        int? lowest=levels.Min(x=>x.Level);
        return levels.Where(x=>x.Level==lowest).Select(x=>x.Mod).ToArray();
    }

    // Alchemy omens fill three slots on the chosen side and one on the other.
    private static CraftMethod DrawStep(CraftMethod m,int remaining) =>
        m.Draws==4 && remaining==1 && m.Side!=null ? m with {Side=m.Side=="prefix" ? "suffix" : "prefix"} : m;

    private IEnumerable<SaleFamily> Available(ForgeItem item,CraftMethod method,SaleFamily[]? source=null)
    {
        var occupied=item.Mods.SelectMany(m=>_byId[m.Id].Groups).ToHashSet();
        int cap=method.To=="Magic" ? 1 : 3;
        int p=item.Count(true),s=item.Mods.Length-p;
        foreach (var f in source ?? families)
        {
            if ((f.Prefix ? p : s)>=cap || method.Side!=null && f.Prefix!=(method.Side=="prefix") ||
                method.Grants!=null && method.Grants!=f.Id || f.Groups.Any(occupied.Contains)) continue;
            yield return f;
        }
    }

    private IEnumerable<(SaleFamily Family,SaleTier Row)> Pool(ForgeItem item,CraftMethod method)
    {
        foreach (var f in Available(item,method))
        {
            var rows=method.Grants!=null ? f.Tiers.Where(t=>t.Level==method.Floor) : ProfitPlanner.Tiers(f,method.Floor);
            foreach (var t in rows) yield return (f,t);
        }
    }

    internal (SaleTier Tier,string Text)? PreviewGrant(CraftMethod method)
    {
        if (method.Grants is not {} id || !_byId.TryGetValue(id,out var family) ||
            family.Tiers.SingleOrDefault(t=>t.Level==method.Floor) is not {} row) return null;
        return (row,Render(family,row,null,out _));
    }

    private static string Render(SaleFamily family,SaleTier row,Random? rng,out int? value)
    {
        value=null;
        if (row.Low is int low && row.High is int high)
        {
            if (rng==null) return family.Text.Replace("#",row.Interval);
            value=(int)rng.NextInt64(low,(long)high+1);
            return family.Text.Replace("#",value.Value.ToString(CultureInfo.InvariantCulture));
        }
        // Display the bounds when the step size or coupling of hybrid rolls is unknown.
        if (row.Ranges==null) return family.Text;
        using var ranges=JsonDocument.Parse(row.Ranges);
        if (ranges.RootElement.ValueKind!=JsonValueKind.Array) return family.Text;
        var parts=ranges.RootElement.EnumerateArray().Select(v=>v.ValueKind==JsonValueKind.Number ? v.ToString() :
            v.ValueKind==JsonValueKind.Array && v.GetArrayLength()==2 ? $"({v[0]}–{v[1]})" : "#").ToArray();
        int i=0;
        return Regex.Replace(family.Text,"#",_=>i<parts.Length ? parts[i++] : "#");
    }

    internal ForgeItem? Apply(ForgeItem item,CraftMethod method,Random random)
    {
        if (item.Corruption!=null) return null;
        if (method.Process!=ForgeProcess.Standard)
            return SpecialChoices(item).Contains(method) ? ApplySpecial(item,method,random) : null;
        if (item.Well!=null || item.Mods.Any(m=>m.MarkFloor!=null) ||
            !_actions.Contains(method) || !Possible(item,method)) return null;
        var result=item with {Rarity=method.To};
        if (method.Removes)
        {
            for (int i=0;i<method.Draws;i++)
            {
                var victims=Victims(result,method);
                var lost=victims[random.Next(victims.Length)];
                result=result with {Mods=result.Mods.Where(m=>m.Id!=lost.Id).ToArray()};
            }
            if (!method.Replaces) return result;
            method=BootActions.Exalt with {Floor=method.Floor};
        }
        for (int i=0;i<method.Draws;i++)
        {
            if (Draw(result,DrawStep(method,method.Draws-i),random) is not {} added) return null;
            result=result with {Mods=[..result.Mods,added]};
        }
        return result;
    }

    private ForgeMod? Draw(ForgeItem item,CraftMethod method,Random random)
    {
        var rows=Pool(item,method).ToArray();
        if (rows.Length==0) return null;
        long pick=random.NextInt64(rows.Sum(x=>(long)x.Row.Weight));
        var (family,row)=rows.First(x=>(pick-=x.Row.Weight)<0);
        return RollMod(family,row,random);
    }

    private static ForgeMod RollMod(SaleFamily family,SaleTier row,Random random)
    {
        string text=Render(family,row,random,out var number);
        return new(family.Id,family.Prefix,text,number,row.Rank);
    }

    // Repeat the sequence from the original item. An illegal later step counts
    // against the sequence, never as a free retry or a discarded trial.
    internal ForgeTrial Repeat(CraftMethod[] path,string family,int minimum,int count,int seed,CancellationToken cancel,
        Func<ForgeItem,CraftMethod?>? follow=null)
    {
        var rng=new Random(seed);
        int hit=0,blocked=0;
        for (int n=0;n<count;n++)
        {
            cancel.ThrowIfCancellationRequested();
            ForgeItem? current=initial;
            foreach (var method in path)
            {
                current=Apply(current,method,rng);
                if (current==null) break;
            }
            if (current!=null && follow?.Invoke(current) is {} next)
                current=Apply(current,next,rng);
            if (current==null) blocked++;
            else if (current.Rarity=="Rare" && current.Hits(family,minimum)) hit++;
        }
        return new(hit,blocked,count);
    }
}
