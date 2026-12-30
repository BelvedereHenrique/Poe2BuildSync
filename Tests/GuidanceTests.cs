using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text.Json;
using System.IO;
using Poe2BuildSync.Models;
using Poe2BuildSync.Services;
using Xunit;

namespace Poe2BuildSync.Tests;

public class GuidanceTests
{
    [Fact]
    public void MissingProfileKeepsItsOwnerAndNeverInheritsAnotherCharactersLeague()
    {
        var lost=Guid.NewGuid();
        var settings = new AppSettings
        {
            ActiveProfileId=lost,
            Profiles=[new(Guid.NewGuid(),"Recovered character") { TradeLeague="Private" }],
            PriceCheckLeagueOverride="Shared"
        };
        settings.EnsureActiveProfile();
        settings.EnsureActiveProfile();
        Assert.Equal(lost,settings.ActiveProfileId);
        Assert.Equal(2,settings.Profiles.Count);
        Assert.Equal("Shared",settings.EffectiveLeague);
        var recovery=Assert.Single(settings.Profiles,p=>p.NeedsReview);
        Assert.Equal(lost,recovery.Id);
        Assert.Equal("Recovered character 2",recovery.Name);
        var legacy=new AppSettings { ActiveBuildId=Guid.NewGuid(),ActiveVariantId="early" };
        legacy.EnsureActiveProfile();
        var initial=Assert.Single(legacy.Profiles);
        Assert.False(initial.NeedsReview);
        Assert.Equal(legacy.ActiveBuildId,initial.BuildId);
        Assert.Equal("early",initial.VariantId);
    }

    [Fact]
    public void PreferencesAndCharacterLeaguesAreIndependent()
    {
        var settings=JsonSerializer.Deserialize<AppSettings>("""{"WelcomeDismissed":true,"PriceCheckLeagueOverride":"Standard"}""")!;
        Assert.False(settings.ToursDisabled);
        var id=Guid.NewGuid();
        settings.Profiles=[new(Guid.Empty,"Old"),new(id,"Alt"){TradeLeague="League"}];
        Assert.Equal("Standard",settings.EffectiveLeague);
        settings.ToursDisabled=true;
        settings.ActiveProfileId=id;
        settings=JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.Equal("League",settings.EffectiveLeague);
        Assert.True(settings.ToursDisabled);
        settings.Profiles[1].TradeLeague="";
        Assert.Equal("",settings.EffectiveLeague);
        Assert.False(OverlayShortcut.TryBuild(new Dictionary<OverlayAction,string>{{OverlayAction.Launcher,"Ctrl+D"}},out _,out _));
    }

    [Fact]
    public void WheelHasStableDirectionsAndNeutralCenter()
    {
        Assert.Equal(-1,ToolWheel.Sector(0,0));
        Assert.Equal(-1,ToolWheel.Sector(0,63));
        Assert.Equal(-1,ToolWheel.Sector(500,0));
        for (int i=0;i<8;i++)
        {
            Assert.Equal(i,ToolWheel.Sector(150*Math.Sin(i*Math.PI/4),-150*Math.Cos(i*Math.PI/4)));
            double edge=(45*i+23)*Math.PI/180;
            Assert.Equal((i+1)%8,ToolWheel.Sector(150*Math.Sin(edge),-150*Math.Cos(edge)));
            Assert.Equal(i,ToolWheel.Sector(150*Math.Sin(edge),-150*Math.Cos(edge),i));
        }
        Assert.Equal(-1,ToolWheel.Sector(0,0,4));
    }

