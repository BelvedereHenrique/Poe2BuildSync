using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class CraftPotentialTests
{
    internal const string Boots="""
        Item Class: Boots
        Rarity: Rare
        Spirit Trail
        Sekhema Sandals
        --------
        Energy Shield: 180
        --------
        Sockets: S S
        --------
        Item Level: 81
        --------
        { Implicit Modifier — Speed }
        5% increased Movement Speed
        --------
        { Rune Modifier }
        +12% to Cold Resistance
        --------
        { Prefix Modifier "Cheetah's" (Tier: 2) — Speed }
        30% increased Movement Speed
        """;
    private const string Tablet="""
        Item Class: Tablets
        Rarity: Rare
        Legendary Judgment
        Ritual Tablet
        --------
        Item Level: 80
        --------
        Adds Ritual Altars to a Map
        10 uses remaining
        --------
        Map contains 3 additional Rare Chests
        Map contains an additional Shrine
        """;

    [Fact]
    public void AmuletUsesTwoOfThreePrefixesAndHasNoSuffixSpace()
    {
        var potential=ItemSnapshot.Parse(ItemSnapshotTests.Amulet)!.Potential!;
        Assert.Equal("2 prefixes · 3 suffixes · 1 prefix open",potential.Summary);
        Assert.Equal(1,potential.OpenPrefixes);
        Assert.Equal(0,potential.OpenSuffixes);
        Assert.Empty(potential.Additions);
        Assert.NotNull(potential.PoolNote);
    }

    [Theory]
    [InlineData("Corrupted")]
    [InlineData("Mirrored")]
    [InlineData("Sanctified")]
    [InlineData("Unidentified")]
    [InlineData("Unmodifiable")]
    public void LockedStatesHideAllAvailableSlots(string state)
    {
        var potential=ItemSnapshot.Parse(Boots+"\n--------\n"+state)!.Potential!;
        Assert.Contains(state,potential.Block);
        Assert.Equal(0,potential.OpenPrefixes);
        Assert.Empty(potential.Additions);
    }

    [Fact]
    public void TwoByTwoJewelCountsFracturedHybridOnce()
    {
        const string jewel="""
            Item Class: Jewels
            Rarity: Rare
            Sol Eye
            Sapphire
            --------
            Item Level: 80
            --------
            { Fractured Prefix Modifier "Example" (Tier: 1) }
            10% increased Damage with Daggers
            17% increased maximum Energy Shield
            { Suffix Modifier "of Test" (Tier: 1) }
            Recover 2% of maximum Mana on Kill
            { Suffix Modifier "of Casting" (Tier: 1) }
            4% increased Cast Speed
            """;
        var result=ItemSnapshot.Parse(jewel)!.Potential!;
        Assert.Equal(1,result.Prefixes);
        Assert.Equal(1,result.OpenPrefixes);
        Assert.Equal(2,result.Suffixes);
        Assert.Equal(0,result.OpenSuffixes);
        Assert.NotNull(ItemSnapshot.Parse(jewel.Replace("Sapphire","Unknown Jewel"))!.Potential!.Block);
    }

    [Fact]
    public void NaturalPoolRespectsTheLevelCutoffAndExcludesExistingFamilies()
    {
        var result=ItemSnapshot.Parse(Boots)!.Potential!;
        Assert.Equal(1,result.Prefixes);
        Assert.Equal(2,result.OpenPrefixes);
        var tier=Assert.Single(result.Limits);
        Assert.Equal(2,tier.Best);
        Assert.Equal(65,tier.Required);
        Assert.Equal(1,tier.NextTier);
        Assert.Equal(82,tier.NextLevel);
        Assert.NotEmpty(result.Additions);
        Assert.DoesNotContain(result.Additions,a=>a.Level>81 || a.Text.Contains("Movement Speed") ||
            a.Text.Contains("increased Armour"));
        var better=ItemSnapshot.Parse(Boots.Replace("Level: 81","Level: 82"))!.Potential!;
        Assert.Equal(1,Assert.Single(better.Limits).Best);
        Assert.Null(better.Limits[0].NextLevel);
    }

    [Fact]
    public void MagicBootsUseOneSlotPerSideAndFracturedModifiersCannotBeAddedAgain()
    {
        var magic=Boots.ReplaceLineEndings("\n").Replace("Rare","Magic")
            .Replace("Spirit Trail\nSekhema Sandals","Cheetah's Sekhema Sandals");
        var result=ItemSnapshot.Parse(magic)!.Potential!;
        Assert.Equal(0,result.OpenPrefixes);
        Assert.Equal(1,result.OpenSuffixes);
        Assert.NotEmpty(result.Additions);
        Assert.All(result.Additions,a=>Assert.Equal("suffix",a.Side));
        var fractured=ItemSnapshot.Parse(Boots.Replace("{ Prefix","{ Fractured Prefix"))!.Potential!;
        Assert.True(Assert.Single(fractured.Limits).Fractured);
        Assert.DoesNotContain(fractured.Additions,a=>a.Text.Contains("Movement Speed"));
    }

    [Fact]
    public void UnverifiedOrIncompleteRulesCannotOfferACraft()
    {
        var missing=ItemSnapshot.Parse(Boots,()=>null)!;
        Assert.All(missing.Affixes,a=>Assert.Null(a.Catalog));
        Assert.NotNull(missing.Potential!.Block);
        Assert.Empty(missing.Potential.Additions);
        var incomplete=ItemSnapshot.Parse(Boots+"\n--------\n+45 to an unknown attribute")!.Potential!;
        Assert.Contains("unresolved",incomplete.Block);
        Assert.Empty(incomplete.Additions);
        var altered=ItemSnapshot.Parse(ItemSnapshotTests.Amulet+"\n--------\n-1 Prefix Modifier allowed (implicit)")!;
        Assert.Contains("unverified",altered.Potential!.Block);
    }

    [Fact]
    public void TabletHonoursSideLimitsAndExclusiveShrineGroup()
    {
        var result=ItemSnapshot.Parse(Tablet)!.Potential!;
        Assert.Equal(1,result.OpenPrefixes);
        Assert.Equal(1,result.OpenSuffixes);
        Assert.Contains(result.Additions,a=>a.Text.Contains("Tribute"));
        Assert.DoesNotContain(result.Additions,a=>a.Text.Contains("Shrine") || a.Text.Contains("Rare Chests"));
        var conflict=ItemSnapshot.Parse(Tablet+"\nMap has 100% increased chance to contain Shrines")!.Potential!;
        Assert.NotNull(conflict.Block);
        Assert.Empty(conflict.Additions);
        var full=ItemSnapshot.Parse(Tablet+"\n32% increased Gold found in Map")!.Potential!;
        Assert.Equal(0,full.OpenPrefixes);
        Assert.DoesNotContain(full.Additions,a=>a.Side=="prefix");
    }
}
