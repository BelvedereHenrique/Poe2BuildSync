using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class InspectDataTests
{
    internal const string Quill="""
        Item Class: Bows
        Rarity: Unique
        Quill Rain
        Shortbow
        --------
        Physical Damage: 7-14
        Attacks per Second: 2.50
        --------
        Item Level: 78
        --------
        { Unique Modifier }
        100% increased Attack Speed
        { Unique Modifier }
        +20(10-20) to Dexterity
        { Unique Modifier }
        75(50-100)% increased Arrow Speed
        { Unique Modifier }
        40% less Attack Damage
        """;
    private static InspectData Data => InspectData.Current;
    private static UniqueRollSummary Summary(string raw) =>
        UniqueRollSummary.Measure(ItemSnapshot.Parse(raw)!.Affixes,UniqueRollSummary.Lower);

    [Fact]
    public void DropRequiresExactNameAndBaseAndIsIndependentOfRolls()
    {
        var item=ItemSnapshot.Parse(Quill)!;
        Assert.Equal("Drop tier T2",Data.Drop(item)!.Label);
        Assert.Null(Data.Drop(ItemSnapshot.Parse(Quill.Replace("Shortbow","Runeforged Shortbow"))!));
        Assert.Null(Data.Drop(ItemSnapshot.Parse(Quill.Replace("Quill Rain","Quill Rain II"))!));
        Assert.Null(Data.Drop(ItemSnapshot.Parse(Quill.Replace("Unique","Rare"))!));
        Assert.Equal(new UniqueRollSummary(.75m,2,2,0),Summary(Quill));
        Assert.Equal(new UniqueRollSummary(.75m,2,3,0),Summary(Quill+"\n{ Unique Modifier }\n5(1-10)% chance to explode"));
        Assert.True(UniqueRollSummary.Lower(item.Affixes.Last()));
        Assert.Equal(1,Summary(Quill.Replace("75(50-100)","150(50-100)")).Scored);
        Assert.Equal(3,Summary(Quill.Replace("\r","").Replace("{ Unique Modifier }\n","").Replace("(10-20)","")).Unknown);
    }

    [Fact]
    public void ComponentsShareOneVoteAndFixedTextNeverScores()
    {
        const string sword="""
            Item Class: One Hand Swords
            Rarity: Unique
            Greentusk
            Sanctuary Sword
            --------
            Item Level: 81
            --------
            { Unique Modifier }
            Adds 8(8-12) to 20(14-20) Physical Damage
            { Unique Modifier }
            15(10-15)% increased Attack Speed
            { Unique Modifier }
            Engage applies Parried on Hit while in Off-hand
            Hits do not remove the Parried Debuff while in your Main Hand
            All Hits count as Consuming the Parried Debuff while in your Main Hand
            """;
        Assert.Equal(new UniqueRollSummary(.75m,2,2,0),Summary(sword));
        Assert.Equal("Global",Data.Drop(ItemSnapshot.Parse(sword)!)!.Label);
        const string shield="""
            Item Class: Shields
            Rarity: Unique
            Redblade Banner
            Heraldric Tower Shield
            --------
            Item Level: 82
            --------
            { Unique Modifier }
            Gain Redblade Ferocity for 8 seconds when your Warcry counts at least 20 Power
            """;
        Assert.Equal(new UniqueRollSummary(null,0,0,0),Summary(shield));
    }

    [Fact]
    public void OnlyEquivalentBasesCompeteWithSeparateMetricsAndAllTies()
    {
        var a=new EquipmentBase("Boots","A",10,70,0,80);
        var b=a with { Name="B",Shield=100 };
        var c=a with { Name="C",Armour=0,Shield=200 };
        var metrics=a.Compare([a,b,c,a with { Class="Helmets",Armour=200 }]);
        Assert.Equal(2,metrics.Length);
        Assert.Equal(1m,metrics[0].Fraction);
        Assert.Equal(new[]{"A","B"},metrics[0].Leaders);
        Assert.Equal(.8m,metrics[1].Fraction);
        Assert.Empty(a.Compare([c]));
        var fast=new EquipmentBase("Bows","Fast",1,Min:10,Max:20,Time:500,Crit:500);
        var slow=fast with { Name="Heavy",Min=30,Max=50,Time=1000 };
        var result=fast.Compare([fast,slow]);
        Assert.Equal("Fast",Assert.Single(result[1].Leaders));
        Assert.Equal("Heavy",Assert.Single(result[3].Leaders));
    }

    [Fact]
    public void SnapshotTotalsNeverAlterBaseRank()
    {
        var normal=Data.BaseOf(ItemSnapshot.Parse(Quill)!)!;
        Assert.Equal(1.25m,normal.Compare(Data.Equipment)[1].Value);
        Assert.Equal(normal,Data.BaseOf(ItemSnapshot.Parse(Quill.Replace("7-14","100-400"))!));
        Assert.Null(Data.BaseOf(ItemSnapshot.Parse(Quill.Replace("Shortbow","Runeforged Shortbow"))!));
        Assert.Null(Data.BaseOf(ItemSnapshot.Parse(ItemSnapshotTests.Amulet)!));
        Assert.All(Data.Equipment,b=>Assert.All(b.Compare(Data.Equipment),m=>Assert.InRange(m.Fraction,0m,1m)));
        Assert.Equal(new[]{14,16,18,20},Data.Iron.Select(r=>r.Armour));
    }
}
