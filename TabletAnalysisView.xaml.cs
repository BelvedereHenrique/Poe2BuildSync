using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Button = System.Windows.Controls.Button;
using Image = System.Windows.Controls.Image;
using Brush = System.Windows.Media.Brush;
using UserControl = System.Windows.Controls.UserControl;

namespace Poe2BuildSync;

public sealed class TabletPanel : WrapPanel
{
    protected override System.Windows.Size MeasureOverride(System.Windows.Size available)
    {
        if (double.IsFinite(available.Width))
        {
            double columns=Math.Clamp(Math.Floor(available.Width/168),1,4);
            foreach (FrameworkElement tile in Children)
                tile.Height=tile.Width=Math.Clamp(Math.Floor(available.Width/columns)-10,1,240);
        }
        return base.MeasureOverride(available);
    }
}

public partial class TabletAnalysisView : UserControl
{
    internal void Leave()
    {
        generation++;
        Detach();
    }
    private readonly DispatcherTimer timer = new() { Interval=TimeSpan.FromMilliseconds(180) };
    private readonly ItemIconService icons = new();
    private ProjectStore store = ProjectStore.Tablets;
    private TabletAnalysis worker = TabletAnalysis.Shared;
    private readonly Dictionary<string,Card> cards = [];
    private readonly Dictionary<string,TabletRun> updates = [];
    private readonly HashSet<string> expanded = [];
    private Card? selected;
    private bool prior, busy, subscribed;
    private int generation, size=1, render;
    private string league="";
    private static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
    private static string Price(decimal? value) => value is decimal p ? (p<0.001m ? p.ToString("G") : p.ToString("0.###"))+" Ex" : "No data";
    private static string Stamp(DateTimeOffset? at) => at?.ToLocalTime().ToString("dd MMM yyyy HH:mm:ss") ?? "—";
    private static readonly string[] Names = ["Singles","Pairs","Triples","Quadruples"];
    private TabletRun? imported;
    private TabletRun? Current => imported ?? (prior ? selected?.Last : selected?.Run);
    private bool FullScan => worker.UsesMarket && Batch.IsChecked==true;
    internal Action<TabletDelay>? DelayChanged;

    private void DisplayDelay()
    {
        var delay=TradeMarket.Delay;
        MinDelay.Text=delay.Minimum.ToString();
        MaxDelay.Text=delay.Maximum.ToString();
        DelayPanel.Header="Request timing · "+(delay.Minimum==delay.Maximum
            ? $"{delay.Minimum} s fixed" : $"{delay.Minimum}–{delay.Maximum} s random");
        DelayMessage.Text="";
    }

    private void ApplyDelay_Click(object sender,RoutedEventArgs e)
    {
        static bool Seconds(string text,out double seconds) => double.TryParse(text.Trim().Replace(',','.'),
            System.Globalization.NumberStyles.AllowDecimalPoint,System.Globalization.CultureInfo.InvariantCulture,out seconds);
        if (!Seconds(MinDelay.Text,out var min) || !Seconds(MaxDelay.Text,out var max) ||
            !new TabletDelay(min,max).Valid)
        {
            DelayMessage.Text=$"Use {TradeMarket.SearchCooldown.TotalSeconds}–600 seconds. Maximum must be at least minimum.";
            return;
        }
        TradeMarket.Delay=new(min,max);
        DelayChanged?.Invoke(TradeMarket.Delay);
        DisplayDelay();
        DelayPanel.IsExpanded=false;
    }

    private void Batch_Click(object sender,RoutedEventArgs e)
    {
        SearchMode.Text=FullScan
            ? "Full scan · All singles and pairs. Rate-limit waits resume automatically."
            : "Quick sample · Up to 10 listings per tablet";
        foreach (var card in cards.Values) Update(card);
    }

    private void ReportBatch_Click(object sender,RoutedEventArgs e)
    {
        Batch_Click(sender,e);
        if (Current is {} run) Primary.Content=ActionLabel(run);
    }

