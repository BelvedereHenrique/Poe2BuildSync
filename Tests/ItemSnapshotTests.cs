using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class ItemSnapshotTests
{
    internal const string Amulet="""
        Item Class: Amulets
        Rarity: Rare
        Entropy Braid
        Azure Amulet
        --------
        Item Level: 81
        --------
        { Implicit Modifier — Mana }
        30(20-30)% increased Mana Regeneration Rate
        --------
        { Prefix Modifier "Gentian" (Tier: 6) — Mana }
        +97(90-104) to maximum Mana
        { Prefix Modifier "Steady" (Tier: 3) — Attack }
        +209(168-236) to Accuracy Rating
        { Suffix Modifier "of Expertise" (Tier: 4) — Caster, Speed }
        16(15-16)% increased Cast Speed
        { Suffix Modifier "of Dueling" (Tier: 2) — Attack }
        +2 to Level of all Melee Skills
        { Suffix Modifier "of the Leviathan" (Tier: 2) — Attribute }
        +29(28-30) to Strength
        """;

    [Fact]
    public void CopiedTiersRemainSeparateFromRangePosition()
    {
        var item=ItemSnapshot.Parse(Amulet)!;
        Assert.Equal(6,item.Affixes.Length);
        Assert.Equal("Implicit",item.Affixes[0].Source);
        var mana=item.Affixes[1];
        Assert.Equal(6,mana.Tier);
        Assert.Equal(.5m,Assert.Single(mana.Rolls).Fraction(false));
        Assert.Null(mana.Catalog);
        Assert.Empty(item.Affixes[4].Rolls);
        var boots=ItemSnapshot.Parse(InspectionTests.Boots.Replace("Item Level: 82","Item Level: 80"))!;
        Assert.Contains("Corrupted",boots.Item.States);
        Assert.Equal(3,boots.Affixes.Length);
        Assert.Equal(2,boots.Affixes[2].Rolls.Length);
        var speed=boots.Affixes[1].Catalog!;
        Assert.Equal(2,speed.Tier);
        Assert.Equal(65,speed.Required);
        Assert.Equal(30,Assert.Single(speed.AtLevel).High);
        Assert.Equal(35,Assert.Single(speed.AllTiers).High);
    }

    [Fact]
    public void RollsKeepSignsAndNeverGuessMissingOrConflictingBounds()
    {
        Assert.Equal(.8m,InspectRoll.Create(12,20,10).Fraction(true));
        Assert.Equal(.5m,Assert.Single(InspectRoll.Read("-2.5(-3--2)%")).Fraction(false));
        Assert.Equal(.8m,Assert.Single(InspectRoll.Read("-12(10-20)%")).Fraction(false));
        Assert.True(InspectRoll.Create(8,10,12).Conflict);
        Assert.Null(InspectRoll.Create(8,10,12).Fraction(false));
        Assert.Null(InspectRoll.Create(3,3,3).Fraction(false));
        Assert.Empty(InspectRoll.Read("10% increased effect"));
    }

    [Fact]
    public void WeaponSheetDamageUsesOnlyDisplayedProperties()
    {
        const string weapon="""
            Item Class: Bows
            Rarity: Rare
            Test Arc
            Shortbow
            --------
            Physical Damage: 20-40 (augmented)
            Elemental Damage: 1-3, 10-14 (augmented)
            Chaos Damage: 1-3
            Attacks per Second: 1.50
            --------
            Item Level: 79
            --------
            { Fractured Prefix Modifier "Test" (Tier: 2) }
            Adds 5(3-6) to 8(7-10) Fire Damage
            """;
        var item=ItemSnapshot.Parse(weapon)!;
        Assert.Contains("Physical DPS  45",item.Stats);
        Assert.Contains("Elemental DPS  21",item.Stats);
        Assert.Contains("Chaos DPS  3",item.Stats);
        Assert.Equal(2,Assert.Single(item.Affixes).Rolls.Length);
        Assert.DoesNotContain(ItemSnapshot.Parse(weapon.Replace("Attacks per Second: 1.50",""))!.Stats,s=>s.Contains("DPS"));
    }

    [Fact]
    public void PinRequiresConfirmationAndFailedReadsKeepLastSuccess()
    {
        var s=new InspectSession();
        s.Read(Amulet);
        s.TogglePin();
        var original=s.Current;
        s.Read(null);
        Assert.Same(original,s.Current);
        Assert.NotNull(s.Notice);
        s.Read(InspectionTests.Boots);
        s.Accept(true);
        Assert.Same(original,s.Current);
        s.Keep();
        s.Read(Amulet.Replace("+97(","+99("));
        Assert.Same(original,s.Current);
        s.Accept(true);
        Assert.Contains("99",Assert.Single(s.Changes));
        Assert.Null(s.Pending);
        Assert.DoesNotContain(s.Current!.Affixes,a=>a.Text.StartsWith("+97"));
        s.Clear();
        Assert.Null(s.Current);
        Assert.False(s.Pinned);
    }

    [Fact]
    public void DelayedCopyCannotReplaceNewerItemOrCrossAProfileSwitch()
    {
        var session=new InspectSession();
        var first=session.Revision;
        session.Read(Amulet);
        Assert.False(session.CompleteCopy(first,InspectionTests.Boots));
        Assert.Equal("Entropy Braid",session.Current!.Name);
        session.TogglePin();
        var pending=session.Revision;
        session.Clear();
        Assert.False(session.CompleteCopy(pending,Amulet));
        Assert.Null(session.Current);
        Assert.Null(session.Pending);
    }

    [Fact]
    public void JewelInstructionsAndTabletUsageAreHandledOnce()
    {
        var jewel=ItemSnapshot.Parse("Item Class: Jewels\nRarity: Rare\nSol Eye\nSapphire\n--------\nItem Level: 80\n--------\n4% increased Cast Speed\n--------\nPlace into an allocated Jewel Socket on the Passive Skill Tree.")!;
        Assert.Null(Assert.Single(jewel.Affixes).Side);
        var tablet=ItemSnapshot.Parse("Item Class: Tablets\nRarity: Rare\nBlight\nRitual Tablet\n--------\nItem Level: 80\n--------\nAdds Ritual Altars to a Map\n10 uses remaining\n--------\nMap contains 3 additional Rare Chests")!;
        Assert.Equal(2,tablet.Affixes.Length);
        Assert.Contains("10 uses",tablet.Affixes[0].Text);
    }
}
