using Poe2BuildSync.Crafting;
using Poe2BuildSync.Models;
using Poe2BuildSync.Services;
using System.Text.Json.Nodes;
using Xunit;
using System.IO;

namespace Poe2BuildSync.Tests;

public class InspectionTests
{
    internal const string Boots = """
        Item Class: Boots
        Rarity: Rare
        Spirit Trail
        Sekhema Sandals
        --------
        Quality: +20%
        Energy Shield: 180
        --------
        Requires: Level 80
        --------
        Sockets: S S
        --------
        Item Level: 82
        --------
        { Implicit Modifier — Speed }
        5% increased Movement Speed
        --------
        { Prefix Modifier "Cheetah's" (Tier: 2) — Speed }
        30% increased Movement Speed
        { Prefix Modifier "Example" — Defences }
        15(14-20)% increased Energy Shield
        +20(14-24) to Stun Threshold
        --------
        Corrupted
        """;

    private readonly BootCatalog _catalog = new();

    [Fact]
    public void VisibleWorkbenchScansDirectlyWithoutLeavingARequestForTheNextItem()
    {
        var gate = new ScanGate();
        var session = new ScanSession(Guid.NewGuid(), "League", Guid.NewGuid());
        Assert.Equal(session,gate.Take(session,session.Profile,10,craftingOpen:true));
        Assert.Null(gate.Take(session,session.Profile,11));
        Assert.Null(gate.Take(session,Guid.NewGuid(),12,craftingOpen:true));
        Assert.Equal(session,gate.Take(session,session.Profile,50000,craftingOpen:true));
    }

    [Fact]
    public void ScanGateIsSingleUseAndRejectsLateOrMisdirectedRequests()
    {
        var gate = new ScanGate();
        var session = new ScanSession(Guid.Empty, "League", null);
        gate.Arm(session, 100);
        Assert.Equal(session, gate.Take(session, Guid.Empty, 101));
        Assert.Null(gate.Take(session, Guid.Empty, 102));
        gate.Arm(session, 100);
        Assert.Null(gate.Take(session, Guid.Empty, 45100));
        gate.Arm(session, 100);
        Assert.Null(gate.Take(session, Guid.NewGuid(), 101));
        gate.Arm(session, 100);
        Assert.Null(gate.Take(session with { Draft = Guid.NewGuid() }, Guid.Empty, 101));
        gate.Arm(session, 100);
        Assert.Null(gate.Take(session with { League = "Another" }, Guid.Empty, 101));
        Assert.Null(gate.Take(session with { Tablets = true }, Guid.Empty, 101, craftingOpen:true));
        gate.Arm(session, 100);
        gate.Cancel();
        Assert.Null(gate.Take(session, Guid.Empty, 101));
    }

