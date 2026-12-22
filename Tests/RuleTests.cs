using Poe2BuildSync.Crafting;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace Poe2BuildSync.Tests;

public class RuleTests
{
    private static RuleDelta Fixture => new(1,1,1,BootActions.Version,["*"],"test",
        "https://example.org/fixture",new(2025,1,1),"Synthetic level test",new() { ["MovementVelocity5"]=66 },["Chaos Orb"]);

    private static byte[] Sign(RuleDelta change,ECDsa signer)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(change);
        return JsonSerializer.SerializeToUtf8Bytes(new { Payload=data, Hash=Convert.ToHexString(SHA256.HashData(data)),
            Signature=signer.SignData(data,HashAlgorithmName.SHA256) });
    }

    [Fact]
    public void InvalidSignatureWrongEngineUnknownCurrencyAndConflictingTierAreRejected()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var wrong = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var bytes = Sign(Fixture,key);
        Assert.Throws<InvalidDataException>(()=>SignedRules.Verify(bytes));
        Assert.Throws<InvalidDataException>(()=>SignedRules.Verify(bytes,wrong));
        foreach (var invalid in new[] {
            Fixture with { Schema=2 }, Fixture with { MinimumEngine=2 }, Fixture with { Leagues=[] },
            Fixture with { Disabled=["Unknown"] }, Fixture with { Patch="other" },
            Fixture with { MinimumLevels=new() { ["MovementVelocity5"]=82 } },
            Fixture with { MinimumLevels=new() { ["MovementVelocity5"]=1 } },
            Fixture with { MinimumLevels=new() { ["Unknown"]=56 } } })
            Assert.Throws<InvalidDataException>(()=>SignedRules.Verify(Sign(invalid,key),key));
        Assert.Throws<InvalidDataException>(()=>SignedRules.Verify(new byte[SignedRules.Limit+1]));
    }

    [Fact]
    public void SignedUpdateSurvivesRestartRejectsReplayAndRollsBackWithoutEditingProject()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var path = Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".db");
        try
        {
            var store = new ProjectStore(path,key);
            var baseline = store.LoadRules();
            var project = store.Save(Guid.Empty,new(Guid.NewGuid(),Guid.Empty,"Keep",new(baseline.Version,null,65,["MovementVelocity5"])));
            Assert.NotEmpty(new RoutePlanner(baseline).Plan(project).Routes);
            var changed = store.SwitchRules(Sign(Fixture,key),0);
            Assert.Equal(66,changed.Mods["MovementVelocity5"].Level);
            Assert.All(BootActions.All.Where(m=>m.Currency=="Chaos Orb"),m=>Assert.False(changed.Enabled(m)));
            Assert.Empty(new RoutePlanner(changed).Plan(project).Routes);
            Assert.Equal(PoolStatus.Conflict,changed.Evaluate(project.Target with { Version=changed.Version }).Status);
            Assert.Throws<InvalidDataException>(()=>store.SwitchRules(Sign(Fixture,key),1));
            Assert.Throws<InvalidDataException>(()=>store.SwitchRules(Sign(Fixture with { Revision=2 },key),0));
            Assert.Throws<JsonException>(()=>store.SwitchRules("{"u8.ToArray(),1));
            var reopened = new ProjectStore(path,key);
            Assert.Equal(changed.Version,reopened.LoadRules().Version);
            var reverted = reopened.SwitchRules(null,1);
            Assert.Equal(baseline.Version,reverted.Version);
            Assert.NotEmpty(new RoutePlanner(reverted).Plan(Assert.Single(reopened.List(Guid.Empty))).Routes);
            Assert.Equal(changed.Version,reopened.SwitchRules(null,0).Version);
        }
        finally { File.Delete(path); }
    }

    private readonly BootCatalog catalog = new();
    private const string BaseId = "FourBootsInt6Endgame";
    private CraftProject Parse(string mods, params string[] targets)
    {
        var item = InspectionReader.Parse("Item Class: Boots\nRarity: Rare\nSample\nSekhema Sandals\n--------\nItem Level: 82\n--------\n"+mods);
        var basis = catalog.Bases.Single(b=>b.Id==BaseId);
        item = item with { Rows=item.Rows.Select(r=>r with {
            Mod=InspectionReader.Candidates(catalog,r,basis,item.Level).SingleOrDefault()?.Id }).ToArray() };
        return new(Guid.NewGuid(),Guid.Empty,"Boots",new(catalog.Version,BaseId,82,targets))
        {
            Details = new(new(Guid.NewGuid(),DateTimeOffset.UtcNow,BaseId,item))
            { AllowOmens=true, AllowRemoval=true, AllowReveals=true, AllowBatch=true, AllowTiered=true }
        };
    }

    private const string Life = "{ Prefix Modifier }\n+109(100-119) to maximum Life";
    private const string Speed = "{ Prefix Modifier }\n25% increased Movement Speed";
    private const string Cold = "{ Suffix Modifier }\n+31(31-35)% to Cold Resistance";

    [Fact]
    public void PermanentRollConsumesSlotButIsNeverRemoved()
    {
        var fixedSpeed = Speed.Replace("Prefix","Fractured Prefix");
        var project = Parse(fixedSpeed+"\n"+Life+"\n"+Cold,"MovementVelocity5");
        Assert.All(new RoutePlanner(catalog).Plan(project).Routes,r=>Assert.True(r.Fresh));
        var alternate = Parse(fixedSpeed+"\n"+Life+"\n"+Cold,"ColdResist8");
        var routes = new RoutePlanner(catalog).Plan(alternate).Routes;
        Assert.Contains(routes,r=>r.Steps[0].Method.Removes);
        foreach (var s in routes.SelectMany(r=>r.Steps).Where(s=>s.Method.Removes))
            Assert.DoesNotContain(s.Pool,m=>m.Id=="MovementVelocity4");
        Assert.NotNull(RoutePlanner.Compare(project.Details.Current!.Item,Parse(Life).Details.Current!.Item,null,false,[]).Pause);
    }

    [Fact]
    public void RevealRequiresSideControlAndStopsAfterMiss()
    {
        var id = "AbyssModBootsUlamanSuffixCorruptedBloodImmunity";
        var project = Parse(Life,id);
        var planner = new RoutePlanner(catalog);
        Assert.Empty(planner.Plan(project with { Details=project.Details with { AllowOmens=false } }).Routes);
        var route = Assert.Single(planner.Plan(project).Routes,r => r.Steps[0].Method.Currency == "Preserved Rib");
        var step = Assert.Single(route.Steps);
        Assert.Equal("Omen of Dextral Necromancy",step.Method.Omen);
        Assert.False(Policy.Certain(step));
        var branch = new Sandbox(catalog,project);
        branch.Apply(route,step.Roll,null);
        Assert.True(planner.Plan(branch.Current).Complete);
        branch.Undo();
        branch.Apply(route,step.Pool.First(a=>a.Natural),null);
        Assert.Empty(planner.Plan(branch.Current).Routes);
        var full = Parse(Life+"\n"+Cold+"\n{ Suffix Modifier }\n+31(31-35)% to Fire Resistance\n{ Suffix Modifier }\n+31(31-35)% to Lightning Resistance",id);
        Assert.Empty(planner.Plan(full).Routes);
        var prefixFull = Parse(Life+"\n"+Speed+"\n{ Prefix Modifier }\n+26(25-34) to maximum Mana",id);
        Assert.NotEmpty(planner.Plan(prefixFull).Routes);
        Assert.All(planner.Plan(prefixFull).Routes, r => Assert.Null(r.Steps[0].Method.Omen));
    }

    [Fact]
    public void LightRemovesOnlyRevealedDesecratedRollAndRespectsLocks()
    {
        var p = Parse(Life+"\n"+Cold.Replace("Suffix","Desecrated Suffix"),"ColdResist8");
        var planner = new RoutePlanner(catalog);
        var route = Assert.Single(planner.Plan(p).Routes,r=>r.Steps[0].Method.Omen=="Omen of Light");
        var roll = Assert.Single(route.Steps[0].Pool);
        Assert.True(roll.Desecrated);
        var locked = p with { Details=p.Details with { Locks=[p.Details.Current!.Item.Rows[1]] } };
        Assert.DoesNotContain(planner.Plan(locked).Routes,r=>r.Steps.Any(s=>s.Method.Removes));
        var branch = new Sandbox(catalog,p);
        branch.Apply(route,roll,null);
        Assert.Single(branch.Current.Details.Current!.Item.Rows);
    }

    [Fact]
    public void FracturePreviewUsesFourEligibleRollsAndReplaysRealConstraints()
    {
        var p = Parse(Life+"\n"+Speed+"\n"+Cold+"\n{ Suffix Modifier }\n+31(31-35)% to Fire Resistance","MovementVelocity5");
        var lab = new Sandbox(catalog,p);
        var choices = lab.FractureOptions();
        Assert.Equal(4,choices.Length);
        lab.TryFracture(choices[1]);
        Assert.Empty(lab.FractureOptions());
        Assert.All(new RoutePlanner(catalog).Plan(lab.Current).Routes,r=>Assert.True(r.Fresh));
        Assert.False(p.Details.Current!.Item.Rows[1].Fractured);
        Assert.Equal("Fracturing Orb",Assert.Single(lab.Used));
        lab.Undo();
        Assert.Same(p,lab.Current);
        var insufficient = Parse(Life+"\n"+Speed+"\n"+Cold+"\n{ Desecrated Suffix Modifier }\n+31(31-35)% to Fire Resistance","MovementVelocity5");
        Assert.Empty(new Sandbox(catalog,insufficient).FractureOptions());
    }

    [Fact]
    public void FivePercentRuneCannotCompleteAnExactPrefixOrConsumeASuffix()
    {
        const string input = "Sockets: S\n--------\n{ Rune Modifier }\n5% increased Movement Speed\n";
        var p = Parse(input+Speed,"MovementVelocity5");
        var plan = new RoutePlanner(catalog).Plan(p);
        Assert.False(plan.Complete);
        Assert.DoesNotContain(plan.Routes,r=>!r.Fresh && !r.Steps[0].Method.Removes);
        Assert.True(new RoutePlanner(catalog).Plan(Parse(input+Speed,"MovementVelocity4")).Complete);
        Assert.Empty(new RoutePlanner(catalog).Plan(Parse(input.Replace("5%","10%")+Speed,"MovementVelocity4")).Routes);
    }

    [Fact]
    public void EveryBaseAndTierHasAnEligibilityBoundaryAndEveryMaterialIsAccountedFor()
    {
        var mods = catalog.Mods.Values.Where(a=>a.Natural).ToArray();
        Assert.Equal(87,catalog.Bases.Count(b => !b.Runeforged));
        Assert.Equal(250,mods.Length);
        foreach (var b in catalog.Bases)
        foreach (var a in mods)
        {
            var minimum = Math.Max(b.Drop,a.Level);
            var target = new Target(catalog.Version,b.Id,minimum,[a.Id]);
            Assert.Equal(a.Tags.Contains(b.Tags[0]),catalog.Evaluate(target).Status == PoolStatus.Eligible);
            Assert.NotEqual(PoolStatus.Eligible,catalog.Evaluate(target with { Level=minimum-1 }).Status);
        }
        var inventory = catalog.Rules.Inventory;
        Assert.Equal(1253,inventory.Select(i=>i.Id).Distinct().Count());
        var methods = BootActions.All;
        Assert.Equal(methods.Length,methods.Select(m=>m.Label).Distinct().Count());
        foreach (var m in methods)
        {
            Assert.All(m.Materials,n=>Assert.Contains(inventory,i=>i.Name==n));
            Assert.True(m.Materials.Length is 1 or 2);
            Assert.False(m.Replaces && !m.Removes);
        }
        var rows = catalog.Reference(Parse(Life,"MovementVelocity5"),true).ToArray();
        foreach (var name in inventory.Select(m=>m.Name).Distinct())
            Assert.Contains(rows,line=>line.Contains(name));
    }

    [Fact]
    public void V130CharacterAndBuildSettingsSurviveNewDefaults()
    {
        var id = Guid.NewGuid();
        var build = Guid.NewGuid();
        var data = JsonSerializer.Serialize(new { BuildPlannerDirectory="Builds", CheckForUpdates=false, AutoResync=true,
            ActiveProfileId=id,ActiveBuildId=build,ActiveVariantId="early",
            Profiles=new[] { new { Id=id, Name="Boots", BuildId=build, VariantId="early" } } });
        var settings = JsonSerializer.Deserialize<Models.AppSettings>(data)!;
        Assert.Equal(id,settings.ActiveProfileId);
        Assert.Equal(build,Assert.Single(settings.Profiles).BuildId);
        Assert.Equal("early",settings.Profiles[0].VariantId);
        Assert.True(settings.AutoResync);
        Assert.False(settings.CheckForUpdates);
        Assert.Equal(130,settings.InterfaceSize);
    }

    [Fact]
    public void EveryRegisteredActionHasAReachableReplayFixture()
    {
        var planner = new RoutePlanner(catalog);
        var covered = new Dictionary<CraftMethod,string>();
        // Each fixture runs on the highest base that can roll every modifier involved.
        var bases = new SortedSet<string>(StringComparer.Ordinal);
        BootBase Pick(IEnumerable<string> ids) => catalog.Craftable
            .Where(b=>ids.All(id=>catalog.Mods[id].Tags.Contains(b.Tags[0])))
            .OrderByDescending(b=>b.Drop).ThenBy(b=>b.Name,StringComparer.Ordinal).First();
        void Run(string rarity,string[] mods,params string[] goals)
        {
            var basis = Pick(mods.Concat(goals));
            bases.Add(basis.Name);
            var rows = mods.Select(id=>
            {
                var a=catalog.Mods[id];
                var side=a.Side=="prefix" ? "Prefix" : "Suffix";
                return new Evidence(side,a.Text,$"{{ {(id=="ColdResist5" ? "Desecrated " : "")}{side} Modifier }}",id);
            }).ToArray();
            var item = new Inspection("test",rarity,basis.Name,100,[],[],[],rows);
            var project = new CraftProject(Guid.NewGuid(),Guid.Empty,"Matrix",new(catalog.Version,basis.Id,100,goals))
            {
                Details = new(new(Guid.NewGuid(),DateTimeOffset.UtcNow,basis.Id,item))
                    { AllowBatch=true, AllowOmens=true, AllowRemoval=true, AllowTiered=true, AllowReveals=true }
            };
            foreach (var route in planner.Plan(project).Routes.Where(r=>!r.Fresh))
            {
                var step = route.Steps[0];
                if (!covered.TryAdd(step.Method,$"{rarity} [{string.Join(", ",mods)}] → {string.Join(", ",goals)}")) continue;
                var branch = new Sandbox(catalog,project);
                var rolls = (step.Extra ?? []).Prepend(step.Roll).ToArray();
                branch.Apply(route,rolls[^1],step.Gain,rolls[..^1]);
                Assert.Equal(step.Method.Materials,branch.Used);
                Assert.DoesNotContain("Miss",branch.Current.Details.LastOutcome);
                branch.Undo();
                Assert.Same(project,branch.Current);
            }
        }
        Run("Normal",[],"MovementVelocity6","IncreasedLife9","IncreasedMana9","ColdResist8");
        Run("Normal",[],"MovementVelocity6","Intelligence8","ColdResist8","FireResist8");
        Run("Magic",["MovementVelocity5"],"IncreasedLife9","ColdResist8");
        Run("Magic",["FireResist2"],"MovementVelocity6","ColdResist8");
        Run("Rare",["ColdResist6","IncreasedMana4"],"IncreasedLife9","MovementVelocity6","FireResist8");
        Run("Rare",["MovementVelocity4","ColdResist6"],"MovementVelocity6");
        Run("Rare",["MovementVelocity4","ColdResist5"],"ColdResist8");
        Run("Rare",["MovementVelocity4","ColdResist6","IncreasedLife7"],"MovementVelocity6","ColdResist8");
        var reveal = "AbyssModBootsUlamanSuffixCorruptedBloodImmunity";
        Run("Rare",["IncreasedLife7"],reveal);
        Run("Rare",["IncreasedLife7","IncreasedMana7","MovementVelocity4"],reveal);
        foreach (var m in BootActions.All.Where(m=>m.Grants!=null && m.Omen==null))
            Run(m.From,m.Removes ? ["IncreasedLife7","ColdResist6"] : ["MovementVelocity4"],m.Grants!.Split('|')[0]);
        Assert.Empty(BootActions.All.Except(covered.Keys).Select(m=>m.Label));
        if (Environment.GetEnvironmentVariable("REVIEW_DIR") is string directory)
        {
            var lines = covered.OrderBy(p=>p.Key.Label,StringComparer.Ordinal).Select(p=>
                $"| {p.Key.Label} | {p.Value} | {(p.Key.Removes ? "Loss" : p.Key.Reveals ? "Choice" : "Addition")} |");
            File.WriteAllLines(Path.Combine(directory,"boot-actions.md"),new[] {
                "# Registered boot actions", "",
                $"RePoE {catalog.Version} · {string.Join(", ",bases)} · synthetic item level 100 · all route options enabled.",
                "One favorable transition per registered action. ColdResist5 denotes a revealed desecrated suffix in these fixtures. No random weights are assumed.",
                "", "| Method | Starting modifiers and target IDs | Effect |","| --- | --- | --- |" }.Concat(lines));
        }
    }

    [Theory]
    [InlineData("Corrupted")]
    [InlineData("Sanctified")]
    [InlineData("Mirrored")]
    [InlineData("Unmodifiable")]
    [InlineData("Unrevealed")]
    [InlineData("Fractured Item")]
    [InlineData("Desecrated")]
    [InlineData("{ Unrevealed Suffix Modifier }\nUnrevealed")]
    [InlineData("{ Forgemark Prefix Modifier }\nUnrevealed")]
    public void UnknownOrTerminalStatePausesEveryAction(string flag)
    {
        Assert.Empty(new RoutePlanner(catalog).Plan(Parse(Life+"\n--------\n"+flag,"MovementVelocity5")).Routes);
    }
}
