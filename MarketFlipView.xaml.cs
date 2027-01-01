using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using Poe2BuildSync.Trading;
using Brush=System.Windows.Media.Brush;
using Button=System.Windows.Controls.Button;
using Image=System.Windows.Controls.Image;
using UserControl=System.Windows.Controls.UserControl;

namespace Poe2BuildSync;

public partial class MarketFlipView : UserControl
{
    private const string Any="Any currency";
    private readonly ItemIconService _icons=new();
    private readonly Func<string,CancellationToken,Task<FlipMarket>> _load;
    private readonly Dictionary<(string,string),FlipRate> _manual=[];
    private readonly DispatcherTimer _timer=new(){Interval=TimeSpan.FromSeconds(1)};
    private CancellationTokenSource? _download,_search;
    private TradeScope? _scope;
    private FlipMarket _market=FlipMarket.Empty;
    private FlipRate[] _rates=[];
    private bool _binding,_sample,_online,_refreshPaused;
    private DateTimeOffset _checked;
    private sealed record SavedSearch(FlipQuery Query,string Budget,string Gold,bool IncludeGold,FlipRoute? Selected);
    private SavedSearch? _before;
    private FlipRoute? _selectedRoute;
    private sealed record Row(FlipRoute Route,string Payout,string Rank,string Path,string Note,Brush Tone,Brush RankTone);

    public MarketFlipView():this(FlipFeed.Load) { }
    internal MarketFlipView(Func<string,CancellationToken,Task<FlipMarket>> load)
    {
        _load=load;
        InitializeComponent();
        InitializeScan();
        Depth.ItemsSource=new[]{2,3,4};
        Depth.SelectedIndex=2;
        GoldMode.ItemsSource=new[]{"ROI after gold","Per 100k gold"};
        GoldMode.SelectedIndex=0;
        OptionsChanged();
        foreach(var box in new[]{Depth,Via,GoldMode}) box.SelectionChanged+=(_,_)=>Changed();
        Unit.SelectionChanged+=(_,_)=>{
            if (_binding) return;
            Value.Clear();
            Changed();
        };
        foreach(var check in new[]{Liquid,Screen,IncludeGold}) check.Click+=(_,_)=>Changed();
        Budget.TextChanged+=(_,_)=>Changed(true);
        Value.TextChanged+=(_,_)=>Changed(true);
        Routes.SelectionChanged+=(_,_)=>ShowRoute();
        Refresh.Click+=(_,_)=>{
            if (_download==null) { _refreshPaused=false; Reload(); }
            else { _refreshPaused=true; _download.Cancel(); }
        };
        Example.Click+=(_,_)=>ToggleExample();
        Rates.Click+=(_,_)=>Edit();
        From.SelectionChanged+=(_,_)=>PairChanged();
        To.SelectionChanged+=(_,_)=>PairChanged();
        Give.TextChanged+=(_,_)=>CheckLot();
        Get.TextChanged+=(_,_)=>CheckLot();
        CloseEditor.Click+=(_,_)=>CloseRates();
        Save.Click+=(_,_)=>Apply();
        foreach (var box in new[]{Get,Give,Fee})
        {
            box.TextChanged+=(_,_)=>Error.Text="";
            box.KeyDown+=(_,e)=>{
                if (e.Key!=System.Windows.Input.Key.Enter || e.IsRepeat || !Editor.IsVisible) return;
                e.Handled=true;
                Apply();
            };
        }
        IsVisibleChanged+=(_,_)=>{
            if (!IsVisible)
            {
                _timer.Stop();
                _search?.Cancel();
                _download?.Cancel();
                _download=null;
                Refresh.Content="Refresh";
            }
            else if (_scope!=null) Activate();
        };
        _timer.Tick+=(_,_)=>{
            if (!_sample && _checks.Expire(DateTimeOffset.UtcNow))
            {
                ScanFeedback.Text="A scan expired. Check the refreshed route before trading.";
                ReloadEdits();
            }
            if (_online && !_sample && !_refreshPaused && NeedsRefresh && _download==null) Reload();
        };
    }

    private Brush Ink(string name)=>(Brush)FindResource(name+"Brush");