    [Fact]
    public void VersionOneUpgradeAndInterruptedSavePreservePreviousState()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        try
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False");
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = """
                CREATE TABLE Projects(profile TEXT,id TEXT,name TEXT,target TEXT,revision INTEGER,PRIMARY KEY(profile,id));
                CREATE TABLE LastProject(profile TEXT PRIMARY KEY,id TEXT);
                INSERT INTO Projects VALUES($p,$p,'Existing',$target,1);
                PRAGMA user_version=1;
                """;
            command.Parameters.AddWithValue("$p", Guid.Empty.ToString());
            command.Parameters.AddWithValue("$target", System.Text.Json.JsonSerializer.Serialize(
                new Target(_catalog.Version, null, null, ["MovementVelocity5"])));
            command.ExecuteNonQuery();
            var store = new ProjectStore(path);
            var project = Assert.Single(store.List(Guid.Empty));
            Assert.Null(project.Details.Current);
            command.CommandText = "CREATE TRIGGER interrupt BEFORE INSERT ON Observations BEGIN SELECT RAISE(ABORT,'interrupt'); END;";
            command.ExecuteNonQuery();
            var changed = project with { Details = new(new(Guid.NewGuid(), DateTimeOffset.UtcNow, "FourBootsInt6Endgame", InspectionReader.Parse(Boots))) };
            Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => store.Save(Guid.Empty, changed));
            var original = Assert.Single(store.List(Guid.Empty));
            Assert.Equal(1, original.Revision);
            Assert.Null(original.Details.Current);
            Assert.Equal("MovementVelocity5", Assert.Single(original.Target.Mods));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void HybridKeepsOneBlockAndImplicitDoesNotFillSlot()
    {
        var item = InspectionReader.Parse(Boots);
        Assert.Equal(Boots, item.Raw);
        Assert.Contains("Sockets: S S", item.Properties);
        Assert.Contains("Corrupted", item.Flags);
        Assert.Single(item.Requirements);
        Assert.Equal(3, item.Rows.Length);
        var basis = Assert.Single(InspectionReader.Bases(_catalog, item.Base));
        Affix[] Resolve(int index) => InspectionReader.Candidates(_catalog, item.Rows[index], basis, item.Level);
        Assert.Empty(Resolve(0));
        Assert.Equal("MovementVelocity5", Assert.Single(Resolve(1)).Id);
        Assert.Equal("LocalEnergyShieldAndStunThreshold2", Assert.Single(Resolve(2)).Id);
    }

    [Fact]
    public void NormalMagicAndAmbiguousBaseNames()
    {
        var item = InspectionReader.Parse("Item Class: Boots\nRarity: Normal\nPious Leggings\n--------\nItem Level: 65");
        Assert.Empty(item.Rows);
        var magic = InspectionReader.Parse("Item Class: Boots\nRarity: Magic\nFast Studded Boots of Ice\n--------\nItem Level: 74\n--------\n30% increased Movement Speed");
        // The catalog lists a second Studded Boots from the removed Cruel difficulty. The one that still drops wins.
        Assert.Equal("FourBootsDex4", Assert.Single(InspectionReader.Bases(_catalog, magic.Base, true)).Id);
        Assert.Equal("Unclassified", magic.Rows.Single().Source);
    }

    [Theory]
    [InlineData("Boots", "Rings")]
    [InlineData("Rare", "Unique")]
    [InlineData("Item Level: 82", "Item Level: 0")]
    [InlineData("Item Level: 82", "")]
    public void InvalidCopiesCannotReplaceObservations(string old, string replacement) =>
        Assert.Throws<InvalidDataException>(() => InspectionReader.Parse(Boots.Replace(old, replacement)));

    [Fact]
    public void GuidePreservesSourceAndRangeAmbiguity()
    {
        var variants = JsonNode.Parse("""
            [{"id":"v","equipment":{"boots":{"commonItem":{"name":"Sekhema Sandals","isUnique":false,
            "implicitDescriptions":[{"description":"30% increased Movement Speed"}],
            "explicitDescriptions":[{"description":"+(135-145) to maximum Life"},{"description":"Unverified effect"}]}}}}]
            """);
        var guide = Assert.Single(MobalyticsEquipment.ReadVariants(variants)["v"]);
        var rows = InspectionReader.GuideRows(guide);
        var basis = InspectionReader.Bases(_catalog, guide.Name).Single();
        Assert.Equal(guide.Modifiers, rows.Select(r => r.Text));
        Assert.Empty(InspectionReader.Candidates(_catalog, rows[0], basis, null));
        Assert.Equal(2, InspectionReader.Candidates(_catalog, rows[1], basis, null).Length);
        Assert.Empty(InspectionReader.Candidates(_catalog, rows[2], basis, null));
        Assert.All(InspectionReader.GuideRows(guide with { Sources = null }), r => Assert.Equal("Legacy", r.Source));
    }

    [Fact]
    public void ContradictoryHeaderAndUnverifiedSourceStayUnknown()
    {
        var basis = InspectionReader.Bases(_catalog, "Sekhema Sandals").Single();
        var copied = InspectionReader.Parse(Boots.Replace("Tier: 2", "Tier: 3"));
        Assert.Empty(InspectionReader.Candidates(_catalog, copied.Rows[1], basis, 82));
        var revealed = InspectionReader.Parse(Boots.Replace("Prefix Modifier", "Desecrated Prefix Modifier"));
        Assert.True(revealed.Rows[1].Desecrated);
        Assert.Equal("MovementVelocity5", Assert.Single(InspectionReader.Candidates(_catalog, revealed.Rows[1], basis, 82)).Id);
        var special = InspectionReader.Parse(Boots.Replace("Prefix Modifier", "Unrevealed Prefix Modifier"));
        Assert.Empty(InspectionReader.Candidates(_catalog, special.Rows[1], basis, 82));
        Assert.Equal("Special", special.Rows[1].Source);
    }

    [Fact]
    public void LocksIncludeRolledValuesAndTier()
    {
        var row = new Evidence("Prefix", "+142 to maximum Life", null, "IncreasedLife9");
        var details = new CraftDetails(Locks: [row]);
        var item = InspectionReader.Parse(Boots);
        Assert.False(details.LockLost(item with { Rows = [row] }));
        Assert.True(details.LockLost(item with { Rows = [row with { Text = "+143 to maximum Life" }] }));
        Assert.True(details.LockLost(item with { Rows = [row with { Mod = "IncreasedLife8" }] }));
        Assert.True(details.LockLost(item));
    }
}