    public TabletAnalysisView()
    {
        InitializeComponent();
        Batch.SizeChanged+=(_,_)=>BatchLabel.MaxWidth=Math.Max(1,Batch.ActualWidth-34);
        ReportBatch.SizeChanged+=(_,_)=>ReportBatchLabel.MaxWidth=Math.Max(1,ReportBatch.ActualWidth-34);
        Sample.ItemsSource=Enumerable.Range(1,20);
        Sample.SelectedIndex=4;
        Quality.ItemsSource=new[]{"All evidence","Low","Medium","High"};
        Source.ItemsSource=new[]{"All sources","Observed","Estimate"};
        Sort.ItemsSource=new[]{"Price ↓","Price ↑","Evidence","Affix name"};
        Quality.SelectedIndex=Source.SelectedIndex=Sort.SelectedIndex=0;
        foreach (var name in Names)
        {
            var tab=new Button { Content=name, Tag=Tabs.Children.Count+1 };
            tab.Click+=(_,_)=> { size=(int)tab.Tag; Draw(); };
            Tabs.Children.Add(tab);
        }
        Report.SizeChanged+=(_,_)=>Summary.MaxHeight=Math.Max(100,Report.ActualHeight*.70);
        timer.Tick+=(_,_)=>Flush();
        Loaded+=(_,_)=> { if (Visibility==Visibility.Visible) Subscribe(); };
        Unloaded+=(_,_)=>Detach();
    }

    private void Subscribe()
    {
        if (subscribed) return;
        subscribed=true;
        worker.Changed+=Changed;
        worker.Fault+=Failed;
        timer.Start();
    }

    private void Detach()
    {
        worker.Changed-=Changed;
        worker.Fault-=Failed;
        timer.Stop();
        subscribed=false;
    }

    private sealed class Card(TabletPlan plan)
    {
        internal readonly TabletPlan Plan=plan;
        internal readonly TabletEta Eta=new();
        internal readonly Border Frame=new() { Margin=new(5), Padding=new(8), BorderThickness=new(1),
            Focusable=true, Background=new RadialGradientBrush(System.Windows.Media.Color.FromRgb(50,45,36),System.Windows.Media.Color.FromRgb(31,30,27)) { Center=new(.5,.32), RadiusX=.64, RadiusY=.65 } };
        internal readonly Grid ArtArea=new() { Margin=new(0,3,0,6) };
        internal readonly StackPanel Detail=new() { MaxWidth=216, Margin=new(6) };
        internal readonly Border Shade=new() { Background=new SolidColorBrush(System.Windows.Media.Color.FromArgb(218,6,8,11)) };
        internal readonly TabletScanBorder ScanBorder=new();
        internal readonly StackPanel Buttons=new();
        internal readonly Image Icon=new() { MaxWidth=100, MaxHeight=100, Stretch=Stretch.Uniform };
        internal readonly TextBlock Status=new() { TextAlignment=TextAlignment.Center, FontSize=13 };
        internal readonly StackPanel Info=new();
        internal readonly Border Badge=new() { HorizontalAlignment=System.Windows.HorizontalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Top, Background=new SolidColorBrush(System.Windows.Media.Color.FromRgb(64,50,31)),
            CornerRadius=new(3), Padding=new(6,1,6,2), Margin=new(0,5,0,0) };
        internal readonly Button Action=new();
        internal readonly Button View=new() { Content="Click to see details" };
        internal TabletRun? Run, Last;
        internal int Samples;
        internal bool Pinned;
    }