    internal void Guide(Spotlight guide,bool reduceMotion)
    {
        if (Scanning) { GuideScanner(guide,reduceMotion);return; }
        if (Editor.IsVisible)
        {
            guide.Start([
                new(()=>RatePair,"Match the exchange","Enter what you receive under I want and what you pay under I have. Waymark repeats this exact lot in whole multiples."),
                new(()=>RateActions,"Apply one direction","Enter gold per item received or leave the fee blank for an estimate when available. Press Enter to recalculate. No order is placed."),
                new(()=>SessionHeading,"Manage your rates","Refresh keeps your edits for this character and league until you switch or quit. A scan takes priority while it lasts."),
                new(()=>CloseEditor,"Return without saving","Back to route closes the editor. Changes only take effect when you apply them.")
            ],reduceMotion,this);
            return;
        }
        if (_sample)
        {
            guide.Start([
                new(()=>FilterStrip,"Try a sample flip","Start with 3 Divine Orbs. The example uses fixed rates for all three trades."),
                new(()=>Rankings,"Follow the trade","Trade 900 Exalted Orbs for 36 Chaos Orbs, then exchange those for 4 Divine Orbs. You gain 1 Divine Orb before gold."),
                new(()=>IncludeGold,"Compare gold costs","Choose Per 100k gold to compare efficiency, or enter your gold value per Divine to adjust ROI."),
                new(()=>Example,"Return to your search","Back to market restores your previous filters and rates. Sample offers never change your market data.")
            ],reduceMotion,this);
            return;
        }
        guide.Start([
            new(()=>FilterStrip,"Start with what you have","Choose your budget and currency. A flip returns to that currency in up to four trades. Pass through limits the search to one intermediate item."),
            new(()=>Refresh,"Refresh the market","Refresh checks for new hourly data and keeps your edits. You can review routes without opening PoE2 or capturing a screenshot."),
            new(()=>Options,"Filter uncertain prices","5× volume requires five times your order in each hour. The 20% filter compares the lower hourly rate with poe.ninja. Your own rates bypass both."),
            new(()=>Rankings,"Read the results","",Hint:()=>Routes.HasItems
                ? "Verified means stock covered every step when scanned. Ranked uses conservative prices. Check prices means the gain depends on offers you still need to confirm."
                : "Profitable routes appear here. If the list stays empty, try a different budget, enter your own rates or choose Try example."),
            new(()=>Rates,"Enter your own offer","Use Edit rates to add a pair, or Enter rate on a step to check the whole lot against your budget. For a two-trade flip, supply both directions."),
            new(()=>ValidateGame,"Optional in-game check","Select the pair in PoE2 and hover Market Ratio. One keypress reads the price and first stock row for all routes using that direction."),
            new(()=>IncludeGold,"Account for gold","Fees are shown separately by default. Rank by profit per 100,000 gold or set a gold value for adjusted ROI. Both exclude unknown fees."),
            new(()=>Example,"Try the three-Divine example","Follow a sample trade through Exalted Orbs and Chaos Orbs. Back to market restores your search.")
        ],reduceMotion,this);
    }
    private static Visibility Show(bool condition)=>condition ? Visibility.Visible : Visibility.Collapsed;
    private static string N(long x)=>x.ToString("N0",CultureInfo.InvariantCulture);
    private static string P(decimal x)=>x.ToString("0.##%",CultureInfo.InvariantCulture);
    private static string UnitName(string unit)=>unit switch {
        "Divine Orb"=>"Div", "Exalted Orb"=>"Ex", "Chaos Orb"=>"Chaos", "Regal Orb"=>"Regal",_=>unit
    };
    private static string Amount(long value,string name)=>N(value)+" "+UnitName(name);
    private static string Gold(decimal? value)=>value?.ToString("N0",CultureInfo.InvariantCulture) is string s ? s+" gold" : "Gold unknown";
    private static bool Whole(string s,out long number)=>long.TryParse(s.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out number) && number>0;

    internal void Reset()
    {
        _search?.Cancel();
        _download?.Cancel();
        _download=null;
        _timer.Stop();
        _market=FlipMarket.Empty;
        _rates=[];
        _manual.Clear();
        EndScan();
        _checks.Clear();
        _results=null;
        _checking=null;
        _scope=null;
        _binding=true;
        _before=null;
        _selectedRoute=null;
        _refreshPaused=false;
        _checked=default;
        _sample=false;
        _online=false;
        Editor.Visibility=Visibility.Collapsed;
        Detail.Visibility=Visibility.Visible;
        Routes.ItemsSource=null;
        Edits.Children.Clear();
        Steps.Children.Clear();
        _binding=false;
    }

