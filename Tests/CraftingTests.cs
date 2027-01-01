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
        Assert.Equal("Welcome to Waymark 2.0",tour.Heading.Text);
        Assert.Equal("F9",tour.Keycap.Text);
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
        tour.Shortcut=action=>action==OverlayAction.Inspect ? "Alt+I" : OverlayShortcut.Defaults[action];
        tour.Start(130);
        Assert.Equal(Visibility.Visible, tour.Visibility);
        tour.SizeChoice.SelectedIndex = 3;
        Assert.Equal(150, size);
        Click(tour.Next);
        Assert.Equal("Alt+I", tour.Keycap.Text);
        Click(tour.Back);
        Assert.Equal("F9", tour.Keycap.Text);
        Click(tour.Next);
        Click(tour.Next);
        Assert.Equal("F10", tour.Keycap.Text);
        Assert.Equal("Try a craft",tour.Heading.Text);
        Click(tour.Next);
        Assert.Equal("Ctrl+Shift+D",tour.Keycap.Text);
        Assert.Equal("Finish",tour.Next.Content);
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
                var bench = new CraftingView(new ProjectStore(dir.Path));
                var owner = new Models.CharacterProfile(Guid.NewGuid(), "Armour");
                bench.SetShortcuts("Ctrl+J","F10");
                bench.Open(owner,"Standard");
                Assert.Equal(owner.Id,bench.Session.Profile);
                Assert.Equal("Standard",bench.Session.League);
                Assert.Equal(Visibility.Visible,bench.Profit.Visibility);
                Assert.Equal(Visibility.Visible,bench.Profit.Intro.Visibility);
                Assert.Equal("Scan  ·  Ctrl+J",bench.Profit.Scan.Content);
                Assert.Empty(new ProjectStore(dir.Path).List(owner.Id));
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
                app.Shutdown();
            }
            catch(Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(180)));
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
