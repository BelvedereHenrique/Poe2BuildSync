using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using Xunit;

namespace Poe2BuildSync.Tests;

public class CraftingTests
{
    private readonly BootCatalog _catalog = new();

    [Fact]
    public void RouteChoiceBalancesMaterialsAndFocusWithoutPromotingRemoval()
    {
        var speed = _catalog.Mods["MovementVelocity5"];
        var life = _catalog.Mods["IncreasedLife7"];
        var cold = _catalog.Mods["ColdResist8"];
        var plain = new CraftRoute("Plain",[new(BootActions.Exalt,speed,[speed,life,cold],false)],false);
        var focused = new CraftRoute("Prefix",[new(BootActions.Prefix,speed,[speed,life],false)],false);
        var loss = new CraftRoute("Loss",[new(BootActions.Annul,cold,[cold],false)],false);
        Assert.Equal(new[]{plain,focused,loss},RouteChoices.Rank([loss,focused,plain],false));
        Assert.Equal(new[]{focused,plain,loss},RouteChoices.Rank([loss,plain,focused],true));
    }

    [Theory]
    [InlineData(true,true)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(false,false)]
    public void CornerResizeAnchorsOppositeCornerAndClampsToWorkArea(bool left,bool top)
    {
        var area = new System.Drawing.Rectangle(-1920,40,1920,1040);
        var start = new System.Drawing.Rectangle(-1600,130,950,720);
        var large = ItemAnalysisOverlay.ResizeBounds(start,area,left,top,left?-3000:3000,top?-3000:3000,520,380);
        Assert.Equal(left?area.Left:start.Left,large.Left);
        Assert.Equal(top?area.Top:start.Top,large.Top);
        Assert.Equal(left?start.Right:area.Right,large.Right);
        Assert.Equal(top?start.Bottom:area.Bottom,large.Bottom);
        var small = ItemAnalysisOverlay.ResizeBounds(start,area,left,top,left?3000:-3000,top?3000:-3000,520,380);
        Assert.Equal(520,small.Width);
        Assert.Equal(380,small.Height);
    }

