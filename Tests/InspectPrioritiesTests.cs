using Poe2BuildSync.Crafting;
using Poe2BuildSync.Models;
using System.Text.Json;
using Xunit;

namespace Poe2BuildSync.Tests;

public class InspectPrioritiesTests
{
    private static readonly ItemSnapshot Item=ItemSnapshot.Parse(ItemSnapshotTests.Amulet)!;
    private static readonly InspectAffix Mana=Item.Affixes[1];

    [Fact]
    public void NarrowRulesWinNeutralMasksResetInheritsAndUndoRestores()
    {
        var book=new InspectPriorities();
        var query=JsonSerializer.Serialize(Item.Item.Filters);
        Assert.True(book.Set(Item,Mana,"All","Avoid"));
        Assert.True(book.Set(Item,Mana,"Class","Prefer"));
        Assert.True(book.Set(Item,Mana,"Base","Neutral"));
        Assert.Equal("Neutral",book.Match(Item,Mana)!.Rule.Choice);
        var other=ItemSnapshot.Parse(Item.Raw.Replace("Azure Amulet","Gold Amulet"))!;
        Assert.Equal("Prefer",book.Match(other,Mana)!.Rule.Choice);
        var ring=ItemSnapshot.Parse(Item.Raw.Replace("Amulets","Rings").Replace("Azure Amulet","Gold Ring"))!;
        Assert.Equal("Avoid",book.Match(ring,Mana)!.Rule.Choice);
        Assert.Null(book.Match(Item,Mana with { Source="Implicit" }));
        Assert.True(book.Set(Item,Mana,"Base","Reset"));
        Assert.Equal("Prefer",book.Match(Item,Mana)!.Rule.Choice);
        book.Undo();
        Assert.Equal("Neutral",book.Match(Item,Mana)!.Rule.Choice);
        Assert.False(book.CanUndo);
        Assert.Equal(query,JsonSerializer.Serialize(Item.Item.Filters));
    }

    [Fact]
    public void PresetsSurviveSettingsRoundTripAndStayWithTheCharacter()
    {
        var profile=new CharacterProfile(Guid.NewGuid(),"One");
        var other=new CharacterProfile(Guid.NewGuid(),"Two");
        var book=new InspectPriorities();
        book.Use(profile.Priorities);
        Assert.True(book.AddPreset("Mana"));
        Assert.False(book.AddPreset(" mana "));
        Assert.False(book.AddPreset("  "));
        book.Set(Item,Mana,"Base","Prefer");
        book.Select("Default");
        Assert.Null(book.Match(Item,Mana));
        book.Select("Mana");
        Assert.Equal("Prefer",book.Match(Item,Mana)!.Rule.Choice);
        book.Use(other.Priorities);
        Assert.Null(book.Match(Item,Mana));
        Assert.False(book.CanUndo);
        var json=JsonSerializer.Serialize(profile);
        Assert.DoesNotContain("Entropy Braid",json);
        book.Use(JsonSerializer.Deserialize<CharacterProfile>(json)!.Priorities);
        Assert.Equal("Mana",book.Active);
        Assert.Equal("Prefer",book.Match(Item,Mana)!.Rule.Choice);
    }

    [Fact]
    public void RuleThresholdsUseSignedValuesRegardlessOfBarDirection()
    {
        var book=new InspectPriorities();
        book.Set(Item,Mana,"All","Prefer",98);
        Assert.False(book.Match(Item,Mana)!.Active);
        var improved=ItemSnapshot.Parse(Item.Raw.Replace("+97(","+99("))!;
        Assert.True(book.Match(improved,improved.Affixes[1])!.Active);
        book.Set(Item,Mana,"Base","Avoid",97,true);
        Assert.True(book.Match(Item,Mana)!.Active);
        Assert.False(book.Match(improved,improved.Affixes[1])!.Active);
        Assert.False(book.Set(Item,Item.Affixes[4],"Base","Prefer",1));
        var negative=Mana with { Rolls=[InspectRoll.Create(-10,-20,-5)] };
        book.Set(Item,negative,"Base","Prefer",-11,true);
        Assert.False(book.Match(Item,negative)!.Active);
    }

    [Fact]
    public void UnknownVersionsAndUnresolvedMagicBasesNeverInheritByGuessing()
    {
        var prefs=new ModifierPreferences { Version=5 };
        var book=new InspectPriorities();
        book.Use(prefs);
        Assert.True(book.HasUnknownRules);
        Assert.False(book.Set(Item,Mana,"Class","Prefer"));
        Assert.Null(book.Match(Item,Mana));
        book.Use(new());
        var magic=ItemSnapshot.Parse("Item Class: Amulets\nRarity: Magic\nWise Azure Amulet\n--------\nItem Level: 80\n--------\n+97 to maximum Mana")!;
        Assert.Null(magic.PriorityBase);
        Assert.False(book.Set(magic,magic.Affixes[0],"Base","Prefer"));
        Assert.True(book.Set(magic,magic.Affixes[0],"Class","Prefer"));
    }
}
