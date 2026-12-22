using Poe2BuildSync.Crafting;
using System.IO;
using System.Text.Json;
using Xunit;

namespace Poe2BuildSync.Tests;

public class LabTests
{
    private readonly BootCatalog catalog = new();
    private const string BaseId = "FourBootsInt6Endgame";
    private CraftProject Project() => new(Guid.NewGuid(),Guid.Empty,"Lab",new(catalog.Version,BaseId,82,["IncreasedLife7"]))
    {
        Details = new(new(Guid.NewGuid(),DateTimeOffset.UtcNow,BaseId,
            new("test","Magic","Sekhema Sandals",82,[],[],[],
                [new("Prefix","30% increased Movement Speed","{ Prefix Modifier (Tier: 2) }","MovementVelocity5")])))
    };

    [Fact]
    public void BudgetTreeAgreesWithIndependentFixtureAndSeededTrials()
    {
        var policy = new Policy(new() { [0] = [new("repeat",1,
            [new(.25m,Policy.Won),new(.5m,0),new(.25m,Policy.Destroyed,true)])] });
        Assert.Equal(new Forecast(.375m,.375m,.25m,.375m,1.5m),policy.Solve(2,3));
        var trials = policy.Sample(2,3,100000,630);
        Assert.InRange(trials.Success,.369,.381);
        Assert.InRange(trials.Destroyed,.369,.381);
        Assert.InRange(trials.Exhausted,.244,.256);
        Assert.InRange(trials.Mean,1.49,1.51);
        Assert.Equal(2,trials.P90);
        Assert.True(trials.Low < trials.Success && trials.High > trials.Success);
    }

    [Fact]
    public void StateChangingMissConsumesOmenBeforeNewDecision()
    {
        var policy = new Policy(new() {
            [0] = [new("orb and omen",2,[new(.4m,Policy.Won),new(.6m,1)]),
                new("alternate",2,[new(.5m,Policy.Won),new(.5m,Policy.Stopped)])],
            [1] = [new("repair",1,[new(1,Policy.Won)])] });
        Assert.Equal(.5m,policy.Solve(2,2).Success);
        Assert.Equal(1,policy.Solve(3,2).Success);
        Assert.Equal(2.6m,policy.Solve(3,2).Spend);
        Assert.Throws<InvalidDataException>(()=>new Policy(new() {
            [0] = [new("incomplete",1,[new(.5m,Policy.Won)])] }).Solve(1,1));
    }

    private ExchangeHour Sample()
    {
        var hour = ExchangeHour.LastHour;
        var ids = catalog.Rules.MarketIds.ToDictionary(p=>p.Value,p=>p.Key);
        var a = ids["Exalted Orb"];
        var b = ids["Divine Orb"];
        var data = JsonSerializer.SerializeToUtf8Bytes(new { next_change_id=hour+3600, markets=new[] {
            new { league="Test",market_id=b+"|"+a,market_pair=new[]{b,a},volume_traded=new Dictionary<string,int>{{a,800},{b,4}} } } });
        return ExchangeHour.Parse(data,hour,catalog.Rules.MarketIds);
    }

    [Fact]
    public void MarketDirectionThinMarketsMissingInputsAndLeagueIsolation()
    {
        var snapshot = Sample();
        Assert.Equal(200,snapshot.Rate("Test","Divine Orb","Exalted Orb",out _));
        Assert.Equal(.005m,snapshot.Rate("Test","Exalted Orb","Divine Orb",out _));
        Assert.Null(snapshot.Rate("Other","Divine Orb","Exalted Orb",out _));
        snapshot.Markets["Test"].Add(new("Chaos Orb","Divine Orb",100,1));
        Assert.Null(snapshot.Rate("Test","Chaos Orb","Divine Orb",out var thin));
        Assert.Equal("thin market",thin);
        var quote = Quote.Price([new("Exalted Orb",2),new("No quote",1)],snapshot,"Test","Divine Orb");
        Assert.Null(quote.Total);
        Assert.Equal(.01m,quote.Known);
        Assert.Single(quote.Missing);
        Assert.Contains("Greater Essence of the Body",catalog.Rules.MarketIds.Values);
    }