    internal async void Open(string context, ProjectStore? local=null, TabletAnalysis? analysis=null)
    {
        var version=++generation;
        if (local!=null && analysis!=null) { Detach(); store=local; worker=analysis; }
        Subscribe();
        Batch.Visibility=Show(worker.UsesMarket);
        DelayPanel.Visibility=Batch.Visibility;
        DisplayDelay();
        league=context;
        Warning.Text=Evaluation.Text="";
        ContextLabel.Text=league.Length==0 ? "PC · Choose a Price Check league in Settings to analyze." : $"{league}  ·  PC  ·  Non-unique Tablets  ·  Perfect rolls";
        selected=null;
        ShowGallery();
        Library.Visibility=Visibility.Collapsed;
        ImportButton.IsEnabled=false;
        cards.Clear();
        Tiles.Children.Clear();
        updates.Clear();
        var catalog=TabletCatalog.Current;
        Coverage.Text=$"{catalog.Affixes.Length} catalog affixes · {catalog.Unresolved.Length} unresolved descriptions excluded";
        Coverage.ToolTip=string.Join("\n",catalog.Unresolved);
        foreach (var item in catalog.Bases)
        {
            var card=new Card(catalog.Plan(item,league));
            cards[card.Plan.Context]=card;
            AddCard(card);
            _=Artwork(card,local==null);
        }
        try
        {
            var entries=cards.Values.ToArray();
            var (data,imports)=await Task.Run(()=>
            {
                worker.Recover();
                return (entries.Select(c=>(Card:c, Run:store.ReadTablet(c.Plan.Context,summary:true),
                    Last:store.ReadTablet(c.Plan.Context,true,true), Samples:store.Samples(c.Plan).Length)).ToArray(),store.SharedReports());
            });
            if (version!=generation) return;
            BindImports(imports);
            foreach (var entry in data)
            {
                var c=entry.Card;
                c.Samples=entry.Samples;
                c.Last=entry.Last;
                if (c.Run==null) c.Run=entry.Run;
                Update(c);
            }
        }
        catch(Exception ex) { Warning.Text="Could not read Tablet reports. "+ex.Message; }
    }

    private async Task Artwork(Card c,bool online)
    {
        c.Icon.Source=await icons.TabletAsync(c.Plan.Base,online);
        if (c.Icon.Source is System.Windows.Media.Imaging.BitmapSource bitmap && bitmap.PixelWidth<100)
            c.Icon.MaxHeight=c.Icon.MaxWidth=72;
        if (c.Icon.Source!=null && c.Icon.Parent is Grid grid) grid.Children[0].Visibility=Visibility.Collapsed;
        if (selected==c) { Art.Source=c.Icon.Source; Art.Visibility=Show(Art.Source!=null); }
    }