    private static void CheckWheelSpacing(ToolWheel wheel)
    {
        foreach (Button button in wheel.Children)
        {
            Assert.Same(wheel.FindResource("WheelLabel"),button.Template);
            Assert.False(button.IsHitTestVisible);
            Assert.True(button.Focusable);
        }
        var image=new RenderTargetBitmap((int)wheel.ActualWidth,(int)wheel.ActualHeight,96,96,PixelFormats.Pbgra32);
        image.Render(wheel);
        Color Sample(double spoke,double radius)
        {
            var x=(int)(wheel.ActualWidth/2+radius*Math.Sin(spoke*Math.PI/4));
            var y=(int)(wheel.ActualHeight/2-radius*Math.Cos(spoke*Math.PI/4));
            var pixel=new byte[4];
            image.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);
            return Color.FromArgb(pixel[3],pixel[2],pixel[1],pixel[0]);
        }
        var gutter=((SolidColorBrush)wheel.FindResource("InputBrush")).Color;
        for (int i=0;i<8;i++)
        {
            Assert.Equal(gutter,Sample(i,62));
            Assert.Equal(gutter,Sample(i+.5,82));
            Assert.Equal(gutter,Sample(i+.5,194));
            Assert.NotEqual(gutter,Sample(i,90));
        }
    }

    [Fact]
    public void LauncherRestoresACompleteOrderAndKeepsSettingsAcrossRestart()
    {
        var defaults=ToolWheel.ResolveOrder(null);
        var order=ToolWheel.ResolveOrder(["tablets","bogus","TABLETS","0","Settings",null!]);
        Assert.Equal(defaults.Length,order.Distinct().Count());
        Assert.Equal(ToolPage.Tablets,order[0]);
        Assert.Equal(ToolPage.Settings,order[1]);
        ToolWheel.Assign(order,0,ToolPage.Settings);
        Assert.Equal(ToolPage.Settings,order[0]);
        Assert.Equal(ToolPage.Tablets,order[1]);
        Assert.Equal(ToolPage.Price,defaults[0]);
        ToolWheel.Assign(order,1,ToolPage.Inspect);
        Assert.Equal(8,order.Distinct().Count());
        Assert.Equal(ToolPage.Inspect,order[1]);
        Assert.False(JsonSerializer.Deserialize<AppSettings>("{\"CompactToolbar\":false}")!.ShowToolbarLabels);
        var settings=new AppSettings { LauncherOrder=order.Select(t=>t.ToString()).ToArray(), ShowToolbarLabels=true, Accent="Jade" };
        var restored=JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.Equal(order,ToolWheel.ResolveOrder(restored.LauncherOrder));
        Assert.True(restored.ShowToolbarLabels);
        Assert.Equal("Jade",MainWindow.Palette(restored.Accent).Name);
        Assert.Equal("Sanctum",MainWindow.Palette("unknown").Name);
    }

    [Fact]
    public void SpotlightFitsNearEachCorner()
    {
        var host=new Size(810,600);
        var card=new Size(368,242);
        foreach (var x in new[]{10,680})
        foreach (var y in new[]{10,550})
        {
            var hole=new Rect(x,y,120,40);
            var position=new Rect(Spotlight.CardPosition(host,card,hole),card);
            Assert.True(new Rect(host).Contains(position));
            Assert.False(position.IntersectsWith(hole));
        }
    }

    [Fact]
    public void InspectorStaysOnTheGameMonitorAndFlipsAtTheRightEdge()
    {
        var bounds=new System.Drawing.Rectangle(-1920,40,1920,1040);
        Assert.Equal(new System.Drawing.Point(-1876,40),ItemAnalysisOverlay.NearPointer(bounds,544,650,new(-1900,60)));
        Assert.Equal(new System.Drawing.Point(-578,430),ItemAnalysisOverlay.NearPointer(bounds,544,650,new(-10,1050)));
    }

    private static void CheckUpdateGuides(Grid shell, Spotlight guide, Action pump)
    {
        var checks = new CheckBox();
        var sync = new CheckBox { IsEnabled = false };
        var version = new TextBlock { Text = "Waymark" };
        var check = new Button { Content = "Check" };
        var message = new TextBlock { Text = "Ready" };
        var restart = new Button { Content = "Restart" };
        var later = new Button { Content = "Later" };
        var panel = new StackPanel { Children = { checks, sync, version, check, message, restart, later } };
        int clicks = 0;
        panel.AddHandler(Button.ClickEvent, new RoutedEventHandler((_, _) => clicks++));
        shell.Children.Insert(0, panel);
        pump();
        var local = ToolGuides.UpdateSettings(checks, sync, version, check, false);
        Assert.Contains("local test build", local[2].Body);
        var installed = ToolGuides.UpdateSettings(checks, sync, version, check, true);
        Assert.Contains("installed app", installed[2].Body);
        var banner = ToolGuides.UpdateBanner(message, restart, later);
        foreach (var steps in new[] { local, installed.Concat(banner).ToArray(), banner })
        {
            guide.Start(steps, true);
            pump();
            foreach (var step in steps)
            {
                Assert.False(step.Interactive);
                Assert.Equal(step.Title, guide.Title.Text);
                guide.Advance();
                pump();
            }
            Assert.False(guide.Active);
        }
        Assert.Equal(0, clicks);
        Assert.False(checks.IsChecked);
        Assert.False(sync.IsChecked);
        shell.Children.Remove(panel);
    }

    private static void CheckShortcutEditor(Grid shell, Action pump, Action<string> shot)
    {
        var editor = new ShortcutEditor { Width = 900, VerticalAlignment = VerticalAlignment.Center };
        var host = new Border { Background = (Brush)shell.FindResource("ContentBrush"), Child = editor };
        shell.Children.Add(host);
        editor.LoadBindings(a => OverlayShortcut.Defaults[a]);
        pump();
        using var saved = new MemoryStream();
        editor.SaveBindings = bindings =>
        {
            var settings = new AppSettings { OverlayShortcuts = bindings.ToDictionary(p => p.Value.ToString(), p => p.Key.ToString()) };
            JsonSerializer.Serialize(saved,settings);
            return Task.FromResult<string?>(null);
        };
        void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        foreach (var (action,key) in OverlayShortcut.Defaults) Assert.Equal(key,editor.Keycap(action).Content);
        Assert.False(editor.Save.IsEnabled);
        shot("shortcuts");
        var price = editor.Keycap(OverlayAction.PriceCheck);
        Click(price);
        Assert.True(editor.IsRecording);
        Assert.True(editor.Capture(System.Windows.Input.Key.A,0));
        Assert.True(editor.Capture(System.Windows.Input.Key.F4,System.Windows.Input.ModifierKeys.Alt));
        Assert.True(editor.Capture(System.Windows.Input.Key.Escape,0));
        Assert.False(editor.IsRecording);
        Assert.Equal("Ctrl+D",price.Content);
        Click(price);
        var pressed = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(price)!, Environment.TickCount, System.Windows.Input.Key.F8)
            { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent };
        price.RaiseEvent(pressed);
        Assert.True(pressed.Handled);
        // Routed events include any modifiers currently held by the desktop user.
        // Exercise the exact F8 conflict separately with a known modifier state.
        editor.CancelCapture();
        if (editor.Undo.IsEnabled) Click(editor.Undo);
        Click(price);
        Assert.True(editor.Capture(System.Windows.Input.Key.F8, System.Windows.Input.ModifierKeys.None));
        Assert.False(editor.Save.IsEnabled);
        Assert.Contains("Inspect",editor.Feedback.Text);
        Assert.Contains("Price Check",editor.Feedback.Text);
        pump(); shot("shortcut-conflict");
        Click(editor.Keycap(OverlayAction.Inspect));
        Assert.True(editor.Capture(System.Windows.Input.Key.D,System.Windows.Input.ModifierKeys.Control));
        Assert.True(editor.Save.IsEnabled);
        Click(editor.Keycap(OverlayAction.Launcher));
        Assert.True(editor.Capture(System.Windows.Input.Key.LeftCtrl,System.Windows.Input.ModifierKeys.Control));
        Assert.True(editor.Capture(System.Windows.Input.Key.K,System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Alt));
        Click(editor.Save);
        Assert.False(editor.Save.IsEnabled);
        saved.Position=0;
        var restored=JsonSerializer.Deserialize<AppSettings>(saved)!.OverlayShortcuts;
        Assert.True(OverlayShortcut.TryBuild(OverlayShortcut.Defaults.Keys.ToDictionary(a=>a,a=>restored[a.ToString()]),out var bindings,out _));
        var state=new ItemAnalysisHotkey.ShortcutState {Bindings = bindings};
        Assert.False(state.Handle(0x78,false,_=>true)); // old launcher F9
        Assert.True(state.Handle(0x77,false,a=>a==OverlayAction.PriceCheck));
        state.Handle(0xA2,false,_=>false);
        state.Handle(0xA4,false,_=>false);
        Assert.True(state.Handle('K',false,a=>a==OverlayAction.Launcher));
        Click(editor.Defaults);
        Assert.True(editor.Save.IsEnabled);
        Click(editor.Undo);
        Assert.Equal("Ctrl+Alt+K",editor.Keycap(OverlayAction.Launcher).Content);
        editor.Width=370;
        pump();
        Assert.Equal(1,editor.Columns.Columns);
        shell.Children.Remove(host);
    }

    internal static void CheckWorkflow(App app)
    {
        var mode=app.ShutdownMode;
        app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        var price=new PriceCheckView();
        var layer=new Spotlight();
        var wheel=new ToolWheel();
        var shell=new Grid { Background=(Brush)app.FindResource("ContentBrush"), Children={price,layer,wheel} };
        var window=new Window{WindowStyle=WindowStyle.None, ShowActivated=false,ShowInTaskbar=false,
            Width=1100,Height=650,Left=-8000,Top=-8000,Content=shell};
        void Pump()=>window.Dispatcher.Invoke(()=>window.UpdateLayout(),DispatcherPriority.ApplicationIdle);
        void Shot(string name)
        {
            if(Environment.GetEnvironmentVariable("WAYMARK_GUIDE_RENDER") is not {Length:>0} folder) return;
            Directory.CreateDirectory(folder);
            var image=new RenderTargetBitmap(1100,650,96,96,PixelFormats.Pbgra32);
            image.Render(shell);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream=File.Create(Path.Combine(folder,name+".png"));
            encoder.Save(stream);
        }
        try
        {
            Assert.True(price.BindItem(InspectionTests.Boots,"Standard"));
            window.Show();
            Pump();
            var steps=new List<GuideStep>();
            MainWindow.AddPriceSteps(steps,price);
            layer.Start(steps,true);
            Pump();
            Assert.True(layer.IsVisible);
            Assert.Equal("Check the item",layer.Title.Text);
            layer.Advance(); layer.Advance();
            Pump();
            Assert.Equal("Choose matching modifiers",layer.Title.Text);
            Shot("filters");
            layer.Advance(); Pump();
            layer.Advance(); Pump();
            Assert.Equal("Search the market",layer.Title.Text);
            layer.Advance(); Pump();
            Assert.False(layer.Next.IsEnabled);
            int calls=0;
            price.SearchAsync((league,filters,seller,currency,token)=>{
                calls++;
                return Task.FromResult(new Crafting.MarketCheck(league,"","",0,[],DateTimeOffset.UtcNow));
            }).GetAwaiter().GetResult();
            layer.Advance(); Pump();
            Assert.Equal("Read the results",layer.Title.Text);
            layer.Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
            Assert.Equal("Search the market",layer.Title.Text);
            Assert.Equal(1,calls);
            layer.Stop();
            Assert.False(layer.IsVisible);
            CheckUpdateGuides(shell,layer,Pump);
            CheckShortcutEditor(shell,Pump,Shot);
            var panel=new StackPanel {Margin = new Thickness(12), Background=(Brush)app.FindResource("ContentBrush")};
            shell.Children.Add(panel);
            foreach (var width in new[] {378,400,506,1050})
            {
                foreach (bool labels in new[] {false,true})
                {
                    var bar=new OverlayToolbar { Width=width, HorizontalAlignment=HorizontalAlignment.Left };
                    bar.Configure(new AppSettings {ShowToolbarLabels=labels});
                    bar.SetShortcuts(a=>OverlayShortcut.Defaults[a]);
                    bar.Highlight(ToolPage.Inspect);
                    panel.Children.Add(bar);
                    Pump();
                    var inspectKey=bar[ToolPage.Inspect];
                    Assert.Contains("F9",bar.OpenLauncher.ToolTip.ToString());
                    Assert.Contains("F8",inspectKey.ToolTip.ToString());
                    Assert.True(inspectKey.ActualWidth > 20);
                    Assert.Equal(labels,inspectKey.ActualWidth>45);
                    if (!labels) Assert.InRange(bar.ActualHeight,28,44);
                    Assert.Same(bar.FindResource("NavActiveBrush"),inspectKey.Background);
                    bar.Highlight(ToolPage.Trading);
                    Assert.NotSame(bar.FindResource("NavActiveBrush"),inspectKey.Background);
                }
            }
            Pump();
            Shot("toolbar-widths");
            shell.Children.Remove(panel);
            wheel.Open(false); Pump(); Shot("wheel");
            CheckWheelSpacing(wheel);
            wheel.Width=435;
            Pump();
            Assert.Same(wheel.FindResource("WheelLabel"),((Button)wheel.Children[0]).Template);
            wheel.Width=400;
            Pump();
            Assert.Same(wheel.FindResource("ButtonTemplate"),((Button)wheel.Children[0]).Template);
            wheel.Width=double.NaN;
            wheel.Hide();
            ToolPage? preview=null,launched=null;
            wheel.Previewed+=page=>preview=page;
            wheel.Selected+=page=>launched=page;
            var first=(Button)wheel.Children[0];
            wheel.Open(false,order:["Tablets"],preview:true);
            Pump();
            first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Null(launched);
            Assert.Equal(ToolPage.Tablets,preview);
            wheel.Open(true,order:["Gear"]);
            Pump();
            Assert.True(first.IsHitTestVisible);
            Assert.Same(wheel.FindResource("ButtonTemplate"),first.Template);
            first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(ToolPage.Gear,launched);
            Assert.False(wheel.IsVisible);

            var inspect=new InspectView { Margin=new Thickness(10) };
            var session=new Crafting.InspectSession();
            inspect.Connect(session,"F8",loadIcons:false);
            shell.Children.Remove(price);
            shell.Children.Insert(0,inspect);
            session.Read(ItemSnapshotTests.Amulet);
            Pump();
            Shot("inspect");
            Assert.True(inspect.HasItem);
            Assert.Contains("Entropy Braid",inspect.Title.Text);
            Assert.False(inspect.Scale.IsVisible);
            Assert.Contains("1 prefix open",inspect.Slots.Text);
            Assert.False(inspect.ReviewArmour.IsVisible);
            inspect.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            inspect.PriorityPanel.IsExpanded=true;
            inspect.PriorityMod.SelectedIndex=1;
            inspect.Threshold.Text="95";
            Pump();
            inspect.Prefer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
            Assert.Contains("Prefer",inspect.PriorityInfo.Text);
            Assert.Equal(95,session.Priorities.Match(session.Current!,session.Current!.Affixes[1])!.Rule.Threshold);
            Assert.True(inspect.UndoPriority.IsEnabled);
            Shot("inspect-priorities");
            inspect.PriorityPanel.IsExpanded=false;
            Pump();
            Shot("inspect-mark");
            inspect.UndoPriority.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(inspect.UndoPriority.IsEnabled);
            Assert.Null(session.Priorities.Match(session.Current!,session.Current!.Affixes[1]));
            session.Read(ItemSnapshotTests.Amulet.Replace("+97(","+100("));
            Pump();
            Assert.True(inspect.Pending.IsVisible);
            Assert.True(inspect.Same.IsEnabled);
            inspect.Same.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
            Assert.True(inspect.Diff.IsVisible);
            Assert.Contains("100",inspect.Changes.Text);
            Shot("inspect-change");
            session.Clear();
            inspect.Width=466;
            inspect.Height=420;
            session.Read(InspectionTests.Boots);
            Pump();
            Assert.True(inspect.Scale.IsVisible);
            inspect.Scale.SelectedIndex=1;
            Pump();
            Assert.Equal(1,inspect.Scale.SelectedIndex);
            Assert.True(inspect.Scroll.ScrollableHeight>0);
            Assert.True(inspect.Footer.TranslatePoint(new Point(),inspect).Y+inspect.Footer.ActualHeight<=inspect.ActualHeight);
            Shot("inspect-compact");
            session.Read(CraftPotentialTests.Boots);
            inspect.Height=620;
            inspect.Potential.IsExpanded=true;
            Pump();
            Assert.True(inspect.ReviewArmour.IsVisible);
            Assert.Contains("T1 at iLvl 82",inspect.Limits.Text);
            Assert.True(inspect.Pool.IsVisible);
            Shot("inspect-potential");
            string? reviewRaw=null;
            inspect.ReviewRequested+=item=>reviewRaw=item.Raw;
            inspect.ReviewArmour.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(CraftPotentialTests.Boots,reviewRaw);
            session.Read(InspectDataTests.Quill);
            Pump();
            Assert.True(inspect.UniquePanel.IsVisible);
            Assert.Contains("Drop tier T2",inspect.UniqueLabel.Text);
            Assert.Contains("75",inspect.UniqueLabel.Text);
            Assert.False(inspect.ProjectionPanel.IsVisible);
            Assert.False(inspect.BasisPanel.IsExpanded);
            Shot("inspect-unique");
            inspect.UniquePanel.IsExpanded=true;
            Pump();
            Shot("inspect-drop");
            IEnumerable<Button> Buttons(DependencyObject parent)
            {
                foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
                {
                    if (child is Button button) yield return button;
                    else foreach (var nested in Buttons(child)) yield return nested;
                }
            }
            Buttons(inspect.Rows).First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("25",inspect.UniqueLabel.Text);
            session.Read(InspectDataTests.Quill+"\n{ Unique Modifier }\n8(1-10)% chance to explode");
            foreach (var count in new[]{"2/3","3/3","3/3","2/3"})
            {
                Assert.Contains(count,inspect.UniqueLabel.Text);
                Buttons(inspect.Rows).Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            session.Read(InspectProjectionTests.Helmet);
            Pump();
            Assert.False(inspect.UniquePanel.IsVisible);
            Assert.True(inspect.ProjectionPanel.IsVisible);
            Assert.False(inspect.ProjectionPanel.IsExpanded);
            Shot("inspect-helmet");
            inspect.BasisPanel.IsExpanded=true;
            inspect.ProjectionPanel.IsExpanded=true;
            Pump();
            Assert.True(inspect.RuneGrade.IsVisible);
            Assert.Contains("984",inspect.ProjectionTable.Children.OfType<TextBlock>().Select(t=>t.Text));
            Shot("inspect-rune");
            inspect.RuneGrade.SelectedIndex=3;
            Pump();
            Assert.Contains("993",inspect.ProjectionTable.Children.OfType<TextBlock>().Select(t=>t.Text));
            session.Read(ItemSnapshotTests.Amulet);
            Pump();
            Assert.False(inspect.ProjectionPanel.IsVisible);
            Assert.False(inspect.BasisPanel.IsVisible);
            inspect.Disconnect();
            shell.Children.Remove(inspect);

            var folder=Directory.CreateTempSubdirectory();
            try
            {
                TradingTests.CheckControls(shell,folder.FullName,Pump,Shot);
                TrialTests.CheckControls(shell,Pump,Shot);
                CampaignTests.CheckControls(shell,folder.FullName,Pump,Shot);
                LootTests.CheckControls(shell,Pump,Shot);
                var store=new Crafting.ProjectStore(Path.Combine(folder.FullName,"guide.db"));
                var craft=new CraftingView(store);
                var character=new CharacterProfile(Guid.NewGuid(),"Guide");
                craft.Open(character,"Standard");
                int scans=0;
                craft.ScanRequested+=()=>scans++;
                shell.Children.Insert(0,craft);
                Pump();
                Shot("craft-start");
                ProfitTests.CheckControls(craft,store,Pump,Shot);
                var tips=ToolGuides.Crafting(craft).Where(s=>s.Find()?.IsVisible==true).ToArray();
                Assert.Contains(tips,s=>s.Find()==craft.SlotPicker);
                Assert.DoesNotContain(tips,s=>s.Find()==craft.Resume);
                layer.Start(tips,true,craft.StartPage);
                Pump();
                Assert.Same(craft.StartPage,layer.Page);
                for(int i=0;i<tips.Length;i++) { layer.Advance(); Pump(); }
                Assert.Null(layer.Page);
                Assert.Equal(0,scans);
                Assert.Empty(store.List(character.Id));
                craft.RulesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
                var rules = ToolGuides.Crafting(craft);
                Assert.Same(craft.RuleSummary, rules.First().Find());
                Assert.Same(craft.CloseRules, rules.Last().Find());
                Assert.Contains(rules, s => s.Find() == craft.CheckRules);
                Assert.DoesNotContain(rules, s => s.Find() == craft.ApplyRules);
                Assert.All(rules, s => Assert.False(s.Interactive));
                var revision = store.ActiveRevision();
                layer.Start(rules, true, craft.RulesPanel);
                Pump();
                layer.Advance(); Pump();
                Shot("boot-rules-tour");
                layer.Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump();
                Assert.Equal(rules[0].Title, layer.Title.Text);
                foreach (var step in rules) { layer.Advance(); Pump(); }
                Assert.False(layer.Active);
                Assert.True(craft.RulesPanel.IsVisible);
                Assert.Equal(revision, store.ActiveRevision());
                craft.BundleActions.Visibility = Visibility.Collapsed;
                craft.Revalidate.Visibility = Visibility.Visible;
                var review = ToolGuides.Crafting(craft);
                Assert.DoesNotContain(review, s => s.Find() == craft.CheckRules);
                Assert.Contains(review, s => s.Find() == craft.Revalidate);
                craft.CloseRules.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
                craft.ReviewScan(reviewRaw);
                Pump();
                Assert.Contains(ToolGuides.Crafting(craft),s=>s.Find()==craft.Accept);
                Assert.Empty(store.List(character.Id));
                Assert.Equal(0,scans);
                shell.Children.Remove(craft);
            }
            finally { folder.Delete(true); }
        }
        finally {window.Close(); app.ShutdownMode=mode;}
    }
}