    [Fact]
    public void CachedSnapshotReopensOfflineAndSpentRatesStayFixed()
    {
        var path = Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".db");
        try
        {
            var store = new ProjectStore(path);
            store.Cache(Sample());
            var reopened = new ProjectStore(path);
            Assert.Equal(200,reopened.Latest()!.Rate("Test","Divine Orb","Exalted Orb",out _));
            var p = Project();
            var lab = new LabSettings("Test",3);
            p = store.Save(Guid.Empty,p with { Details = p.Details with { Lab = lab with { League = "Previous league" } } });
            p = store.Save(Guid.Empty,p with { Details = p.Details with {
                Current = p.Details.Current! with { Id = Guid.NewGuid() } } });
            var attempt = Assert.Single(store.History(Guid.Empty,p.Id));
            Assert.Null(Quote.Confirmed([attempt],lab));
            Assert.True(store.Record(Guid.Empty,p.Id,attempt.Id,null,[new("Exalted Orb",20)],lab.League));
            store.Cache(new(ExchangeHour.LastHour+3600,new() { ["Test"]=[new("Divine Orb","Exalted Orb",4,400)] }));
            Assert.Equal(.1m,Quote.Confirmed(reopened.History(Guid.Empty,p.Id),lab with { Display="Chaos Orb" }));
            Assert.Null(Quote.Confirmed(reopened.History(Guid.Empty,p.Id),lab with { League="Other" }));
            var recorded = Assert.Single(reopened.History(Guid.Empty,p.Id));
            Assert.True(store.Record(Guid.Empty,p.Id,attempt.Id,recorded.Confirmation,[new("Exalted Orb",40)],"Other"));
            Assert.Equal(.2m,Quote.Confirmed(reopened.History(Guid.Empty,p.Id),lab));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void OnlyVerifiedDistributionsCanEnterForecast()
    {
        var p = Project();
        var routes = new RoutePlanner(catalog).Plan(p).Routes;
        var essence = routes.First();
        var snapshot = Sample();
        snapshot.Markets["Test"].Add(new("Greater Essence of the Body","Divine Orb",100,5));
        var settings = new LabSettings("Test",1);
        var policy = Policy.For(essence,settings,snapshot)!;
        Assert.Equal(0,policy.Solve(49999,1).Success);
        Assert.Equal(1,policy.Solve(50000,1).Success);
        Assert.Null(Policy.For(essence,settings,null));
        Assert.Null(Policy.For(essence,settings,snapshot with { Hour = snapshot.Hour-3600 }));
        Assert.Null(Policy.For(routes.Single(r=>r.Steps[0].Method == BootActions.Regal),settings,snapshot));
        var sandbox = new Sandbox(catalog,p);
        sandbox.Apply(essence,essence.Steps[0].Roll,null);
        Assert.True(new RoutePlanner(catalog).Plan(sandbox.Current).Complete);
        sandbox.Undo();
        Assert.Same(p,sandbox.Current);
        Assert.Empty(sandbox.Used);
    }

    [Fact]
    public void OptionalExchangeCaptureMatchesKnownDirectVolume()
    {
        if (Environment.GetEnvironmentVariable("POE2_EXCHANGE_CAPTURE") is not string path) return;
        var input = File.ReadAllBytes(path);
        using var root = JsonDocument.Parse(input);
        var hour = root.RootElement.GetProperty("next_change_id").GetInt64()-3600;
        var prices = ExchangeHour.Parse(input,hour,catalog.Rules.MarketIds);
        var sample = prices.Markets.First(m => m.Value.Any(p =>
            p.A == "Divine Orb" && p.B == "Exalted Orb" && p.UnitsA > 1 && p.UnitsB > 1));
        var pair = sample.Value.Single(p=>p.A == "Divine Orb" && p.B == "Exalted Orb");
        Assert.Equal((decimal)pair.UnitsB / pair.UnitsA,prices.Rate(sample.Key,pair.A,pair.B,out _));
    }

    [Fact]
    public void VirtualMultiDrawRebuildsPoolAndConsumesOneAction()
    {
        var p = Project();
        p = p with { Target = p.Target with { Mods = ["IncreasedLife7","ColdResist8","Intelligence8","MovementVelocity5"] },
            Details = p.Details with { AllowBatch=true, Current=p.Details.Current! with
                { Item=p.Details.Current.Item with { Rows=[],Rarity="Normal" } } } };
        var planner = new RoutePlanner(catalog);
        var route = planner.Plan(p).Routes.Single(r=>r.Steps[0].Method.Draws == 4);
        var first = catalog.Mods["IncreasedLife6"];
        var pool = planner.NextDraw(p.Details.Current!.Item,route.Steps[0],[first]);
        Assert.DoesNotContain(pool,a=>a.Id == "IncreasedLife7");
        var branch = new Sandbox(catalog,p);
        Assert.Throws<InvalidOperationException>(()=>branch.Apply(route,catalog.Mods["IncreasedLife7"],null,
            [first,catalog.Mods["ColdResist8"],catalog.Mods["Intelligence8"]]));
        branch.Apply(route,catalog.Mods["MovementVelocity5"],null,
            [first,catalog.Mods["ColdResist8"],catalog.Mods["Intelligence8"]]);
        Assert.Equal("Orb of Alchemy",Assert.Single(branch.Used));
        Assert.Contains("Miss",branch.Current.Details.LastOutcome);
        Assert.False(planner.Plan(branch.Current).Complete);
        branch.Undo();
        Assert.Same(p,branch.Current);
    }

    [Fact]
    public void FinishedListingRequiresExactEvidence()
    {
        const string listing = "Item Class: Boots\nRarity: Rare\nExample\nSekhema Sandals\n--------\nItem Level: 82\n--------\n{ Prefix Modifier (Tier: 3) }\n+109(100-119) to maximum Life";
        Assert.Contains("Sekhema",Listing.Verify(catalog,Project(),listing));
        Assert.Throws<InvalidDataException>(()=>Listing.Verify(catalog,Project(),listing.Replace("Tier: 3","Tier: 2")));
        Assert.Throws<InvalidDataException>(()=>Listing.Verify(catalog,Project(),listing+"\n--------\nCorrupted"));
    }
}