    [Fact]
    public void DeleteChecksOwnerAndRevisionAndRemovesOnlySelectedHistory()
    {
        using var dir = new TemporaryStore();
        var store = new ProjectStore(dir.Path);
        var other = Guid.NewGuid();
        var target = new Target(_catalog.Version, "FourBootsInt6Endgame", 82, []);
        var item = new CraftProject(Guid.NewGuid(), Guid.Empty, "Boots", target)
        {
            Details = new(new(Guid.NewGuid(), DateTimeOffset.UtcNow, target.BaseId!, InspectionReader.Parse(InspectionTests.Boots)))
        };
        var original = store.Save(Guid.Empty, item);
        store.Save(other, item with { Profile = other, Details = new() });
        var current = store.Save(Guid.Empty, original with { Name = "Updated" });
        store.Save(Guid.Empty, new CraftProject(Guid.NewGuid(), Guid.Empty, "Keep", target));
        Assert.Throws<ArgumentException>(() => store.Delete(other, current));
        Assert.Throws<InvalidOperationException>(() => store.Delete(Guid.Empty, original));
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dir.Path};Pooling=False");
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Observations";
        Assert.Equal(1L, cmd.ExecuteScalar());
        store.Delete(Guid.Empty, current);
        Assert.Equal(0L, cmd.ExecuteScalar());
        Assert.Equal("Keep", Assert.Single(store.List(Guid.Empty)).Name);
        Assert.Equal("Boots", Assert.Single(store.List(other)).Name);
    }

    [Fact]
    public void OverlayFitRespectsTheTaskbarAndTheVisiblePartOfTheGame()
    {
        var area = new System.Drawing.Rectangle(-1920,40,1920,1040);
        var clipped = new System.Drawing.Rectangle(-1200,0,1800,1020);
        Assert.Equal(new System.Drawing.Rectangle(-1188,52,1176,956),
            ItemAnalysisOverlay.WorkBounds(area,clipped,12));
        Assert.Equal(area,ItemAnalysisOverlay.WorkBounds(area,default,-5));
        Assert.Equal(area,ItemAnalysisOverlay.WorkBounds(area,new(200,40,600,800),0));
        var small = new System.Drawing.Rectangle(-910,190,554,420);
        Assert.Equal(new System.Drawing.Rectangle(-893,207,520,386),
            ItemAnalysisOverlay.WorkBounds(area,small,80));
        Assert.Equal(new System.Drawing.Rectangle(-1840,120,1760,880),
            ItemAnalysisOverlay.WorkBounds(area,default,int.MaxValue));
    }

    [Fact]
    public void OverlayPositionsScaleAndStayInsideOffsetMonitors()
    {
        var area = new System.Drawing.Rectangle(-1920, 40, 1920, 1040);
        var p = ItemAnalysisOverlay.RelativePosition(area, 1100, 900, -1510, 110);
        Assert.Equal(new Models.OverlayPosition(.5, .5), p);
        var restored = ItemAnalysisOverlay.RestorePosition(area, 1000, 840, p);
        Assert.Equal(-1460, restored.X);
        Assert.Equal(140, restored.Y);
        var outside = ItemAnalysisOverlay.RelativePosition(area, 1000, 840, 500, -600);
        Assert.Equal(new Models.OverlayPosition(1, 0), outside);
        Assert.Equal(1164, ItemAnalysisOverlay.CraftingWidth(1920, 1080));
        Assert.Equal(2432, ItemAnalysisOverlay.CraftingWidth(3440, 1440));
    }

    [Theory]
    [InlineData(64, "MovementVelocity5", false)]
    [InlineData(65, "MovementVelocity5", true)]
    [InlineData(81, "MovementVelocity6", false)]
    [InlineData(82, "MovementVelocity6", true)]
    public void NaturalSpeedThreshold(int level, string id, bool expected)
    {
        var result = _catalog.Evaluate(new(_catalog.Version, null, level, [id]));
        Assert.Equal(expected, result.Status == PoolStatus.Eligible);
        Assert.Equal(id == "MovementVelocity5" ? 2 : 1, _catalog.Mods[id].Tier);
    }

    [Fact]
    public void SameGroupAndExcessSlotsAreBlocked()
    {
        Assert.Equal(PoolStatus.Conflict, Check("MovementVelocity4", "MovementVelocity5"));
        Assert.Equal(PoolStatus.Conflict, Check("Strength8","Dexterity8","Intelligence8","ColdResist8"));
        Assert.Equal(PoolStatus.Conflict, Check("IncreasedLife9","IncreasedMana9","MovementVelocity5","LocalIncreasedEnergyShield7"));
        Assert.Equal(PoolStatus.Eligible, Check("MovementVelocity5","FireResist8","IncreasedLife9"));
    }

    private PoolStatus Check(params string[] ids) => _catalog.Evaluate(new(_catalog.Version, null, null, ids)).Status;

    [Fact]
    public void BaseDefencesAndDropLevelsApplyTogether()
    {
        var target = new Target(_catalog.Version, "FourBootsInt6Endgame", 80, ["LocalIncreasedEnergyShield7"]);
        Assert.Equal(PoolStatus.Eligible, _catalog.Evaluate(target).Status);
        Assert.Equal(PoolStatus.Conflict, _catalog.Evaluate(target with { Level = 79 }).Status);
        Assert.Equal(PoolStatus.Conflict, _catalog.Evaluate(target with { BaseId = "FourBootsStr2" }).Status);
        Assert.Equal(2, _catalog.Bases.Count(b => b.Name == "Studded Boots"));
        Assert.Equal(_catalog.Bases.Length, _catalog.Bases.DistinctBy(b => b.Id).Count());
    }

    [Fact]
    public void UnknownRulesCannotGivePositiveResults()
    {
        Assert.Equal(PoolStatus.Unknown, Check("missing"));
        Assert.Equal(PoolStatus.Unknown, Check("MovementVelocity5", "query:spell_skill_gem_level_+:2"));
        Assert.Equal(PoolStatus.Unknown, Check("CorruptionMovementVelocity1"));
        Assert.Equal(PoolStatus.Unknown, _catalog.Evaluate(new("old", null, 82, ["MovementVelocity5"])).Status);
    }

    [Fact]
    public void InvalidLevelAndUnverifiedSpellSourceCannotSuggestSuccess()
    {
        var target = new Target(_catalog.Version, null, 101, ["MovementVelocity5"]);
        Assert.Equal(PoolStatus.Unknown, _catalog.Evaluate(target).Status);
        var spell = _catalog.Evaluate(target with { Level = 82, Mods = ["query:spell_skill_gem_level_+:2"] });
        Assert.Equal(PoolStatus.Unknown, spell.Status);
        Assert.Contains("No ordinary boot roll", spell.Reason);
    }

    [Fact]
    public void RestoreLastProjectAndRejectWrongOwnerOrStaleWrites()
    {
        using var dir = new TemporaryStore();
        var store = new ProjectStore(dir.Path);
        var profile = Guid.NewGuid();
        var item = new CraftProject(Guid.NewGuid(), profile, "Test", new(_catalog.Version, null, 65, ["MovementVelocity5"]));
        var first = store.Save(profile, item);
        store.Save(profile, item with { Id = Guid.NewGuid(), Name = "Other" });
        var renamed = store.Save(profile, first with { Name = "Renamed" });
        Assert.Throws<InvalidOperationException>(() => store.Save(profile, first));
        Assert.Throws<ArgumentException>(() => store.Save(Guid.Empty, renamed));
        Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => store.Save(profile, renamed with { Name = "other" }));
        var reopened = new ProjectStore(dir.Path);
        Assert.Empty(reopened.List(Guid.Empty));
        var projects = reopened.List(profile);
        Assert.Equal(2, projects.Count);
        Assert.Equal("Renamed", projects.First().Name);
        Assert.Equal(item.Target.Mods, projects.First().Target.Mods);
    }

    [Fact]
    public void OverlayUsesItsGameOrOneVerifiedFallback()
    {
        static bool Usable(IntPtr window) => window == 1 || window == 2;
        Assert.Equal((IntPtr)1, ItemAnalysisHotkey.ResolveGameWindow(1, Usable, () => throw new Exception()));
        Assert.Equal((IntPtr)2, ItemAnalysisHotkey.ResolveGameWindow(0, Usable, () => [3,2,4]));
        Assert.Equal((IntPtr)1, ItemAnalysisHotkey.ResolveGameWindow(3, Usable, () => [1]));
        Assert.Equal(IntPtr.Zero, ItemAnalysisHotkey.ResolveGameWindow(0, Usable, () => [1,2]));
        Assert.Equal(IntPtr.Zero, ItemAnalysisHotkey.ResolveGameWindow(3, Usable, () => [4]));
    }

    [Fact]
    public void F10TracksFocusAndIgnoresModifiersAndRepeats()
    {
        var keys = new ItemAnalysisHotkey.ShortcutState();
        var hits = new List<OverlayAction>();
        bool Press(int key) => keys.Handle(key, false, k => { hits.Add(k); return true; });
        bool Release(int key) => keys.Handle(key, true, _ => throw new Exception());
        Assert.False(keys.Handle(0x79, false, _ => false));
        Assert.False(Press(0x79));
        Assert.False(Release(0x79));
        Assert.True(Press(0x79));
        Assert.True(Press(0x79));
        Assert.True(Release(0x79));
        foreach (var modifier in new[] {0xA4, 0xA0, 0xA2, 0x5B})
        {
            Press(modifier);
            Assert.False(Press(0x79));
            Release(modifier);
            Assert.False(Release(0x79));
        }
        // A second distinct F10 toggles the workbench back off.
        Assert.True(Press(0x79));
        Assert.True(Release(0x79));
        Assert.True(Press(0x7A));
        Press(0xA2);
        Press(0xA0);
        Assert.True(Press('D'));
        Assert.True(Press('D'));
        Assert.True(Release('D'));
        Assert.True(Press('D'));
        Assert.True(Release('D'));
        Assert.Equal(new[] {OverlayAction.Crafting, OverlayAction.Crafting, OverlayAction.Gear,
            OverlayAction.Analyze, OverlayAction.Analyze}, hits);
    }

    [Fact]
    public void EscapeDismissesOncePerPressAndCanPassThroughWithoutAnOverlay()
    {
        const int escape = 0x1B;
        var keys = new ItemAnalysisHotkey.ShortcutState();
        int dismissals = 0;
        Assert.False(keys.Handle(escape, false, _ => false));
        Assert.False(keys.Handle(escape, true, _ => throw new Exception()));
        Assert.True(keys.Handle(escape, false, action =>
        {
            Assert.Equal(OverlayAction.Dismiss, action);
            dismissals++;
            return true;
        }));
        Assert.True(keys.Handle(escape, false, _ => throw new Exception()));
        Assert.True(keys.Handle(escape, true, _ => throw new Exception()));
        Assert.Equal(1, dismissals);
    }

    private sealed class TemporaryStore : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid() + ".db");
        public void Dispose() => File.Delete(Path);
    }

    [Fact]
    public void AppearanceDefaultsAndPreferencesSurviveSettingsRoundTrip()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<Models.AppSettings>("{}")!;
        Assert.False(old.WelcomeDismissed);
        Assert.Equal(130, old.InterfaceSize);
        old.InterfaceSize = -1;
        Assert.Equal(130, old.InterfaceSize);
        old.InterfaceSize = 150;
        old.WelcomeDismissed = true;
        var saved = System.Text.Json.JsonSerializer.Serialize(old);
        var restored = System.Text.Json.JsonSerializer.Deserialize<Models.AppSettings>(saved)!;
        Assert.Equal(150, restored.InterfaceSize);
        Assert.True(restored.WelcomeDismissed);
    }

    private static void CheckWelcomeTour()
    {
        var tour = new WelcomeTour();
        int dismissed = 0, size = 0;
        tour.Dismissed += (_, _) => dismissed++;
        tour.SizeChosen += choice => size = choice;
        tour.Start(130);
        Assert.Equal(130, size);
        tour.Measure(new Size(1000, 680));
        tour.Arrange(new Rect(0, 0, 1000, 680));
        tour.UpdateLayout();
        if (Environment.GetEnvironmentVariable("TOUR_PREVIEW") is { } output)
        {
            var image = new RenderTargetBitmap(1000, 680, 96, 96, PixelFormats.Pbgra32);
            image.Render(tour);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(output);
            encoder.Save(stream);
        }
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click(tour.Skip);
        Assert.Equal(Visibility.Collapsed, tour.Visibility);
        tour.Start(130);
        Assert.Equal(Visibility.Visible, tour.Visibility);
        tour.SizeChoice.SelectedIndex = 3;
        Assert.Equal(150, size);
        Click(tour.Next);
        Assert.Equal("Ctrl + Shift + D", tour.Keycap.Text);
        Click(tour.Back);
        Assert.Equal("F11", tour.Keycap.Text);
        Click(tour.Next);
        Click(tour.Next);
        Assert.Equal("F10", tour.Keycap.Text);
        Click(tour.Next);
        Assert.Equal(2, dismissed);
        Assert.Equal(Visibility.Collapsed, tour.Visibility);
    }

    [Fact]
    public void WelcomeTourAndWorkbenchOnWpfThread()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var dir = new TemporaryStore();
                // Pump UI updates without launching the application's StartupUri.
                var hooks = System.Windows.Threading.Dispatcher.CurrentDispatcher.Hooks;
                System.Windows.Threading.DispatcherOperation? startup = null;
                void Posted(object? sender, System.Windows.Threading.DispatcherHookEventArgs args) => startup ??= args.Operation;
                hooks.OperationPosted += Posted;
                var app = new App();
                hooks.OperationPosted -= Posted;
                startup?.Abort();
                app.InitializeComponent();
                GuidanceTests.CheckWorkflow(app);
                TabletRender.Check();
                CheckWelcomeTour();
                var primary = new Button { Content = "Open gear dashboard", Style = (Style)app.FindResource("PrimaryButton") };
                primary.Measure(new Size(280,80));
                primary.Arrange(new Rect(0,0,280,80));
                primary.UpdateLayout();
                var primaryLabel = Assert.IsType<TextBlock>(primary.Template.FindName("ButtonLabel",primary));
                Assert.Equal(Visibility.Visible,primaryLabel.Visibility);
                Assert.Equal(Color.FromRgb(0x24,0x19,0x06),Assert.IsType<SolidColorBrush>(primaryLabel.Foreground).Color);
                var gearContent = new StackPanel();
                gearContent.Children.Add(new Image { Width = 24, Height = 24 });
                gearContent.Children.Add(new TextBlock { Text = "Helmet" });
                var gearSlot = new Button { Content = gearContent, Style = (Style)app.FindResource("RichContentButton") };
                gearSlot.Measure(new Size(100,100));
                var gearPresenter = Assert.IsType<ContentPresenter>(gearSlot.Template.FindName("RichContent",gearSlot));
                Assert.Same(gearContent,VisualTreeHelper.GetChild(gearPresenter,0));
                using (var armourDir = new TemporaryStore())
                {
                    var store = new ProjectStore(armourDir.Path);
                    var armour = new CraftingView(store);
                    var character = new Models.CharacterProfile(Guid.NewGuid(), "Armour");
                    armour.Open(character);
                    int requests = 0;
                    armour.ScanRequested += () => requests++;
                    armour.StartScan.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal(1, requests);
                    Assert.Empty(store.List(character.Id));
                    StartSlot(armour, ArmourSlot.BodyArmour);
                    Assert.Equal(ArmourSlot.BodyArmour,Assert.Single(store.List(character.Id)).Target.Slot);
                    armour.ReviewScan(InspectionTests.Boots);
                    Assert.False(armour.Accept.IsEnabled);
                    armour.Open(character);
                    armour.ReviewScan("Item Class: Helmets\nRarity: Normal\nRusted Greathelm\n--------\nItem Level: 80");
                    Assert.True(armour.Accept.IsEnabled,armour.ReviewStatus.Text);
                    armour.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var helmet = store.List(character.Id).First();
                    Assert.Equal(ArmourSlot.Helmet, helmet.Target.Slot);
                    Assert.True(helmet.Details.AllowTiered && helmet.Details.AllowOmens && helmet.Details.AllowReveals &&
                        helmet.Details.AllowBatch && helmet.Details.AllowRemoval);
                    armour.Projects.SelectedIndex = 1;
                    Assert.Equal(ArmourSlot.BodyArmour, store.List(character.Id).Single(p => p.Id == armour.Session.Project).Target.Slot);
                    Assert.Contains("Body Armour",armour.Coverage.Text);
                    var runeforged = new Models.CharacterProfile(Guid.NewGuid(), "Runeforged");
                    armour.Open(runeforged);
                    armour.ReviewScan("""
                        Item Class: Body Armours
                        Rarity: Rare
                        Blight Suit
                        Runeforged Scoundrel Jacket
                        --------
                        Evasion Rating: 339 (augmented)
                        Energy Shield: 108 (augmented)
                        Runic Ward: 85
                        --------
                        Item Level: 47
                        --------
                        { Suffix Modifier }
                        +23(21-25)% to Cold Resistance
                        """);
                    Assert.True(armour.Accept.IsEnabled, armour.ReviewStatus.Text);
                    armour.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var saved = Assert.Single(store.List(runeforged.Id));
                    Assert.Equal("FourBodyDexInt7Verisium", saved.Target.BaseId);
                    Assert.Equal(saved.Target.BaseId, armour.BasePicker.SelectedValue);
                    Assert.Contains("Runic Ward: 85", saved.Details.Current!.Item.Properties);
                }
                var overlay = new ItemAnalysisOverlay();
                overlay.SetShortcuts(a => a == OverlayAction.TrialMap ? "Ctrl+J" : OverlayShortcut.Defaults[a]);
                Assert.Contains("Ctrl+J", overlay.TrialsLink.Content.ToString());
                Assert.Contains("F9", overlay.ToolsButton.Content.ToString());
                var toolbar = overlay.Toolbar;
                var expected = new[] { ToolPage.Price, ToolPage.Analysis, ToolPage.Gear, ToolPage.Crafting,
                    ToolPage.Tablets, ToolPage.Builds, ToolPage.Settings, ToolPage.Home, ToolPage.Inspect, ToolPage.Trading };
                static ToolPage[] Menu(OverlayToolbar bar) => bar.NavigationBar.Children.OfType<Button>()
                    .Select(button => button.Tag).OfType<ToolPage>().ToArray();
                Assert.Equal(expected,Menu(toolbar));
                Assert.False(overlay.Preferences.ShowToolbarLabels);
                overlay.Preferences.LauncherOrder = ["Loot","Rewards","Campaign","Trials"];
                overlay.SetInterfaceSize(100);
                var gameTools = new List<OverlayAction>();
                overlay.GameToolRequested += gameTools.Add;
                var custom = Menu(toolbar);
                Assert.Equal(14,custom.Distinct().Count());
                Assert.Equal(ToolWheel.ResolveOrder(overlay.Preferences.LauncherOrder),custom.Take(8));
                foreach (var page in new[] { ToolPage.Loot, ToolPage.Rewards, ToolPage.Campaign, ToolPage.Trials })
                {
                    toolbar[page].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                Assert.Equal(new[]{ OverlayAction.Stash, OverlayAction.Rewards, OverlayAction.Campaign, OverlayAction.TrialMap }, gameTools);
                overlay.Preferences.ShowToolbarLabels = true;
                overlay.SetInterfaceSize(100);
                Assert.Equal(custom, Menu(toolbar));
                overlay.Preferences.LauncherOrder = [];
                overlay.Preferences.ShowToolbarLabels = false;
                overlay.SetInterfaceSize(100);
                Assert.Equal(expected,Menu(toolbar));
                var area = new System.Drawing.Rectangle(0,0,1920,1080);
                var campaignWindow = new CampaignWindow(IntPtr.Zero, area, overlay.Preferences);
                var trialsWindow = new TrialsWindow(IntPtr.Zero, area, overlay.Preferences);
                var lootWindow = new LootWindow(IntPtr.Zero, area, overlay.Preferences);
                foreach (var bar in new[] { campaignWindow.Toolbar, trialsWindow.Toolbar, lootWindow.Toolbar })
                {
                    Assert.Equal(expected,Menu(bar));
                    Assert.True(bar.DesiredSize.Height < 70, $"Unexpected second row in {bar.ActivePage}");
                }
                campaignWindow.Close();
                trialsWindow.Close();
                lootWindow.Close();
                int replay = 0;
                overlay.ReplayRequested += () => replay++;
                overlay.ReplayGuide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(1,replay);
                var priceRequests = 0;
                var buildRequests = 0;
                overlay.PriceRequested += () => priceRequests++;
                overlay.BuildRequested += () => buildRequests++;
                toolbar[ToolPage.Price].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                toolbar[ToolPage.Builds].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(1, priceRequests);
                Assert.Equal(1, buildRequests);
                toolbar[ToolPage.Analysis].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Visible, overlay.ShortcutWarning.Visibility);
                Assert.True(overlay.PriceCheck.BindItem(InspectionTests.Boots,"Standard"));
                Assert.Equal("League · Standard",overlay.PriceCheck.LeagueName.Text);
                Assert.True(overlay.PriceCheck.BindItem(InspectionTests.Boots,""));
                Assert.False(overlay.PriceCheck.SearchButton.IsEnabled);
                Assert.True(overlay.PriceCheck.BindItem(InspectionTests.Boots,"Standard"));
                Assert.True(overlay.PriceCheck.SearchButton.IsEnabled);
                Assert.Contains(Assert.IsType<StackPanel>(overlay.PriceCheck.Filters.Children.OfType<System.Windows.Controls.Expander>().Single(g=>Equals(g.Header,"More filters")).Content).Children.OfType<CheckBox>(),
                    filter => filter.IsChecked == true && filter.Tag is PriceFilter { Field: "type" });
                var previousCards = new[] {new PriceListingCard(Assert.Single(TradeMarket.ParseListings(PriceCheckTests.DetailedListing)))};
                overlay.PriceCheck.Results.ItemsSource = previousCards;
                Assert.True(overlay.PriceCheck.CanResume(InspectionTests.Boots,"Standard"));
                Assert.False(overlay.PriceCheck.CanResume(InspectionTests.Boots,"Another league"));
                Assert.False(overlay.PriceCheck.CanResume("Different item","Standard"));
                Assert.False(overlay.PriceCheck.CanResume(null,"Standard"));
                var existingFilter = overlay.PriceCheck.Filters.Children[0];
                overlay.PriceCheck.ShowItem(InspectionTests.Boots,"Standard",resume:true);
                Assert.Same(previousCards,overlay.PriceCheck.Results.ItemsSource);
                Assert.Same(existingFilter,overlay.PriceCheck.Filters.Children[0]);
                var pending = new TaskCompletionSource<MarketCheck>();
                var waiting = overlay.PriceCheck.SearchAsync((_,_,_,_,_)=>pending.Task);
                Assert.Equal(Visibility.Visible,overlay.PriceCheck.MarketLoader.Visibility);
                Assert.Empty(overlay.PriceCheck.Status.Text);
                Assert.Same(previousCards,overlay.PriceCheck.Results.ItemsSource);
                Assert.False(overlay.PriceCheck.SearchButton.IsEnabled);
                pending.SetResult(new("Standard","","",0,[],DateTimeOffset.UtcNow));
                Assert.True(waiting.IsCompletedSuccessfully);
                Assert.Equal(Visibility.Collapsed,overlay.PriceCheck.MarketLoader.Visibility);
                Assert.True(overlay.PriceCheck.SearchButton.IsEnabled);
                Assert.Contains("No matching listings",overlay.PriceCheck.Status.Text);
                overlay.PriceCheck.Results.ItemsSource = previousCards;
                var rejected = overlay.PriceCheck.SearchAsync((_,_,_,_,_)=>throw new NotSupportedException("Invalid filter"));
                Assert.True(rejected.IsCompletedSuccessfully);
                Assert.Equal(Visibility.Collapsed,overlay.PriceCheck.MarketLoader.Visibility);
                Assert.Same(previousCards,overlay.PriceCheck.Results.ItemsSource);
                Assert.Contains("Invalid filter",overlay.PriceCheck.Status.Text);
                Assert.True(overlay.PriceCheck.BindItem(InspectionTests.Boots,"Standard"));
                Assert.Equal(new[] { "More filters", "Modifiers" },
                    overlay.PriceCheck.Filters.Children.OfType<System.Windows.Controls.Expander>().Select(group => group.Header));
                var modifierGroup = overlay.PriceCheck.Filters.Children.OfType<System.Windows.Controls.Expander>()
                    .Single(group => Equals(group.Header,"Modifiers"));
                var more = overlay.PriceCheck.Filters.Children.OfType<System.Windows.Controls.Expander>()
                    .Single(group => Equals(group.Header, "More filters"));
                Assert.False(more.IsExpanded);
                Assert.Contains(Assert.IsType<StackPanel>(more.Content).Children.OfType<System.Windows.Controls.Expander>(),
                    group => Equals(group.Header, "Requirements"));
                var modifier = Assert.IsType<StackPanel>(modifierGroup.Content).Children.OfType<DockPanel>().First();
                Assert.IsType<CheckBox>(modifier.Children[1]);
                var inputs = Assert.IsType<System.Windows.Controls.Primitives.UniformGrid>(modifier.Children[0]);
                Assert.Equal(Dock.Right,DockPanel.GetDock(inputs));
                Assert.Equal(2,inputs.Children.OfType<TextBox>().Count());
                var bound = inputs.Children.OfType<TextBox>().First();
                overlay.PriceCheck.Results.ItemsSource = previousCards;
                var savedBound = bound.Text;
                bound.Text = "27";
                Assert.Same(previousCards,overlay.PriceCheck.Results.ItemsSource);
                var maximum = inputs.Children.OfType<TextBox>().Last();
                var savedMaximum = maximum.Text;
                maximum.Text = "20";
                Assert.True(overlay.PriceCheck.SearchAsync((_,_,_,_,_)=>throw new Exception("Invalid range submitted")).IsCompletedSuccessfully);
                Assert.Equal(Visibility.Visible,overlay.PriceCheck.Review.Visibility);
                Assert.Same(previousCards,overlay.PriceCheck.Results.ItemsSource);
                maximum.Text = savedMaximum;
                bound.Text = savedBound;
                Assert.Equal(Visibility.Collapsed,overlay.PriceCheck.Review.Visibility);
                ((CheckBox)modifier.Children[1]).IsChecked = false;
                var enable = Assert.IsType<Button>(modifierGroup.Tag);
                var affixes = Assert.IsType<StackPanel>(modifierGroup.Content).Children.OfType<DockPanel>()
                    .SelectMany(row => row.Children.OfType<CheckBox>()).ToArray();
                Assert.NotEmpty(affixes);
                Assert.Equal("Enable all", enable.Content);
                var minValue = inputs.Children.OfType<TextBox>().First().Text;
                enable.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("Clear all", enable.Content);
                Assert.All(affixes, affix => Assert.True(affix.IsChecked));
                enable.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("Enable all", enable.Content);
                Assert.All(affixes, affix => Assert.False(affix.IsChecked));
                Assert.Equal(minValue, inputs.Children.OfType<TextBox>().First().Text);
                Assert.Contains(Assert.IsType<StackPanel>(overlay.PriceCheck.Filters.Children.OfType<System.Windows.Controls.Expander>().Single(g=>Equals(g.Header,"More filters")).Content).Children.OfType<CheckBox>(),
                    filter => filter.IsChecked == true && filter.Tag is PriceFilter { Field: "type" });
                overlay.PriceCheck.ResetButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Same(previousCards,overlay.PriceCheck.Results.ItemsSource);
                if (Environment.GetEnvironmentVariable("REVIEW_DIR") is { } previewDir)
                {
                    overlay.PriceCheck.Results.ItemsSource = new[]
                    {
                        new PriceListingCard(Assert.Single(TradeMarket.ParseListings(PriceCheckTests.DetailedListing)) with { Indexed = DateTimeOffset.UtcNow.AddMinutes(-23) }),
                        new PriceListingCard(new(2,"chaos",DateTimeOffset.UtcNow.AddHours(-4),"Oblivion Claw","Embroidered Gloves",58) { FrameType = 2, Seller = "LongMarketSellerName#1234" }),
                        new PriceListingCard(new(1,"divine",default,"Jarngreipr","Ringmail Gauntlets",75) { FrameType = 3 }),
                        new PriceListingCard(new(1,"exalted",default,"","Embroidered Gloves of the Philosopher",58) { FrameType = 1 })
                    };
                    var priceView = overlay.PriceCheck;
                    priceView.Visibility = Visibility.Visible;
                    priceView.MarketLoader.Visibility = Visibility.Visible;
                    priceView.Status.Text = "";
                    CapturePriceCheck(870, 600, "price-loader.png");
                    priceView.MarketLoader.Visibility = Visibility.Collapsed;
                    priceView.Summary.Text = "Mixed currencies";
                    priceView.Status.Text = "4 matches · Showing 4 priced listings in trade order.";
                    CapturePriceCheck(870, 600, "price-check.png");
                    CapturePriceCheck(840, 420, "price-check-short.png");
                    Assert.True(priceView.FilterScroll.ExtentHeight <= priceView.FilterScroll.ViewportHeight + 1,
                        "The compact sidebar should fit without scrolling with these filters.");

                    void CapturePriceCheck(int width, int height, string file)
                    {
                        priceView.Measure(new Size(width, height));
                        priceView.Arrange(new Rect(0, 0, width, height));
                        priceView.UpdateLayout();
                        var render = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                        render.Render(priceView);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(render));
                        using var stream = File.Create(Path.Combine(previewDir, file));
                        encoder.Save(stream);
                    }
                }
                // A short, scaled overlay should scroll results, never the action bar.
                overlay.ItemPanel.Visibility = Visibility.Collapsed;
                overlay.PriceCheck.Visibility = Visibility.Visible;
                overlay.PriceCheck.Results.ItemsSource = Enumerable.Repeat(previousCards[0], 10).ToArray();
                overlay.SetInterfaceSize(130);
                overlay.SizeForViewport(1360, 960, true);
                Assert.Equal(ScrollBarVisibility.Disabled, overlay.PageScroll.VerticalScrollBarVisibility);
                Assert.Equal(0, overlay.PageBody.MinHeight);
                overlay.ShortcutWarning.Visibility = Visibility.Collapsed;
                var frame = overlay.OverlayFrame;
                frame.Measure(new Size(overlay.Width, overlay.Height));
                frame.Arrange(new Rect(0, 0, overlay.Width, overlay.Height));
                frame.UpdateLayout();
                var price = overlay.PriceCheck;
                if (Environment.GetEnvironmentVariable("WAYMARK_GUIDE_RENDER") is {Length:>0} folder)
                {
                    var target = new RenderTargetBitmap((int)overlay.Width,(int)overlay.Height,96,96,PixelFormats.Pbgra32);
                    target.Render(frame);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(target));
                    using var file = File.Create(Path.Combine(folder,"overlay-price.png"));
                    png.Save(file);
                }
                var close = overlay.CloseOverlayButton;
                var corner = close.TranslatePoint(new Point(close.ActualWidth, 0), frame);
                Assert.InRange(frame.ActualWidth - corner.X, 0, 12);
                Assert.InRange(corner.Y, 0, 8);
                Assert.True(close.ActualHeight >= 26);
                Assert.True(price.MarketScroll.ScrollableHeight > 0);
                Assert.True(price.SearchButton.IsDefault);
                var footer = price.SearchButton.TranslatePoint(new Point(0, price.SearchButton.ActualHeight), frame);
                Assert.InRange(footer.Y, 1, frame.ActualHeight);
                price.MarketScroll.ScrollToEnd();
                frame.UpdateLayout();
                Assert.Equal(footer, price.SearchButton.TranslatePoint(new Point(0, price.SearchButton.ActualHeight), frame));
                price.Visibility = Visibility.Collapsed;
                overlay.ItemPanel.Visibility = Visibility.Visible;
                Assert.False(overlay.PriceCheck.BindItem("Not an item","Standard"));
                Assert.False(overlay.PriceCheck.SearchButton.IsEnabled);
                overlay.SetInterfaceSize(130);
                overlay.SizeForViewport(1920, 1080, false);
                Assert.Equal(884, overlay.Width);
                overlay.SizeForViewport(1920, 1080, true);
                Assert.Equal(1508, overlay.Width);
                Assert.Equal(1056, overlay.Height);
                overlay.SetInterfaceSize(150);
                overlay.SizeForViewport(1024, 720, true);
                Assert.Equal(1000, overlay.Width);
                Assert.Equal(696, overlay.Height);
                Assert.Equal(ScrollBarVisibility.Auto, overlay.PageScroll.HorizontalScrollBarVisibility);
                Assert.Equal(ScrollBarVisibility.Auto, overlay.PageScroll.VerticalScrollBarVisibility);
                Assert.Equal(1.5, overlay.OverlayFrame.LayoutTransform.Value.M11);
                overlay.Close();
                var profile = new Models.CharacterProfile(Guid.Empty, "Default");
                var view = new CraftingView(new ProjectStore(dir.Path)) { Background = (Brush)app.FindResource("PanelBrush") };
                view.Open(profile);
                view.ProjectName.Text = "Blaster boots";
                view.SaveName.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("", view.Message.Text);
                view.Level.SelectedIndex = 65;
                view.Search.Text = "30% increased movement";
                void Layout()
                {
                    view.Measure(new Size(1080, 740));
                    view.Arrange(new Rect(0, 0, 1080, 740));
                    view.UpdateLayout();
                }
                Layout();
                var button = FindButton(view.Options);
                Assert.NotNull(button);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                view.Search.Text = "Movement speed";
                Layout();
                Assert.Contains("Eligible", view.Verdict.Text);
                if (Environment.GetEnvironmentVariable("CRAFT_PREVIEW") is { } output)
                {
                    var image = new RenderTargetBitmap(1080, 740, 96, 96, PixelFormats.Pbgra32);
                    image.Render(view);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using var stream = File.Create(output);
                    encoder.Save(stream);
                }
                var restored = new CraftingView(new ProjectStore(dir.Path));
                restored.Open(profile);
                Assert.Equal(65, restored.Level.SelectedIndex);
                Assert.Single(restored.Selected.Items);
                Assert.Contains("Eligible", restored.Verdict.Text);
                var second = new Models.CharacterProfile(Guid.NewGuid(), "Second");
                restored.Open(second);
                Assert.Empty(restored.Selected.Items);
                var scans = 0;
                restored.ScanRequested += () => scans++;
                restored.ScanExisting.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(1, scans);
                Assert.Equal(Visibility.Collapsed, restored.Review.Visibility);
                restored.ReviewScan(InspectionTests.Boots);
                Assert.Equal(Visibility.Visible, restored.Review.Visibility);
                void RenderReview(string file, int width = 1080, int height = 740)
                {
                    restored.Background = (Brush)app.FindResource("PanelBrush");
                    restored.Measure(new Size(width, height));
                    restored.Arrange(new Rect(0, 0, width, height));
                    restored.UpdateLayout();
                    if (Environment.GetEnvironmentVariable("REVIEW_DIR") is not { } folder) return;
                    var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    image.Render(restored);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using var stream = File.Create(Path.Combine(folder, file));
                    encoder.Save(stream);
                }
                RenderReview("inspection.png");
                Assert.True(restored.Accept.IsEnabled, restored.ReviewStatus.Text);
                restored.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Collapsed, restored.Review.Visibility);
                Assert.Equal(82, restored.Level.SelectedIndex);
                Assert.Equal(3, restored.CurrentRows.Items.Count);
                Assert.False(restored.Level.IsEnabled);
                RenderReview("scanned.png");
                var lockButton = FindButton(restored.CurrentRows.ItemContainerGenerator.ContainerFromIndex(1));
                Assert.NotNull(lockButton);
                lockButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                restored.Open(second);
                Assert.Equal(Visibility.Visible, restored.StartPage.Visibility);
                RenderReview("start.png",740);
                RenderReview("start-compact.png",685,565);
                Assert.Equal(0d,restored.StartPage.ScrollableHeight);
                restored.Resume.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var locked = new ProjectStore(dir.Path).List(second.Id).Single();
                Assert.Equal("MovementVelocity5", Assert.Single(locked.Details.Locks!).Mod);
                restored.Search.Text = "25% increased movement";
                Assert.True(restored.CompatibleOnly.IsChecked);
                Assert.Empty(restored.Options.Items);
                restored.CompatibleOnly.IsChecked = false;
                restored.CompatibleOnly.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                RenderReview("locked.png");
                var incompatible = Assert.Single(restored.Options.Items.OfType<Affix>());
                Assert.Contains("locked", incompatible.BlockedReason);
                restored.ReviewScan(InspectionTests.Boots.Replace("30% increased Movement", "25% increased Movement").Replace("Tier: 2", "Tier: 3"));
                restored.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Visible, restored.Review.Visibility);
                Assert.Contains("locked", restored.ReviewStatus.Text);
                restored.ReviewScan("unrelated clipboard");
                Assert.False(restored.Accept.IsEnabled);
                Assert.Equal(82, restored.Level.SelectedIndex);
                restored.Open(profile);
                Assert.Equal(65, restored.Level.SelectedIndex);
                Assert.Empty(restored.CurrentRows.Items);
                var guide = new Models.GuideEquipment("Boots1", 1, "Pious Leggings", false, ["30% increased Movement Speed"])
                    { Sources = [new("Explicit", "30% increased Movement Speed")] };
                restored.Import(new GuideSnapshot(Guid.NewGuid(), "v", "Test boots", "before", guide));
                restored.DraftName.Text = "Imported boots";
                RenderReview("import.png");
                restored.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Collapsed, restored.Review.Visibility);
                var imported = new ProjectStore(dir.Path).List(profile.Id).First();
                Assert.Equal("before", imported.Details.Guide?.Revision);
                Assert.Equal("MovementVelocity5", Assert.Single(imported.Target.Mods));
                var uncertain = guide with { Sources = [
                    new("Implicit", "5% increased Movement Speed"),
                    new("Explicit", "+(135-145) to maximum Life"),
                    new("Explicit", "Unsupported effect")] };
                restored.Import(new GuideSnapshot(Guid.NewGuid(), "v", "Ambiguous boots", "original", uncertain));
                restored.DraftName.Text = "Review later";
                restored.SaveDraft.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                restored.Open(profile);
                Assert.Empty(restored.Selected.Items);
                restored.Guides = () => [new GuideSnapshot(Guid.NewGuid(), "v", "Resynced", "new", guide)];
                restored.SavedGuide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                RenderReview("ambiguous.png");
                Assert.Contains("original", restored.EvidenceInfo.Text);
                restored.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Visible, restored.Review.Visibility);
                var tier = FindPicker(restored.EvidenceRows.ItemContainerGenerator.ContainerFromIndex(1));
                var skip = FindPicker(restored.EvidenceRows.ItemContainerGenerator.ContainerFromIndex(2));
                Assert.NotNull(tier);
                Assert.NotNull(skip);
                Assert.Equal(4, tier.Items.Count);
                tier.SelectedIndex = 2;
                skip.SelectedIndex = 1;
                restored.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Collapsed, restored.Review.Visibility);
                Assert.Equal("IncreasedLife9", Assert.Single(new ProjectStore(dir.Path).List(profile.Id).First().Target.Mods));
                var boots = new Models.CharacterProfile(Guid.NewGuid(), "Boots test");
                restored.Open(boots);
                restored.ReviewScan("""
                    Item Class: Boots
                    Rarity: Rare
                    Speed Boots
                    Padded Leggings
                    --------
                    Item Level: 5
                    --------
                    { Prefix Modifier }
                    10% increased Movement Speed
                    { Prefix Modifier }
                    19(15-26)% increased Armour and Energy Shield
                    { Suffix Modifier }
                    10(6-10)% increased Rarity of Items found
                    { Suffix Modifier }
                    +5(5-8) to Intelligence
                    { Suffix Modifier }
                    +6(6-10)% to Lightning Resistance
                    """);
                restored.DraftName.Text = "SpeedBoots";
                restored.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(5, restored.CurrentRows.Items.Count);
                restored.CompatibleOnly.IsChecked = true;
                restored.CompatibleOnly.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                var options = restored.Options.Items.OfType<Affix>().ToArray();
                Assert.Contains(options, a => a.Id == "IncreasedLife1");
                Assert.All(options, a =>
                {
                    Assert.Equal("prefix", a.Side);
                    Assert.True(a.Level <= 5);
                    Assert.DoesNotContain("MovementVelocity", a.Groups);
                    Assert.DoesNotContain("DefencesPercent", a.Groups);
                });
                Assert.Equal(3, options.Length);
                Assert.Contains("prefix for the last open slot", restored.Reason.Text);
                RenderReview("compatible.png", 740);
                var lifeIndex = Array.FindIndex(options, a => a.Id == "IncreasedLife1");
                var life = FindButton(restored.Options.ItemContainerGenerator.ContainerFromIndex(lifeIndex));
                Assert.NotNull(life);
                life.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                restored.LabTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                RenderReview("lab.png", 740);
                Assert.Contains("odds unknown", restored.LabOdds.Text);
                restored.TryStep.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains("Stop crafting", restored.LabStatus.Text);
                var untouched = new ProjectStore(dir.Path).List(boots.Id).Single();
                Assert.Equal(5, untouched.Details.Current!.Item.Rows.Length);
                Assert.Empty(new ProjectStore(dir.Path).History(boots.Id,untouched.Id));
                restored.UndoStep.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(3, restored.VirtualRoll.Items.Count);
                restored.GuidedTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Visible, restored.RoutePage.Visibility);
                RenderReview("compare.png",740);
                FindButton(restored.Cards)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Visible, restored.ActionPage.Visibility);
                RenderReview("guided.png", 740);
                restored.MechanicSearch.Text = "Essence of Hysteria";
                Assert.Contains("30% increased Movement Speed", restored.MechanicResults.Text);
                restored.MechanicSearch.Clear();
                Assert.Equal("Exalted Orb", restored.StepName.Text);
                Assert.Contains("1 × Exalted Orb", restored.Preflight.Text);
                Assert.Empty(restored.Instruction.Text);
                restored.Ready.IsChecked = true;
                restored.Ready.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Assert.Contains("once", restored.Instruction.Text);
                var copy = new ProjectStore(dir.Path).List(boots.Id).Single().Details.Current!.Item.Raw;
                restored.ReviewScan(copy + "\n{ Prefix Modifier }\n+15(10-19) to maximum Life");
                restored.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                RenderReview("guided-spend.png", 740);
                Assert.Equal(Visibility.Visible, restored.SpendEditor.Visibility);
                Assert.Equal(Visibility.Visible, restored.Completed.Visibility);
                Assert.NotSame(restored.ConfirmSpend.Style, restored.ScanExisting.Style);
                Assert.Equal(6, restored.FinalRows.Items.Count);
                Assert.Contains("Hit", restored.GuideStatus.Text);
                restored.ConfirmSpend.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains("1 × Exalted Orb", restored.SpendTotal.Text);
                restored.DeleteProject.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains("SpeedBoots", restored.DeleteWarning.Text);
                restored.CancelDelete.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Single(new ProjectStore(dir.Path).List(boots.Id));
                restored.DeleteProject.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                restored.ConfirmDelete.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Empty(new ProjectStore(dir.Path).List(boots.Id));
                Assert.False(restored.DeleteProject.IsEnabled);
                Assert.Equal(Visibility.Visible, restored.StartPage.Visibility);
                restored.Open(profile);
                var previous = restored.Session.Project;
                restored.DeleteProject.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                restored.ConfirmDelete.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.NotNull(restored.Session.Project);
                Assert.NotEqual(previous, restored.Session.Project);
                restored.Open(boots);
                StartSlot(restored, ArmourSlot.Boots);
                RenderReview("goals.png",740);
                Assert.Equal(Visibility.Visible, restored.Families.Visibility);
                FindButton(restored.Families)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.All(restored.Options.Items.OfType<Affix>(),a => Assert.Equal("MovementVelocity",a.Family));
                restored.Search.Text = "30% increased movement";
                RenderReview("tiers.png",740);
                FindButton(restored.Options)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                restored.ReviewScan("""
                    Item Class: Boots
                    Rarity: Rare
                    Wrong Tier
                    Sekhema Sandals
                    --------
                    Item Level: 82
                    --------
                    { Prefix Modifier (Tier: 3) }
                    25% increased Movement Speed
                    """);
                restored.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                RenderReview("wrong-tier.png",740);
                Assert.Equal(Visibility.Visible,restored.BlockedRoll.Visibility);
                Assert.Contains("cannot add",restored.ConflictNote.Text);
                var storeLab = new ProjectStore(dir.Path);
                Assert.Equal("MovementVelocity5", Assert.Single(storeLab.List(boots.Id).Single().Target.Mods));
                restored.Adopt.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("MovementVelocity4", Assert.Single(storeLab.List(boots.Id).Single().Target.Mods));
                Assert.Equal(Visibility.Visible,restored.Completed.Visibility);
                restored.NewTarget.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                restored.ReviewScan(InspectionTests.Boots);
                Assert.Equal(Visibility.Visible,restored.DraftPanel.Visibility);
                restored.DraftName.Text = "Independent pair";
                restored.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(2,storeLab.List(boots.Id).Count);
                boots = new Models.CharacterProfile(Guid.NewGuid(), "Lab");
                var catalogLab = new BootCatalog();
                const string labBase = "FourBootsInt6Endgame";
                const string league = "Test";
                var observation = new Observation(Guid.NewGuid(), DateTimeOffset.UtcNow, labBase,
                    new("test","Magic","Sekhema Sandals",82,[],[],[],
                      [new("Prefix","30% increased Movement Speed","{ Prefix Modifier (Tier: 2) }","MovementVelocity5")]));
                storeLab.Cache(new ExchangeHour(ExchangeHour.LastHour, new()
                {
                    [league] = [new("Greater Essence of the Body","Divine Orb",100,5)]
                }));
                storeLab.Save(boots.Id,new CraftProject(Guid.NewGuid(),boots.Id,"Essence test",
                    new(catalogLab.Version,labBase,82,["IncreasedLife7"])) { Details = new(observation) });
                restored.Open(boots, league);
                restored.Resume.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                RenderReview("essence.png",740);
                restored.LabTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains(league, restored.MarketStatus.Text);
                restored.BudgetAmount.Text = "1";
                restored.ApplyLab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Visible,restored.Curve.Visibility);
                restored.Allowance.Value = 1;
                Assert.Equal("Finish · 0",restored.CurveLabel.Text[..10]);
                restored.Allowance.Value = 10;
                restored.BatchTrials.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains("Wilson",restored.TrialResult.Text);
                RenderReview("lab-forecast.png",740);
                restored.BudgetAmount.Text = "0";
                restored.ApplyLab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                restored.UseRoute.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                restored.Ready.IsChecked = true;
                restored.Ready.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Assert.Contains("exceeds",restored.Instruction.Text);
                restored.RulesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Visible,restored.RulesPanel.Visibility);
                Assert.Contains("Offline baseline",restored.RuleSummary.Text);
                Assert.False(restored.ProjectContent.IsEnabled);
                RenderReview("rule-panel.png",740);
                Assert.True(restored.TryCloseTopDialog());
                Assert.Equal(Visibility.Collapsed, restored.RulesPanel.Visibility);
                Assert.False(restored.TryCloseTopDialog());
                // Routes page plan: seeded odds and prices, then a budget, then a cheaper market listing.
                {
                    using var planDir = new TemporaryStore();
                    var planStore = new ProjectStore(planDir.Path);
                    var catalog = new BootCatalog();
                    var owner = new Models.CharacterProfile(Guid.NewGuid(), "Planner");
                    string[] worn = ["ColdResist8", "MovementVelocity4"], wanted = ["ColdResist8", "IncreasedLife9"];
                    var rows = worn.Select(id =>
                    {
                        var mod = catalog.Mods[id];
                        var source = mod.Side == "prefix" ? "Prefix" : "Suffix";
                        return new Evidence(source, mod.Text, $"{{ {source} Modifier (Tier: {mod.Tier}) }}", id);
                    }).ToArray();
                    var worth = new Inspection("synthetic", "Rare", "Sekhema Sandals", 82, [], [], [], rows);
                    planStore.Save(owner.Id, new CraftProject(Guid.NewGuid(), owner.Id, "Budget boots",
                        new(catalog.Version, "FourBootsInt6Endgame", 82, wanted))
                    {
                        Details = new(new(Guid.NewGuid(), DateTimeOffset.UtcNow, "FourBootsInt6Endgame", worth))
                            { AllowOmens = true, AllowRemoval = true, Lab = new("Previous league", null, "Exalted Orb", "Exalted Orb") }
                    });
                    planStore.CacheWeights(new RollWeights("Craft of Exile", DateTimeOffset.UtcNow, catalog.Bases.Select(b => b.Tags[0]).Distinct()
                        .ToDictionary(t => t, t => catalog.Mods.Values.Where(a => a.Natural && a.Tags.Contains(t)).ToDictionary(a => a.Id, _ => 1000)), CatalogKey: RollWeights.Fingerprint(catalog), SourceHash: new string('a',64)));
                    planStore.Cache(new ExchangeHour(ExchangeHour.LastHour, new()
                    {
                        ["League"] = [new("Omen of Sinistral Exaltation", "Exalted Orb", 10, 40), new("Orb of Annulment", "Exalted Orb", 10, 30),
                            new("Omen of Sinistral Annulment", "Exalted Orb", 10, 20), new("Divine Orb", "Exalted Orb", 10, 2000)]
                    }));
                    var plan = new CraftingView(planStore) { Background = (Brush)app.FindResource("PanelBrush") };
                    plan.Open(owner, "League");
                    plan.Resume.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal(Visibility.Visible, plan.RoutePage.Visibility);
                    Assert.Equal("League", plan.MarketLeague.Text);
                    void Settle() => plan.AwaitPlan();
                    void Shot(string file)
                    {
                        plan.Measure(new Size(740, 900));
                        plan.Arrange(new Rect(0, 0, 740, 900));
                        plan.UpdateLayout();
                        if (Environment.GetEnvironmentVariable("REVIEW_DIR") is not { } folder) return;
                        var image = new RenderTargetBitmap(740, 900, 96, 96, PixelFormats.Pbgra32);
                        image.Render(plan);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(image));
                        using var stream = File.Create(Path.Combine(folder, file));
                        encoder.Save(stream);
                    }
                    Assert.Contains("Working out", plan.LeadTitle.Text);
                    Shot("plan-busy.png");
                    Settle();
                    Assert.True(plan.Message.Text.Length == 0, plan.Message.Text);
                    Assert.Contains("Cheapest", plan.LeadTitle.Text);
                    Assert.StartsWith("Next", plan.LeadAction.Text);
                    Assert.Contains("on average", plan.LeadFacts.Text);
                    Shot("plan.png");
                    plan.BudgetBox.Text = "40";
                    plan.BudgetBox.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
                    Settle();
                    Assert.StartsWith("Estimate for 40 Exalted", plan.LeadTitle.Text);
                    Assert.Contains("finished within budget", plan.LeadFacts.Text);
                    Assert.Equal(40, new ProjectStore(planDir.Path).List(owner.Id).Single().Details.Lab.Budget);
                    Shot("plan-budget.png");
                    plan.LeadDetails.IsExpanded = true;
                    Shot("plan-details.png");
                    plan.LeadDetails.IsExpanded = false;
                    var seen = DateTimeOffset.UtcNow.AddHours(-3);
                    plan.ShowMarket(new MarketCheck("League", string.Join("|", wanted), "https://www.pathofexile.com/trade2/search/poe2/League/abc", 37,
                        [new(3, "exalted", seen, "Dusk Stride", "Sekhema Sandals", 82), new(5, "exalted", seen, "Rune Trail", "Sekhema Sandals", 81),
                            new(1, "divine", seen, "Gale Spur", "Sekhema Sandals", 82)], DateTimeOffset.UtcNow));
                    Assert.DoesNotContain("Buy", plan.LeadTitle.Text);
                    Assert.Contains("3 Exalted", plan.MarketLine.Text);
                    Assert.Contains("Verify exact tier",plan.MarketLine.Text);
                    Assert.Contains("37 listed", plan.MarketLine.Text);
                    Assert.Equal(Visibility.Visible, plan.OpenTrade.Visibility);
                    Shot("plan-buy.png");
                }
                app.Shutdown();
            }
            catch(Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(180)));
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    private static ComboBox? FindPicker(DependencyObject parent)
    {
        if (parent is ComboBox picker) return picker;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            if (FindPicker(VisualTreeHelper.GetChild(parent, i)) is { } found) return found;
        return null;
    }

    private static void StartSlot(CraftingView view, ArmourSlot slot)
    {
        view.Measure(new Size(685,565));
        view.Arrange(new Rect(0,0,685,565));
        view.UpdateLayout();
        var buttons = Enumerable.Range(0,view.SlotPicker.Items.Count)
            .Select(i => FindButton(view.SlotPicker.ItemContainerGenerator.ContainerFromIndex(i))!).ToArray();
        Assert.Equal(Enum.GetValues<ArmourSlot>(),buttons.Select(b => (ArmourSlot)b.Tag));
        Assert.All(buttons, b => Assert.True(b.ActualWidth >= 120 && b.ActualHeight >= 72));
        buttons.Single(b => (ArmourSlot)b.Tag == slot).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static Button? FindButton(DependencyObject parent)
    {
        if (parent is Button button) return button;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            if (FindButton(VisualTreeHelper.GetChild(parent, i)) is { } found) return found;
        return null;
    }
}
