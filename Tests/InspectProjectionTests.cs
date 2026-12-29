using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class InspectProjectionTests
{
    internal const string Helmet="""
        Item Class: Helmets
        Rarity: Rare
        Beast Keep
        Warmonger Greathelm
        --------
        Armour: 752 (augmented)
        --------
        Sockets: S
        --------
        Item Level: 79
        --------
        { Prefix Modifier "Test" (Tier: 1) }
        99(90-100)% increased Armour
        { Prefix Modifier "Test" (Tier: 7) }
        +53(51-60) to Armour
        """;
    private static InspectProjection Read(string raw,int grade=2)
    {
        var item=ItemSnapshot.Parse(raw)!;
        var data=InspectData.Current;
        return InspectProjection.Create(item,data.BaseOf(item),data.Iron[grade])!;
    }

    [Fact]
    public void RemovesExistingLocalPercentBeforeAddingTheNewOne()
    {
        Assert.Equal(180m,InspectProjection.Simulate(165,10,50,20,0,0));
        Assert.Equal(202m,InspectProjection.Simulate(165,10,50,20,18,0));
        var before=Read(Helmet);
        Assert.Equal(new ProjectionRow("Armour",752,903,984),Assert.Single(before.Rows));
        const string rune="\n--------\n{ Rune Modifier }\n16% increased Armour, Evasion and Energy Shield";
        var after=Read(Helmet.Replace("752","813")+rune);
        Assert.Contains("Replace Iron Rune",after.Action);
        Assert.Equal(984m,Assert.Single(after.Rows).WithRune);
        Assert.Null(Read(Helmet+rune+rune).Action);
        Assert.Null(Read(Helmet+rune.Replace("16%","32%")).Action);
    }

    [Fact]
    public void AvoidsDowngradesAndUnsupportedScenarios()
    {
        var high=Read(Helmet.Replace("Armour: 752","Quality: +23%\nArmour: 925"));
        Assert.Equal(23m,high.Target);
        Assert.Equal(925m,high.Rows.Single().Quality);
        Assert.Null(Read(Helmet.Replace("Sockets: S","")).Rows.Single().WithRune);
        Assert.Null(Read(Helmet.Replace("752","632")).Action);
        Assert.Null(Read(Helmet+"\n--------\nCorrupted").Action);
        Assert.Null(Read(CraftPotentialTests.Boots).Action);
        Assert.Empty(Read(Helmet.Replace("Armour:","Quality (Physical): +7%\nArmour:")).Rows);
        Assert.Empty(Read(InspectDataTests.Quill).Rows);
    }

    [Fact]
    public void HybridDefencesStaySeparate()
    {
        const string raw="""
            Item Class: Body Armours
            Rarity: Rare
            New Start
            Pilgrim Vestments
            --------
            Armour: 50
            Energy Shield: 16
            --------
            Sockets: S S
            --------
            Item Level: 80
            --------
            100% increased Armour
            """;
        var rows=Read(raw).Rows;
        Assert.Contains(new ProjectionRow("Armour",50,60,65),rows);
        Assert.Contains(new ProjectionRow("Energy Shield",16,19,23),rows);
    }

    [Fact]
    public void AppliesOnlyPhysicalBonusesBeforeAveragingAndScalingByAttackSpeed()
    {
        const string raw="""
            Item Class: Daggers
            Rarity: Rare
            Skull Hunger
            Ornate Knife
            --------
            Physical Damage: 41-107 (augmented)
            Elemental Damage: 1-200
            Attacks per Second: 1.60
            --------
            Sockets: S
            --------
            Item Level: 79
            --------
            { Prefix Modifier "Test" (Tier: 3) }
            Adds 24(16-24) to 39(28-42) Physical Damage
            """;
        Assert.Equal(new ProjectionRow("Physical DPS",118.4m,141.6m,168m),Read(raw).Rows.Single());
    }
}