    private void AddCard(Card c)
    {
        var frame=c.Frame;
        AutomationProperties.SetName(frame,c.Plan.Base);
        var body=new DockPanel();
        var art=c.ArtArea;
        RenderOptions.SetBitmapScalingMode(c.Icon,BitmapScalingMode.HighQuality);
        art.Children.Add(new TextBlock { Text=c.Plan.Base.Split(' ')[0], HorizontalAlignment=System.Windows.HorizontalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center, FontFamily=new("Georgia"), FontSize=18, Foreground=(Brush)FindResource("GoldBrush") });
        art.Children.Add(c.Icon);
        var labels=new StackPanel();
        labels.Children.Add(new TextBlock { Text=c.Plan.Base, FontSize=16, FontFamily=new("Georgia"), Foreground=(Brush)FindResource("GoldBrush"),
            TextAlignment=TextAlignment.Center, Margin=new(0,0,0,3) });
        labels.Children.Add(c.Status);
        DockPanel.SetDock(labels,Dock.Bottom);
        body.Children.Add(labels);
        var layers=new Grid { Margin=new(-8), ClipToBounds=true };
        body.Margin=new(8);
        body.Children.Add(art);
        layers.Children.Add(body);
        c.Badge.Child=new TextBlock { Text="Finished early", FontSize=12, Foreground=(Brush)FindResource("GoldBrush") };
        layers.Children.Add(c.Badge);
        c.Shade.Child=new Viewbox { Child=c.Detail, StretchDirection=StretchDirection.DownOnly };
        frame.SizeChanged+=(_,_)=>c.Detail.MaxWidth=Math.Max(164,frame.ActualWidth-14);
        layers.Children.Add(c.Shade);
        layers.Children.Add(c.ScanBorder);
        c.Detail.Children.Add(c.Info);
        var buttons=c.Buttons;
        c.Action.Margin=c.View.Margin=new(0,9,0,0);
        c.View.Template=(ControlTemplate)FindResource("DetailLink");
        c.Action.Padding=c.View.Padding=new(4,5,4,5);
        c.Action.Style=(Style)FindResource("PrimaryButton");
        buttons.Children.Add(c.Action);
        buttons.Children.Add(c.View);
        c.Detail.Children.Add(buttons);
        frame.Child=layers;
        Tiles.Children.Add(frame);
        frame.MouseEnter+=(_,_)=> { c.Pinned=true; Reveal(c); };
        frame.MouseLeave+=(_,_)=> { c.Pinned=false; Reveal(c); };
        frame.IsKeyboardFocusWithinChanged+=(_,_)=>Reveal(c);
        void Activate()
        {
            if (c.Run!=null) View(c);
            else { c.Pinned=true; Reveal(c); c.Action.Focus(); }
        }
        frame.MouseLeftButtonUp+=(_,e)=> { if (!buttons.IsMouseOver) { e.Handled=true; Activate(); } };
        frame.KeyDown+=(_,e)=> { if (e.OriginalSource==frame && e.Key is Key.Enter or Key.Space) { e.Handled=true; Activate(); } };
        c.Action.Click+=(_,_)=>Start(c,ActionFor(c.Run));
        c.View.Click+=(_,_)=>View(c);
        Update(c);
        c.Action.IsEnabled=false;
    }

    private void Reveal(Card c)
    {
        bool on=c.Pinned || c.Frame.IsMouseOver || c.Frame.IsKeyboardFocusWithin;
        bool running=c.Run?.Status==TabletStatus.Running;
        c.Frame.BorderBrush=running ? TabletScanBorder.TrackBrush : (Brush)FindResource(on?"GoldBrush":"LineBrush");
        c.ScanBorder.Visibility=Show(running);
        c.Shade.Visibility=Show(on);
        c.Action.Visibility=Show(on && c.Run==null);
        if (!on) return;
        c.Info.Children.Clear();
        var source=c.Run is { Active:true, Maxima.Count:0 } ? c.Last : c.Run;
        var top=source?.Results.Values.Where(r=>r.Price>0)
            .OrderByDescending(r=>r.Price).ThenByDescending(r=>r.Quality).ThenBy(r=>r.Key,StringComparer.Ordinal).Take(4).ToArray() ?? [];
        void Line(string text,string color,string? full=null)
        {
            var line=new TextBlock { Text=text, Foreground=(Brush)FindResource(color), TextWrapping=TextWrapping.Wrap,
                TextAlignment=TextAlignment.Center, FontSize=13, Margin=new(0,2,0,2) };
            if (full!=null) AutomationProperties.SetName(line,full);
            c.Info.Children.Add(line);
        }
        foreach (var row in top)
        {
            var label=string.Join(" + ",row.Key.Split('|').Select(id=>ShortAffix(id).Replace(' ','\u00a0')));
            var price=(row.IsEstimate?"≈":"")+Price(row.Price);
            Line($"{label} ({price.Replace(' ','\u00a0')})","SuccessBrush",c.Plan.Label(row.Key)+" "+price);
        }
        if (top.Length==0) Line(c.Run?.State ?? (!worker.UsesMarket && c.Samples==0 ?
            "Use Price Check first" : c.Plan.Base),"GoldBrush");
    }