    internal void Open(TradeScope scope,bool online)
    {
        if (_scope==scope) return;
        Reset();
        _scope=scope;
        _online=online;
        Configure(new("Divine Orb",3,Turnover:5,CrossCheck:true));
        if (IsVisible) Activate();
    }

    private bool NeedsRefresh => _checked==default || ((_market.Hour!=ExchangeHour.LastHour ||
        _market.PriorTrades==null || _market.Prices.Length==0) && DateTimeOffset.UtcNow-_checked>=TimeSpan.FromMinutes(5));

    private void Activate()
    {
        _timer.Start();
        if (!_sample && _checks.Expire(DateTimeOffset.UtcNow))
        {
            RebuildRates();
            if (Editor.IsVisible) { ListEdits(); RateHint(); }
        }
        Status();
        if (_online && !_sample && !_refreshPaused && _download==null && NeedsRefresh) Reload();
        else Changed();
    }

    private void Configure(FlipQuery query)
    {
        _binding=true;
        Budget.Text=query.Budget.ToString();
        Depth.SelectedItem=query.Trades;
        Screen.IsChecked=query.CrossCheck;
        Liquid.IsChecked=query.Turnover>=5;
        IncludeGold.IsChecked=query.GoldValue!=null || query.PerGold;
        GoldMode.SelectedIndex=query.PerGold ? 1:0;
        Value.Text=query.GoldValue?.ToString()??"";
        Example.Content=_sample ? "Back to market":"Try example";
        Rates.IsEnabled=Refresh.IsEnabled=ValidateGame.IsEnabled=!_sample;
        Refresh.Content=_download!=null ? "Cancel":"Refresh";
        UpdateRates(query.Start,query.Via);
        _binding=false;
        OptionsChanged();
    }

    private void UpdateRates(string start,string? via)
    {
        RebuildRates();
        var preferred=ExchangeHour.Units;
        var names=preferred.Concat(ExchangeItems.Fees.Keys.Concat(_rates.SelectMany(r=>new[]{r.From,r.To}))
            .Order(StringComparer.OrdinalIgnoreCase)).Distinct().ToArray();
        Unit.ItemsSource=names;
        Unit.SelectedItem=start;
        Via.ItemsSource=new[]{Any}.Concat(names).ToArray();
        Via.SelectedItem=via??Any;
        Status();
    }

    private void Status()
    {
        if (_sample)
        {
            var first=FlipMarket.Sample[0];
            Source.Text=$"Example only    ·    {first.Give} {first.From} → " +
                string.Join(" → ",FlipMarket.Sample.Select(r=>$"{r.Get:N0} {r.To}"));
            Warning.Text="These are your sample lots. Back to market restores your search.";
            return;
        }
        string ggg="GGG unavailable";
        if (_market.Hour is long hour)
        {
            var start=DateTimeOffset.FromUnixTimeSeconds(_market.PriorTrades==null ? hour : hour-3600);
            var end=DateTimeOffset.FromUnixTimeSeconds(hour+3600);
            var until=start.Date==end.Date ? end.ToString("HH:mm") : end.ToString("dd MMM HH:mm");
            ggg=$"GGG  {start:dd MMM HH:mm}–{until} UTC   ·   {_market.Trades.Length:N0} pairs";
        }
        var ninja=_market.ReferenceAt is {} at ? $"poe.ninja checked {at:HH:mm} UTC   ·   {_market.Prices.Length} prices" : "poe.ninja unavailable";
        Source.Text=_download!=null ? "Checking two hours of GGG trades and poe.ninja prices…" :
            $"{ggg}     |     {ninja}"+(_manual.Count>0 ? $"     |     {_manual.Count} session rate"+(_manual.Count==1?"":"s"):"");
        Warning.Text=(_refreshPaused ? "Refresh canceled. Select Refresh to resume. " : "")+
            (_download==null && _market.Notice!="" ? _market.Notice+" " : "")+
            (_checks.Count>0 ? $"{_checks.Count} scanned   ·   Valid for {_checks.Minutes} min. ":"")+
            "GGG rates are historical. Recheck stock before trading.";
    }

