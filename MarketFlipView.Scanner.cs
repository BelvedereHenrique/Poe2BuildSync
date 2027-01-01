using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Trading;
using Button=System.Windows.Controls.Button;

namespace Poe2BuildSync;

public partial class MarketFlipView
{
    private readonly FlipChecks _checks=new();
    private FlipResults? _results;
    private (ExchangeOffer Offer,DateTimeOffset At)? _other;
    private readonly HashSet<(string,string)> _skipped=[];
    private ScanTarget? _target;
    internal bool Scanning=>Scanner.Visibility==Visibility.Visible;
    internal int ScanSession {get;private set;}
    internal string[] ScanNames()=>Unit.Items.OfType<string>().ToArray();

    private void InitializeScan()
    {
        Lifetime.ItemsSource=new[]{"1 min","3 min","5 min","10 min"};
        Lifetime.SelectedIndex=1;
        Lifetime.SelectionChanged+=(_,_)=>{
            if (Lifetime.SelectedIndex<0) return;
            _checks.Minutes=new[]{1,3,5,10}[Lifetime.SelectedIndex];
            _checks.Expire(DateTimeOffset.UtcNow);
            ReloadEdits();
        };
        SkipPair.Click+=(_,_)=>{
            if (_target?.Step.Rate is {} rate) _skipped.Add((rate.From,rate.To));
            else _skipped.Clear();
            ClearOther();
            RenderScan();
        };
        UseOther.Click+=(_,_)=>{
            if (_other is {} scan) SaveScan(scan.Offer,scan.At);
        };
    }

    private void RebuildRates()
    {
        _rates=_sample ? FlipMarket.Empty.Quotes(FlipMarket.Sample)
            : _market.Quotes(_manual.Values.Concat(_checks.Rates));
        int count=_manual.Keys.Count(k=>_checks.Find(k.Item1,k.Item2)==null)+_checks.Count;
        Rates.Content=count>0 && !_sample ? $"Edit rates ({count})":"Edit rates";
    }

    internal void BeginScan(string key)
    {
        if (_sample) ToggleExample();
        CloseRates();
        ScanSession++;
        _skipped.Clear();
        ClearOther();
        ScanFeedback.Text="";
        ScanScroll.ScrollToTop();
        ScanKey.Text=key;
        Scanner.Visibility=Visibility.Visible;
        Market.Visibility=Visibility.Collapsed;
        RenderScan();
    }

    internal void EndScan()
    {
        ScanSession++;
        ClearOther();
        _target=null;
        Scanner.Visibility=Visibility.Collapsed;
        Market.Visibility=Visibility.Visible;
        ScanLog.Children.Clear();
    }

    private void ClearOther()
    {
        _other=null;
        UseOther.Visibility=Visibility.Collapsed;
    }

    private static string StockLabel(FlipRate rate)=>rate.Stock is long n ? $"Stock {N(n)}" : "Stock unknown";

    private void RenderScan(string? waiting=null)
    {
        if (!Scanning) return;
        var results=_results;
        var plan=results==null ? [] : FlipChecks.Plan(results.Display);
        _target=plan.FirstOrDefault(t=>!_skipped.Contains((t.Step.Rate.From,t.Step.Rate.To)));
        bool reset=_target==null && plan.Length>0;
        SkipPair.Visibility=Show(plan.Length>1 || reset);
        SkipPair.Content=reset?"Reset skips":"Skip";
        int unverified=(results?.Profitable??0)+(results?.ToCheck??0);
        ScanStatus.Text=results==null ? waiting??"Checking routes…" :
            $"{results.VerifiedCount} verified    ·    {unverified} unverified    ·    {_checks.Count} scanned";
        PairPriority.Text=_target==null ? reset ? "Remaining pairs skipped" : "Scan any pair" :
            _target.Routes==1 ? "Next pair    ·    1 route" : $"Next pair    ·    {_target.Routes} routes";
        Wanted.Text=_target is {} t ? "I want    "+t.Step.Rate.To : "Open Currency Exchange";
        Have.Visibility=Show(_target!=null);
        Have.Text=_target==null ? "" : "I have    "+_target.Step.Rate.From;
        PairGoal.Text=_target is {} goal
            ? $"Aim for {N(goal.Step.Get)} with up to {Amount(goal.Step.Available,goal.Step.Rate.From)}"
            : "Select a pair to add or refresh its rate.";
        ScanHint.Text=$"Hover Market Ratio until Stock appears. Press {ScanKey.Text} once.";
        BestChecked.Text=results?.Verified.FirstOrDefault() is {} best ?
            $"✓  {Amount(best.Cost,best.Legs[0].Rate.From)} → {N(best.Return)}    ·    +{P(best.Roi)} ROI    ·    {Gold(best.Gold)}" : "";
        BestChecked.Visibility=Show(BestChecked.Text.Length!=0);
        ScanLog.Children.Clear();
        if (_checks.Count==0)
            ScanLog.Children.Add(new TextBlock{Text="One capture per press. No images saved or orders placed.",
                Style=(Style)FindResource("Note")});
        foreach (var rate in _checks.Rates) ScanLog.Children.Add(ScanLine(rate));
    }