    private static TabletAction ActionFor(TabletRun? run) => run?.Status switch
    {
        TabletStatus.Running=>TabletAction.Pause,
        TabletStatus.Paused or TabletStatus.Interrupted=>TabletAction.Resume,
        TabletStatus.Errors=>TabletAction.Retry,
        _=>TabletAction.Analyze
    };

    private string ActionLabel(TabletRun? run) => FullScan && ActionFor(run)==TabletAction.Analyze
        ? "Start full scan" : run?.Status switch
    {
        TabletStatus.Completed=>"Refresh sample", TabletStatus.Canceled=>"Analyze again",
        null when worker.UsesMarket=>"Quick sample",
        TabletStatus.Errors=>"Retry failed searches", _=>ActionFor(run).ToString()
    };

    private static string RunningStatus(Card c,TabletRun run,DateTimeOffset now) =>
        $"{(c.Last!=null?"Refreshing":run.State)} · {run.Done}/{run.Searches.Count}\n{run.Stage} · {c.Eta.Label(run,now,true)}";

    private void Update(Card c)
    {
        var run=c.Run;
        c.Icon.Opacity=c.Last==null?.88:1;
        c.Status.Text=run==null?"Not analyzed":run.Status==TabletStatus.Completed?
            $"{run.State}\n{Stamp(run.Ended)}":
            run.Status==TabletStatus.Running?RunningStatus(c,run,DateTimeOffset.UtcNow):
            $"{run.State} · {run.Done}/{run.Searches.Count}\n{run.Stage}";
        c.Action.Content=ActionLabel(run);
        c.Action.IsEnabled=league.Length>0 && !busy && (worker.UsesMarket || c.Samples>0 || ActionFor(run)!=TabletAction.Analyze);
        AutomationProperties.SetName(c.Action,$"{c.Action.Content} {c.Plan.Base}");
        AutomationProperties.SetName(c.View,"View details for "+c.Plan.Base);
        c.View.Visibility=Show(run!=null);
        c.Badge.Visibility=Show(run is { FinishedEarly:true, Status:TabletStatus.Completed });
        c.Status.Foreground=(Brush)FindResource(run?.Status==TabletStatus.Completed?
            (run.Maxima.Count==0?"PendingBrush":"SuccessBrush"):"MutedBrush");
        AutomationProperties.SetName(c.Frame,c.Plan.Base+" · "+c.Status.Text+(run?.FinishedEarly==true?" · Finished early":""));
        Reveal(c);
    }

    private void Changed(TabletRun run)=>Dispatcher.InvokeAsync(()=>
    {
        if (!cards.TryGetValue(run.Plan.Context,out var c)) return;
        var known=updates.GetValueOrDefault(run.Plan.Context) ?? c.Run;
        if (known?.Id==run.Id && known.Revision>=run.Revision) return;
        updates[run.Plan.Context]=run;
        if (busy && selected==c || !run.Active || run.Status!=TabletStatus.Running) Flush();
    });

    private void Failed(string context,string message)=>Dispatcher.InvokeAsync(()=>
    {
        if (!cards.ContainsKey(context)) return;
        Flush();
        Warning.Text=message;
        busy=false;
        if (selected!=null) Draw();
        foreach (var c in cards.Values) Update(c);
    });

    private long lastCardSecond;
    private void Flush()
    {
        foreach (var (context,run) in updates)
        {
            var c=cards[context];
            c.Run=run;
            if (run.Status==TabletStatus.Completed) c.Last=run;
            Update(c);
            if (selected!=c || prior || imported!=null) continue;
            busy=false;
            Report.Visibility=Visibility.Visible;
            Draw();
        }
        updates.Clear();
        var now=DateTimeOffset.UtcNow;
        if (selected==null && lastCardSecond!=now.ToUnixTimeSeconds())
        {
            lastCardSecond=now.ToUnixTimeSeconds();
            foreach (var card in cards.Values)
                if (card.Run is { Status:TabletStatus.Running } active)
                    card.Status.Text=RunningStatus(card,active,now);
        }
        if (Current!=null) Timing(Current);
    }

