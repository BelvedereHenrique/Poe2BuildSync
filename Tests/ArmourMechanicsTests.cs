using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class ArmourMechanicsTests
{
    private static CraftProject Project(BootCatalog catalog, string[] rolls, string[] goals, int level = 82, string tag = "str_armour")
    {
        var basis = catalog.Craftable.First(b => b.Tags[0] == tag && b.Drop <= level);
        var rows = rolls.Select(id =>
        {
            var a = catalog.Mods[id];
            var side = a.Side == "prefix" ? "Prefix" : "Suffix";
            return new Evidence(side,a.Text,$"{{ {side} Modifier }}",id);
        }).ToArray();
        var item = new Inspection("test","Rare",basis.Name,level,[],[],[],rows);
        return new(Guid.NewGuid(), Guid.Empty, "Armour", new(catalog.Version,basis.Id,level,goals,catalog.Slot))
        {
            Details = new(new(Guid.NewGuid(),DateTimeOffset.UtcNow,basis.Id,item))
                { AllowRemoval = true, AllowTiered = true, AllowOmens = true, AllowReveals = true }
        };
    }

    [Theory]
    [InlineData("BodyArmour")]
    [InlineData("Helmet")]
    [InlineData("Gloves")]
    public void KnownSocketBonusesNeverSatisfyATargetAndUnverifiedEffectsPause(string name)
    {
        var catalog = new BootCatalog(slot: Enum.Parse<ArmourSlot>(name));
        var planner = new RoutePlanner(catalog);
        var project = Project(catalog,["IncreasedLife5"],["ColdResist6"]);
        var obs = project.Details.Current!;
        CraftPlan WithRune(string text)
        {
            var item = obs.Item with { Properties=["Sockets: S"],
                Rows=[..obs.Item.Rows,new("Rune",text,"{ Rune Modifier }")] };
            return planner.Plan(project with { Details=project.Details with { Current=obs with { Item=item } } });
        }
        var known = WithRune("+14% to Cold Resistance");
        Assert.False(known.Complete);
        Assert.NotEmpty(known.Routes);
        Assert.Contains("Unverified socket",WithRune("+99% to Cold Resistance").Status);
    }

    [Theory]
    [InlineData("BodyArmour",7,"AttackerTakesDamage6")]
    [InlineData("Helmet",6,"GlobalMinionSpellSkillGemLevel1")]
    [InlineData("Gloves",11,"CriticalMultiplier4")]
    public void EveryRareGrantReplaysOnItsSlot(string name, int count, string hysteria)
    {
        var catalog = new BootCatalog(slot: Enum.Parse<ArmourSlot>(name));
        var planner = new RoutePlanner(catalog);
        var grants = catalog.Methods.Where(m => m.Replaces && m.Grants != null && m.Omen == null).ToArray();
        Assert.Equal(count,grants.Length);
        Assert.Equal(hysteria,grants.Single(m => m.Currency == "Essence of Hysteria").Grants);
        Assert.Equal(name == "Gloves",catalog.Methods.Any(m => m.Currency == "Greater Essence of Battle"));
        Assert.DoesNotContain(grants,m => m.Grants == "AlloySpiritOnBoots1");
        foreach (var m in grants)
        {
            var id = m.Grants!;
            var mod = catalog.Mods[id];
            Assert.Contains(m.Currency,catalog.Rules.Materials);
            var project = Project(catalog,["IncreasedLife5","FireResist5"],[id]);
            var basis = catalog.Bases.Single(b => b.Id == project.Target.BaseId);
            Assert.DoesNotContain(m,catalog.MethodsFor(basis,mod.Level-1));
            Assert.Contains(m,catalog.MethodsFor(basis,mod.Level));
            var routes = planner.Plan(project).Routes.Where(r => r.Steps[0].Method.Currency == m.Currency).ToArray();
            Assert.Equal(4,routes.Length);
            Assert.Equal(2,routes.Count(r => r.Steps[0].Method.Omen == null));
            Assert.Contains(routes,r=>r.Steps[0].Method.Omen=="Omen of Sinistral Crystallisation");
            Assert.Contains(routes,r=>r.Steps[0].Method.Omen=="Omen of Dextral Crystallisation");
            foreach (var route in routes)
            {
                var step = Assert.Single(route.Steps);
                Assert.Equal(id,step.Gain!.Id);
                if (step.Method.Side is string side) Assert.Equal(side,Assert.Single(step.Pool).Side);
                var sandbox = new Sandbox(catalog,project);
                sandbox.Apply(route,step.Roll,step.Gain);
                Assert.True(planner.Plan(sandbox.Current).Complete, m.Currency);
                Assert.Equal(step.Method.Materials,sandbox.Used);
            }
            var locked = project with { Details = project.Details with { Locks = [project.Details.Current!.Item.Rows[0]] } };
            Assert.DoesNotContain(planner.Plan(locked).Routes,r => r.Steps.Any(s => s.Method.Removes));
        }
    }

    [Theory]
    [InlineData("BodyArmour",13)]
    [InlineData("Helmet",17)]
    [InlineData("Gloves",13)]
    public void ExclusiveAbyssChoicesAreConditionalAndSlotScoped(string name, int count)
    {
        var catalog = new BootCatalog(slot: Enum.Parse<ArmourSlot>(name));
        var planner = new RoutePlanner(catalog);
        var exclusive = catalog.Rules.Sources.Where(a => a.Special == "Desecration").ToArray();
        Assert.Equal(count,exclusive.Length);
        Assert.DoesNotContain(exclusive,a => a.Id.Contains("Boots"));
        foreach (var mod in exclusive)
        {
            var tag = mod.Tags.First(t=>t!="str_dex_int_armour");
            var project = Project(catalog,["IncreasedLife5"],[mod.Id],tag:tag);
            foreach (var b in catalog.Craftable)
                Assert.Equal(mod.Tags.Contains(b.Tags[0]),catalog.Evaluate(project.Target with { BaseId=b.Id,Level=100 },
                    checkingReveal:true).Status == PoolStatus.Eligible);
            Assert.Empty(planner.Plan(Project(catalog,["IncreasedLife5"],[mod.Id],64,tag)).Routes);
            Assert.Empty(planner.Plan(project with { Details = project.Details with { AllowReveals=false } }).Routes);
            Assert.Empty(planner.Plan(project with { Details = project.Details with { AllowOmens=false } }).Routes);
            var routes = planner.Plan(project).Routes;
            Assert.Equal(2,routes.Length);
            foreach (var route in routes)
            {
                var step = Assert.Single(route.Steps);
                Assert.False(Policy.Certain(step));
                Assert.Equal("Omen of Dextral Necromancy",step.Method.Omen);
                Assert.NotEqual("Gnawed Rib",step.Method.Currency);
                Assert.Contains(mod,step.Pool);
                var lab = new Sandbox(catalog,project);
                lab.Apply(route,mod,null);
                Assert.True(planner.Plan(lab.Current).Complete,mod.Id);
                lab.Undo();
                lab.Apply(route,step.Pool.First(a=>a.Natural),null);
                Assert.Empty(planner.Plan(lab.Current).Routes);
            }
        }
        var solo = exclusive.First(a => a.Tags.Contains("str_armour") &&
            !catalog.Mods.Values.Any(b => b.Natural && b.Groups.Intersect(a.Groups).Any()));
        var start = Project(catalog,[],[solo.Id]);
        var fromScratch = planner.Plan(start with { Details = start.Details with { Current = null } });
        Assert.Contains(fromScratch.Routes,r => r.Fresh && r.Steps.Length == 3 && r.Steps[^1].Method.Reveals);
        var goal = exclusive[0].Id;
        Assert.Empty(planner.Plan(Project(catalog,["IncreasedLife5"],[goal,exclusive[1].Id])).Routes);
        var combined = Project(catalog,["IncreasedLife5","FireResist5"],["AlloyLocalWardIncreasePercent1",goal]);
        Assert.Contains(planner.Plan(combined).Routes,r=>r.Steps.First().Method.Currency=="Sovereign Alloy" && r.Steps.Last().Method.Reveals);
    }

    [Theory]
    [InlineData("BodyArmour")]
    [InlineData("Helmet")]
    [InlineData("Gloves")]
    [InlineData("Boots")]
    public void ReforgeRequiresConsentAndPermanentlyReplacesOnlyTheMarkedRoll(string name)
    {
        var catalog = new BootCatalog(slot: Enum.Parse<ArmourSlot>(name));
        var planner = new RoutePlanner(catalog);
        var project = Project(catalog,["IncreasedLife5","FireResist5"],["ColdResist6"]);
        var before = project.Details.Current!.Item;
        CraftRoute[] Forges(CraftProject p) => planner.Plan(p).Routes.Where(r => r.Steps[0].Method.MarkedId != null).ToArray();
        var routes = Forges(project);
        Assert.Equal(2,routes.Length);
        Assert.DoesNotContain(routes,r => r.Steps[0].Method.Currency=="Scarlet Hide");
        Assert.Empty(Forges(project with { Details=project.Details with { AllowRemoval=false } }));
        Assert.Empty(Forges(project with { Details=project.Details with { AllowTiered=false } }));
        Assert.Empty(Forges(project with { Details=project.Details with { Locks=[before.Rows[0]] } }));
        Assert.Equal(3,Forges(Project(catalog,["IncreasedLife5","FireResist5"],["ColdResist6"],64)).Length);
        var pool = catalog.Mods.Values.Where(a => a.Natural && a.Level <= 82 && a.Tags.Contains("str_armour")).ToArray();
        var model = new OddsModel(pool,catalog.Mods,project.Target.Mods,[],pool.ToDictionary(a=>a.Id,_=>1),_=>1,null,
            extras:new(82,_=>1,planner.AllowedForges(project.Details,82),false,[],false,false,Batch:false));
        var root = model.Encode("Rare",before.Rows.Select(r=>catalog.Mods[r.Mod!]),new HashSet<string>(),root:true);
        var moves = model.Moves(root).ToArray();
        foreach (var route in routes)
        {
            var step = Assert.Single(route.Steps);
            Assert.Equal("FireResist5",step.Method.MarkedId);
            var move = Assert.Single(moves,m=>m.Action == step.Method);
            Assert.Equal(1,move.Branches.Sum(b=>b.Chance!.Value),12);
            Assert.Equal(1.0/step.AfterLoss![step.Roll.Id].Length,
                move.Branches.Where(b=>model.Targets(b.State)==1).Sum(b=>b.Chance!.Value),12);
            Assert.All(step.AfterLoss![step.Roll.Id],m=>Assert.Equal("suffix",m.Side));
            var lab = new Sandbox(catalog,project);
            lab.Apply(route,step.Roll,step.Gain);
            Assert.True(planner.Plan(lab.Current).Complete);
            var after = lab.Current.Details.Current!.Item;
            Assert.Equal("ColdResist6",Assert.Single(after.Rows,r=>r.Fractured).Mod);
            var unsealed = after with { Rows=after.Rows.Select(r=>r.Fractured ? r with { Header="{ Suffix Modifier }" } : r).ToArray() };
            Assert.NotNull(RoutePlanner.Compare(before,unsealed,step,false,project.Target.Mods).Pause);
            lab.Undo();
            lab.Apply(route,step.Roll,step.AfterLoss[step.Roll.Id].First(m=>m.Id!=step.Gain!.Id));
            Assert.Empty(Forges(lab.Current));
            Assert.StartsWith("Miss",lab.Current.Details.LastOutcome);
        }
        var prefix = Project(catalog,["FireResist5"],["IncreasedLife5"],64);
        var rib = Assert.Single(planner.Plan(prefix).Routes,r=>r.Steps[0].Method.Currency=="Gnawed Rib");
        Assert.Equal("Omen of Sinistral Necromancy",rib.Steps[0].Method.Omen);
        var branch = new Sandbox(catalog,prefix);
        branch.Apply(rib,rib.Steps[0].Roll,null);
        Assert.True(planner.Plan(branch.Current).Complete);
    }
}