    private FrameworkElement ScanLine(FlipRate rate)
    {
        var line=new DockPanel{Margin=new Thickness(0,6,0,6)};
        var remove=new Button{Content="×",ToolTip="Remove this scan",Padding=new Thickness(9,3,9,3),
            Margin=new Thickness(6,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(remove,$"Remove scan from {rate.From} to {rate.To}");
        DockPanel.SetDock(remove,Dock.Right);
        remove.Click+=(_,_)=>{
            _checks.Remove(rate.From,rate.To);
            ScanFeedback.Text="";
            ClearOther();
            ReloadEdits();
            if (Editor.IsVisible && From.SelectedItem as string==rate.From && To.SelectedItem as string==rate.To)
                PairChanged();
        };
        line.Children.Add(remove);
        var text=new StackPanel();
        text.Children.Add(new TextBlock{Text=$"{Amount(rate.Give,rate.From)}  →  {Amount(rate.Get,rate.To)}",
            TextWrapping=TextWrapping.Wrap});
        text.Children.Add(new TextBlock{Text=$"{StockLabel(rate)}    ·    {rate.ScannedAt?.ToLocalTime():HH:mm:ss}"+
            (rate.GoldPerUnit is long fee ? $"    ·    {N(fee)} gold each":""),
            FontSize=13,TextWrapping=TextWrapping.Wrap,Foreground=Ink(rate.CheckedStock?"Success":"Pending")});
        line.Children.Add(text);
        return new Border{Child=line,BorderBrush=Ink("Line"),BorderThickness=new Thickness(0,1,0,0)};
    }

    internal void ScanMessage(string message)
    {
        ClearOther();
        ScanFeedback.Foreground=Ink("Pending");
        ScanFeedback.Text=message;
    }

    internal void ReadOffer(ExchangeOffer offer,DateTimeOffset at)
    {
        if (!Scanning) return;
        if (_results==null || _target?.Step.Rate is {} r && (r.From!=offer.From || r.To!=offer.To))
        {
            ScanMessage((_results==null?"Check this pair":"Different pair")+$"    ·    {Amount(offer.Give,offer.From)} → {Amount(offer.Get,offer.To)}");
            _other=(offer,at);
            UseOther.Visibility=Visibility.Visible;
            return;
        }
        SaveScan(offer,at);
    }

    private void SaveScan(ExchangeOffer offer,DateTimeOffset at)
    {
        ClearOther();
        if (DateTimeOffset.UtcNow-at>=TimeSpan.FromMinutes(_checks.Minutes))
        {
            ScanMessage("Scan expired. Check that price again.");
            return;
        }
        _checks.Record(offer,at);
        ScanScroll.ScrollToTop();
        _skipped.Remove((offer.From,offer.To));
        var amount=$"{Amount(offer.Give,offer.From)} → {Amount(offer.Get,offer.To)}";
        ScanFeedback.Foreground=Ink(offer.Stock!=null?"Success":"Pending");
        ScanFeedback.Text=offer.Stock is long stock ? $"✓  {amount}    ·    Stock {N(stock)}" :
            $"{amount}    ·    Stock unknown. Hover Market Ratio to verify.";
        if (offer.DifferentOrder)
            ScanFeedback.Text+=$"\nUsed Market Ratio. Order fields show {offer.OrderGive} for {offer.OrderGet}.";
        if (_target?.Step is {} step && step.Rate.From==offer.From && step.Rate.To==offer.To)
        {
            long possible=new FlipRate(offer.From,offer.To,offer.Give,offer.Get,FlipSource.Scan,
                Stock:offer.Stock).Receive(step.Available,1);
            if (possible<step.Get)
            {
                ScanFeedback.Foreground=Ink("Pending");
                ScanFeedback.Text+=$"\nOnly {N(possible)} of {N(step.Get)} for the previous route.";
            }
        }
        ReloadEdits();
    }

    private void GuideScanner(Spotlight guide,bool reduceMotion)
    {
        guide.Start([
            new(()=>ScanPrompt,"Choose the next pair","Match I want and I have in Currency Exchange. Waymark checks shared pairs first. Skip moves to the next pair."),
            new(()=>ScanHow,"Read one quote",$"Hover Market Ratio until Stock appears. Press {ScanKey.Text} once. Waymark reads one frame locally and sends no order."),
            new(()=>ScanSettings,"Keep prices fresh","Set how long each scan lasts. Only the first stock row counts. Expired scans fall back to your entered rate or historical estimates."),
            new(()=>ShowFlips,"Review verified flips","A verified route had enough stock on every step when scanned. Check the offers again before you spend.")
        ],reduceMotion,this);
    }
}