    private async void View(Card c, bool previous=false)
    {
        var version=++generation;
        selected=c;
        prior=previous;
        busy=false;
        Warning.Text="";
        Enter(c);
        try
        {
            var run=await Task.Run(()=>store.ReadTablet(c.Plan.Context,previous));
            if (version!=generation || run==null) return;
            if (previous) c.Last=run;
            else if (c.Run==null || c.Run.Id!=run.Id || c.Run.Revision<=run.Revision) c.Run=run;
            Draw();
        }
        catch(Exception ex) { Warning.Text="Could not open report. "+ex.Message; }
    }

    private void Enter(Card c)
    {
        Gallery.Visibility=Visibility.Collapsed;
        Return.Visibility=Visibility.Visible;
        Return.Focus();
        Report.Visibility=Visibility.Visible;
        Art.Source=c.Icon.Source;
        Art.Visibility=Show(Art.Source!=null);
        Title.Text=c.Plan.Base;
        Correction.Clear();
        expanded.Clear();
        Rows.ItemsSource=null;
        SearchProgress.Visibility=Visibility.Collapsed;
        Phase.Text="Opening report…";
        MarketStatus.Text=Progress.Text=Conditions.Text=Details.Text=Counts.Text="";
        Actions.Visibility=Visibility.Collapsed;
        size=1;
        render++;
    }

    private void Start(Card c, TabletAction action,string target="")
    {
        if (busy || imported!=null) return;
        TabletRates? rates=null;
        if (action==TabletAction.Recalculate && Correction.Text.Trim()!="" && c.Run is {} old)
        {
            var parts=Correction.Text.Split('=',StringSplitOptions.TrimEntries);
            if (parts.Length!=2 || parts[0] is "" or "Exalted Orb" ||
                !decimal.TryParse(parts[1],out var value) || value<=0)
            {
                Warning.Text="Enter a currency and a positive Ex rate, e.g. Divine Orb=100.";
                return;
            }
            rates=new(league,DateTimeOffset.UtcNow,"Manual correction",new(old.Rates.Values){[parts[0]]=value});
        }
        busy=true;
        generation++;
        selected=c;
        prior=false;
        Warning.Text="";
        if (Gallery.IsVisible || action is TabletAction.Analyze or TabletAction.Recalculate) Enter(c);
        Actions.IsEnabled=false;
        _=worker.Execute(c.Plan,action,(int)Sample.SelectedItem,rates,c.Run?.Id,target,
            fullScan:FullScan && action==TabletAction.Analyze && target.Length==0);
    }

    private void SearchTrade_Click(object sender,RoutedEventArgs e)
    {
        if (!prior && worker.UsesMarket && selected is {} c && c.Run?.Status==TabletStatus.Completed &&
            sender is Button { Tag:string key })
            Start(c,TabletAction.Analyze,key);
    }

    private void Action_Click(object sender,RoutedEventArgs e)
    {
        if (selected!=null) Start(selected,sender==FinishEarly?TabletAction.FinishEarly:sender==Cancel?TabletAction.Cancel:sender==Recalculate?
            TabletAction.Recalculate:ActionFor(selected.Run));
    }
    private void Previous_Click(object sender,RoutedEventArgs e) { if (selected!=null) View(selected,!prior); }
    private void ShowGallery()
    {
        imported=null;
        busy=false;
        prior=false;
        render++;
        Report.Visibility=Visibility.Collapsed;
        Gallery.Visibility=Visibility.Visible;
        Return.Visibility=Visibility.Collapsed;
    }
    private void Back_Click(object sender,RoutedEventArgs e)
    {
        generation++;
        if (selected==null) return;
        var c=selected;
        selected=null;
        ShowGallery();
        Update(c);
        c.Frame.Focus();
    }
}
