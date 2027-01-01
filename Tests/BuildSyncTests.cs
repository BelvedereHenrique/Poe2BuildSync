using System.IO;
using Poe2BuildSync.Models;
using Poe2BuildSync.Services;
using Xunit;

namespace Poe2BuildSync.Tests;

public sealed class BuildSyncTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("waymark-sync-");
    private readonly BuildRegistration _build = new() { Name = "Monk", RootFiles = ["Monk - One.build"] };
    private string Planner => Path.Combine(_root.FullName, "BuildPlanner");
    private string Existing => Path.Combine(Planner, "Monk - One.build");

    public BuildSyncTests()
    {
        Directory.CreateDirectory(Planner);
        File.WriteAllText(Existing, "old");
    }

    private string Variant(string name)
    {
        var path = Path.Combine(_root.FullName, name + ".build");
        File.WriteAllText(path, """{"name":"Starter"}""");
        return path;
    }

    [Fact]
    public async Task ReplacesOwnFilesAndPreservesCollisions()
    {
        var other = Path.Combine(Planner, "Monk - Two.build");
        File.WriteAllText(other, "unrelated");
        await BuildSyncService.ReplaceFilesAsync(_build, Planner, [Variant("One"), Variant("Two")], default);
        Assert.Equal(["Monk - One.build", "Monk - Two (2).build"], _build.RootFiles);
        Assert.Contains("Monk - Starter", File.ReadAllText(Existing));
        Assert.Equal("unrelated", File.ReadAllText(other));
        Assert.Empty(Directory.GetDirectories(Planner));
    }

    [Fact]
    public async Task IncompleteOrCancelledDownloadKeepsThePreviousGuide()
    {
        var one = Variant("One");
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            BuildSyncService.ReplaceFilesAsync(_build, Planner, [one, Path.Combine(_root.FullName, "missing.build")], default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            BuildSyncService.ReplaceFilesAsync(_build, Planner, [one], new CancellationToken(true)));
        AssertUnchanged();
    }

    [Fact]
    public async Task RestoresThePreviousGuideIfASecondMoveFails()
    {
        Directory.CreateDirectory(Path.Combine(Planner, "Monk - Two.build"));
        await Assert.ThrowsAnyAsync<IOException>(() =>
            BuildSyncService.ReplaceFilesAsync(_build, Planner, [Variant("One"), Variant("Two")], default));
        AssertUnchanged();
    }

    [Fact]
    public void IgnoresMisplacedOrUnrelatedFileNames()
    {
        var outside = Variant("Other");
        var inside = Path.Combine(Planner, "Other.build");
        var notes = Path.Combine(Planner, "notes.txt");
        File.WriteAllText(inside, "other");
        File.WriteAllText(notes, "notes");
        _build.RootFiles.AddRange([outside, @"..\Other.build", "notes.txt"]);
        BuildSyncService.DeleteBuildFiles(_build, Planner);
        Assert.False(File.Exists(Existing));
        Assert.True(File.Exists(outside) && File.Exists(inside) && File.Exists(notes));
    }

    private void AssertUnchanged()
    {
        Assert.Equal("Monk - One.build", Assert.Single(_build.RootFiles));
        Assert.Equal("old", File.ReadAllText(Existing));
        Assert.Empty(Directory.GetDirectories(Planner, ".waymark-*"));
    }

    public void Dispose() => _root.Delete(recursive: true);
}
