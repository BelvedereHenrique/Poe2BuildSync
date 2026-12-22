using System.IO;
using System.Text.Json;
using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class ArmourTests
{
    [Theory]
    [InlineData("BodyArmour1", "Body Armours", "Rusted Cuirass", "armour.chest", "IncreasedLife8")]
    [InlineData("Helm1", "Helmets", "Rusted Greathelm", "armour.helmet", "IncreasedLife8")]
    [InlineData("Gloves1", "Gloves", "Stocky Mitts", "armour.gloves", "IncreasedLife7")]
    public void ScanRouteAndVerify(string guide, string header, string name, string category, string life)
    {
        var slot = Armour.GuideSlot(guide)!.Value;
        var catalog = new BootCatalog(slot: slot);
        var raw = $"Item Class: {header}\nRarity: Normal\n{name}\n--------\nItem Level: 82";
        Assert.Equal(slot, InspectionReader.DetectSlot(raw));
        Assert.Throws<InvalidDataException>(() => InspectionReader.Parse(raw));
        var item = InspectionReader.Parse(raw,slot);
        var basis = Assert.Single(InspectionReader.Bases(catalog,item.Base));
        var target = new Target(catalog.Version,basis.Id,82,[life],slot);
        var project = new CraftProject(Guid.NewGuid(),Guid.Empty,name,target);
        Assert.Equal(PoolStatus.Eligible,catalog.Evaluate(target).Status);
        Assert.Equal(PoolStatus.Unknown,catalog.Evaluate(target with { Slot = ArmourSlot.Boots }).Status);
        Assert.Equal(PoolStatus.Conflict,catalog.Evaluate(target with { Mods = [life,"IncreasedLife1"] }).Status);
        Assert.DoesNotContain("MovementVelocity5",catalog.Mods.Keys);
        Assert.Contains(catalog.Methods,m=>m.Reveals);
        Assert.Contains(catalog.Methods,m=>m.Grants != null && m.Replaces);
        foreach (var m in catalog.Methods.Where(m=>m.Grants != null))
            foreach (var id in m.Grants!.Split('|')) Assert.True(catalog.Mods[id].Supported,id);
        Assert.NotEmpty(catalog.Reference(project).ToArray());
        var planner = new RoutePlanner(catalog);
        var plan = planner.Plan(project);
        Assert.Contains(plan.Routes,r=>r.Steps.Any(s=>s.Method.Currency=="Greater Essence of the Body" && s.Roll.Id==life));
        var stats = new Dictionary<string,string> { ["# to maximum life"]="explicit.stat_3299347043" };
        Assert.Contains(category, TradeMarket.Query([catalog.Mods[life]],stats,slot));
        Assert.Throws<InvalidDataException>(()=>Listing.Verify(catalog,project,raw.Replace(header,"Boots")));
        var flags = project with { Details = new() { AllowBatch=true, AllowTiered=true, AllowOmens=true, AllowRemoval=true } };
        foreach (var rarity in new[] { "Magic", "Rare" })
            foreach (var (method, result) in planner.OddsProbe(flags,rarity,["FireResist1"]))
                Assert.True(Enumerable.SequenceEqual(result.Expected ?? [],result.Actual ?? []),method);
        var first = planner.Probe(flags,"Rare",["FireResist1"]);
        var second = planner.Probe(flags,"Rare",["FireResist2"]);
        Assert.Equal(first.Key,second.Key);
        Assert.NotEmpty(first.Next);
        Assert.Equal(first.Next.Count,second.Next.Count);
        foreach (var (action, outcomes) in first.Next)
            Assert.Equal(outcomes,second.Next[action]);
    }

    // Optional integration check against a local, unbundled Craft of Exile snapshot.
    [Fact]
    public void CheckCompleteWeightSnapshotWhenProvided()
    {
        if (Environment.GetEnvironmentVariable("ARMOUR_WEIGHTS") is not { } path) return;
        var source = File.ReadAllText(path);
        foreach (var slot in Enum.GetValues<ArmourSlot>())
        {
            var catalog = new BootCatalog(slot: slot);
            var weights = RollWeights.Parse(source,catalog,DateTimeOffset.UtcNow);
            Assert.Equal(6,weights.ByTag.Count);
            foreach (var (tag,table) in weights.ByTag)
                foreach (var mod in catalog.Mods.Values.Where(a => a.Natural && a.Tags.Contains(tag)))
                    Assert.True(table.GetValueOrDefault(mod.Id) > 0,$"{slot} {tag} {mod.Id}");
        }
    }

    [Fact]
    public void OldTargetsAndPerSlotCachesStaySeparate()
    {
        Assert.Equal(ArmourSlot.Boots,JsonSerializer.Deserialize<Target>("""{"Version":"1","Mods":[]}""")!.Slot);
        var path = Path.GetTempFileName();
        try
        {
            var store = new ProjectStore(path);
            foreach (var slot in Enum.GetValues<ArmourSlot>())
            {
                store.CacheWeights(new(slot.Name(),DateTimeOffset.UtcNow,[]),slot);
                store.Save(Guid.Empty,new(Guid.NewGuid(),Guid.Empty,slot.Name(),new("1",null,null,[],slot)));
            }
            foreach (var project in store.List(Guid.Empty))
            {
                Assert.Equal(project.Name,project.Target.Slot.Name());
                Assert.Equal(project.Name,store.Weights(project.Target.Slot)!.Source);
            }
        }
        finally { File.Delete(path); }
    }
}