    private async void Reload()
    {
        if (_scope==null || !_online || _sample || _download!=null) return;
        using var cts=new CancellationTokenSource();
        _download=cts;
        var scope=_scope;
        Refresh.Content="Cancel";
        Status();
        // Keep the last completed search usable until the refreshed quotes arrive.
        if (_results==null) Changed();
        FlipMarket? market=null;
        try
        {
            market=await Task.Run(()=>_load(scope.League,cts.Token),cts.Token).ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(cts.IsCancellationRequested) {}
        catch(Exception ex) when (ex is System.IO.IOException or ArgumentException or InvalidOperationException or FormatException or OverflowException)
        {
            market=FlipMarket.Empty with {Notice="Could not read the exchange. Try Refresh."};
        }
        // The view can move between the desktop and overlay during a download.
        // Recheck the request on its dispatcher before touching any WPF state.
        if (Dispatcher.HasShutdownStarted) return;
        try
        {
            await Dispatcher.InvokeAsync(()=>
            {
                if (_download!=cts) return;
                _download=null;
                Refresh.Content="Refresh";
                if (!cts.IsCancellationRequested && market!=null) LoadMarket(market);
                else
                {
                    Status();
                    if (_results==null) Changed();
                }
            });
        }
        catch (TaskCanceledException) when (Dispatcher.HasShutdownStarted) {}
    }

    internal void LoadMarket(FlipMarket market)
    {
        _market=market;
        _checked=DateTimeOffset.UtcNow;
        _binding=true;
        UpdateRates(Unit.SelectedItem as string??"Divine Orb",Via.SelectedItem as string);
        _binding=false;
        if (Editor.IsVisible) RateHint();
        if (_download==null) Changed();
    }

    private FlipQuery? Query(out string problem)
    {
        problem="";
        if (!Whole(Budget.Text,out var max) || max>1000000) problem="Enter a budget of 1 to 1,000,000 whole units.";
        string unit=Unit.SelectedItem as string??"Divine Orb";
        string? via=Via.SelectedItem as string;
        if (unit==via) problem="Pick a different currency to pass through.";
        bool gold=IncludeGold.IsChecked==true,perGold=gold && GoldMode.SelectedIndex==1;
        long? value=null;
        if (gold && !perGold)
        {
            if (!Whole(Value.Text,out var v)) problem=$"Enter how much gold you would spend to earn 1 {UnitName(unit)}.";
            else value=v;
        }
        if (problem!="") return null;
        return new(unit,max,(int)Depth.SelectedItem,via==Any ? null:via,Liquid.IsChecked==true ? 5:2,
            value,Screen.IsChecked==true,perGold);
    }

    private void OptionsChanged()
    {
        GoldSettings.Visibility=Show(IncludeGold.IsChecked==true);
        Value.Visibility=ValueLabel.Visibility=Show(GoldMode.SelectedIndex==0);
        ValueLabel.Text="gold / "+UnitName(Unit.SelectedItem as string??"Divine Orb");
    }

    private async void Changed(bool delay=false)
    {
        if (_binding || _scope==null) return;
        OptionsChanged();
        _search?.Cancel();
        using var cts=new CancellationTokenSource();
        _search=cts;
        var token=cts.Token;
        try
        {
            var query=Query(out string problem);
            var rates=_rates;
            _results=null;
            Routes.ItemsSource=null;
            Empty.Text="";
            string wait=_download!=null && rates.Length==0 ? "Checking the exchange…" : "Ranking whole lots…";
            Summary.Text=query==null ? "Check your inputs":wait;
            Blank(query==null ? problem : wait);
            if (Scanning) RenderScan(query==null ? problem : wait);
            if (query==null) return;
            if (delay) await Task.Delay(250,token);
            if (rates.Length==0 && _download!=null) return;
            // Even a single cycle can have many valid lot sizes with custom rates.
            var results=rates.Length==0 || _sample
                ? MarketFlip.Search(rates,query,token) :
                await Task.Run(()=>MarketFlip.Search(rates,query,token),token);
            if (token.IsCancellationRequested) return;
            if (Dispatcher.CheckAccess()) Present(query,results);
            else await Dispatcher.InvokeAsync(()=>{if (!token.IsCancellationRequested) Present(query,results);});
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested) {}
        finally { if (_search==cts) _search=null; }
    }

    private void Present(FlipQuery query,FlipResults results)
    {
        string order=query.PerGold ? "Profit / 100k gold":query.GoldValue!=null ? "ROI after gold":"ROI";
        _results=results;
        Summary.Text=(results.VerifiedCount>0?$"{N(results.VerifiedCount)} verified   ·   ":"")+
            $"{N(results.Profitable)} ranked   ·   {N(results.ToCheck)} to check   ·   {order} ↓";
        Summary.ToolTip=$"{N(results.Checked)} paths tested. {results.UnknownFees} lacked fees. Up to {MarketFlip.DisplayLimit} per group. Ranked routes pass the two-hour price range check or use your own rates.";
        Routes.ItemsSource=results.Display.Select(r=>ToRow(r,query)).ToArray();
        if (Scanning) RenderScan();
        if (Routes.Items.Count!=0)
        {
            // Price, lot size and rank can all change without changing the route.
            var previous=_selectedRoute;
            var match=previous==null ? null : Routes.Items.OfType<Row>().FirstOrDefault(row=>
                row.Route.Legs.Select(l=>l.Rate.From).SequenceEqual(previous.Legs.Select(l=>l.Rate.From)));
            if (match!=null) Routes.SelectedItem=match;
            else Routes.SelectedIndex=0;
            Routes.ScrollIntoView(Routes.SelectedItem);
            return;
        }

        Empty.Text=_rates.Length==0 ? "Refresh or add your own rates." : "No qualifying flips";
        bool incomplete=!_sample && (_market.Hour==null || _market.PriorTrades==null);
        Blank(_rates.Length==0 ? "No exchange rates yet":incomplete ? "Waiting for two hours of prices":"No qualifying profit estimate");
        Breakdown.Text=_rates.Length==0 ? "Enter the lots you see in PoE2 or try the example." :
            query.Trades==2 ? "Enter or scan both directions to check a two-trade flip." :
            incomplete ? "Refresh later or enter the offers you see in PoE2 under Edit rates." :
            query.CrossCheck && _market.Prices.Length==0 && !_sample ? "Turn off the 20% filter to use GGG without poe.ninja." :
            "Try a different budget or currency. Isolated trades and extreme price differences are always excluded.";
        Tip.Text=results.UnknownFees>0 ? $"{results.UnknownFees} paths skipped because a gold fee was missing." : "";
    }

    private Row ToRow(FlipRoute route,FlipQuery query)
    {
        string rank=query.PerGold ? route.Score.ToString("0.####")+" / 100k":"+"+P(route.Score);
        var parts=route.Legs.Skip(1).Select(l=>UnitName(l.Rate.From));
        bool flagged=route.NeedsCheck || route.Legs.Any(l=>l.Rate.Outlier || !l.Rate.Lot && (l.Rate.Reference==null || l.Rate.Limit(5)<l.Give));
        string suffix=route.Legs.Any(l=>l.Rate.Source==FlipSource.Manual)?"   ·   Edited":"";
        string status=route.Verified ? "✓ Verified" : route.NeedsCheck ? "Check prices" : $"{route.Legs.Length} trades";
        return new(route,$"{N(route.Cost)} → {Amount(route.Return,query.Start)}",route.NeedsCheck ? "If filled  "+rank : rank,
            string.Join("  →  ",parts),$"{status}   ·   {Gold(route.Gold)}"+suffix,Ink(route.Verified?"Success":flagged?"Pending":"Muted"),
            Ink(route.Verified?"Success":flagged?"Pending":"Gold"));
    }

    private void Blank(string heading)
    {
        Heading.Text=heading;
        Breakdown.Text=Tip.Text="";
        Steps.Children.Clear();
    }

    private void ShowRoute()
    {
        if (Routes.SelectedItem is not Row row || Query(out _) is not {} query) return;
        var route=row.Route;
        _selectedRoute=route;
        string title=route.Verified ? "✓ Verified" : _sample ? "Example" : route.Legs.All(l=>l.Rate.Lot) ? "Your rates" : "Two-hour range";
        string payout=$"+{Amount(route.Profit,query.Start)}    ·    {P(route.Roi)} ROI";
        Blank(route.NeedsCheck ? "Check prices in PoE2" : $"{title}    ·    {payout}");
        Detail.ScrollToTop();
        string extra=query.GoldValue!=null ? $"    ·    {P(route.Score)} after gold" :
            query.PerGold ? $"    ·    {route.Score:0.####} per 100k gold":"";
        Breakdown.Text=$"Use {N(route.Cost)} of {Amount(query.Budget,query.Start)}    ·    {Gold(route.Gold)}"+extra;
        if (route.NeedsCheck) Breakdown.Text=$"If all orders fill    ·    {payout}    ·    {Gold(route.Gold)}"+extra;
        int n=0;
        foreach(var leg in route.Legs) Step(++n,leg,route.NeedsCheck,query.Turnover);
        Tip.Text=(route.Verified?"Stock covered each trade when scanned. Offers can change. ":
            route.NeedsCheck?"Confirm all offers before the first trade. ":"")+
            "Gold is estimated per item received. Spare items don’t count toward profit.";
    }

    private void Step(int index,FlipLeg leg,bool check,int turnover)
    {
        var rate=leg.Rate;
        var box=new StackPanel{Margin=new Thickness(6,7,7,7)};
        var line=new DockPanel();
        var art=new Image{Width=34,Height=34,Margin=new Thickness(0,0,10,0),Source=MaterialSymbols.Draw(rate.To)};
        line.Children.Add(art);
        if (!_sample)
        {
            var edit=new Button{Content=rate.Lot?"Edit":"Enter rate",Padding=new Thickness(9,4,9,4),Margin=new Thickness(6,0,0,0),
                ToolTip="Replace this trade with the amounts shown in PoE2",VerticalAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(edit,$"{edit.Content} for {rate.From} to {rate.To}");
            edit.Click+=(_,_)=>Edit(leg);
            DockPanel.SetDock(edit,Dock.Right);
            line.Children.Add(edit);
            if (_online) LoadArt(art,rate.To);
        }
        var text=new StackPanel();
        TextBlock Label(string value,string color,int size)=>new(){Text=value,FontSize=size,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap};
        bool target=check && !rate.Lot;
        string spare=!target && leg.Spare>0 ? $"    ·    Keep {N(leg.Spare)}":"";
        long limit=Math.Min(leg.Available,rate.Limit(turnover));
        string give=target ? $"Spend up to {N(limit)}" : $"Give {N(leg.Give)}";
        text.Children.Add(Label($"{index}.   {give} × {rate.From}"+spare,"Muted",13));
        text.Children.Add(Label($"{(target?"Need":"Get")} {N(leg.Get)} × {rate.To}","Gold",16));
        line.Children.Add(text);
        box.Children.Add(line);
        string source=rate.Source switch {
            FlipSource.Ggg=>$"GGG {(target?"history":"range")}   ·   {rate.HourlyVolume/(decimal)(target?limit:leg.Give):0.#}× min volume",
            FlipSource.Scan=>$"Scanned {rate.ScannedAt?.ToLocalTime():HH:mm:ss}   ·   "+StockLabel(rate),
            FlipSource.Manual=>"Your rate", FlipSource.Example=>"Example",_=>"poe.ninja   ·   Volume unknown"};
        var note=Label(source+"   ·   "+Gold(leg.Gold),"Muted",12);
        if (rate.Reference is decimal reference)
        {
            decimal delta=(decimal)rate.Get/rate.Give/reference-1;
            note.Text+=$"   ·   {(rate.Lot?"":"Avg ")}{delta:+0.0%;-0.0%;0%} vs poe.ninja";
            if (rate.Outlier) note.Foreground=Ink("Pending");
        }
        else if (!rate.Lot) { note.Text+="   ·   No reference";note.Foreground=Ink("Pending"); }
        box.Children.Add(note);
        if (target && CheckPrice(leg,turnover) is string issue) box.Children.Add(Label(issue,"Pending",13));
        Steps.Children.Add(new Border{Child=box,BorderBrush=Ink("Line"),BorderThickness=new Thickness(0,1,0,0)});
    }

    internal static string? CheckPrice(FlipLeg leg,int turnover)
    {
        var r=leg.Rate;
        if (r.Lot) return null;
        if (r.Worst==null) return "Incomplete price range. Enter the offer from PoE2.";
        long possible=r.Receive(leg.Available,turnover,true);
        if (possible>=leg.Get) return null;
        long needed=r.Needed(leg.Get,true);
        var (give,get)=r.Price(true);
        if (get>give)
            return $"Recorded low of {(decimal)get/give:0.####} per {UnitName(r.From)}   ·   Only {N(possible)} of {N(leg.Get)}";
        return $"Recorded high of {(decimal)give/get:0.####} {UnitName(r.From)} each   ·   Need {Amount(needed,r.From)}   ·   Only {N(possible)} of {N(leg.Get)}";
    }

    private async void LoadArt(Image image,string name)
    {
        var icon=await _icons.GetAsync(name,null,CancellationToken.None,fullSize:false);
        if(icon!=null) image.Source=icon;
    }
}
