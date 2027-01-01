using Poe2BuildSync.Crafting;
using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush=System.Windows.Media.Brush;
using Button=System.Windows.Controls.Button;
using TextBox=System.Windows.Controls.TextBox;

namespace Poe2BuildSync;

public partial class ProfitView
{
    private static decimal Read(TextBox field,string label,bool signed=false)
    {
        if (!decimal.TryParse(field.Text.Replace(',','.'),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,out var amount) || amount>1_000_000_000 || amount<(signed ? -1_000_000_000 : 0))
            throw new ArgumentException($"Enter a valid {label}.");
        return amount;
    }
    private static int Level(TextBox field) => int.TryParse(field.Text,out var n) && n>=1 && n<=100 ?
        n : throw new ArgumentException("Item levels must be between 1 and 100.");

    private async void Check_Click(object sender,RoutedEventArgs e) => await CheckMarket();

    // Keep only successful observations in this profile. A manual check or
    // resuming a saved path always fetches a new observation.
    private readonly List<(PriceFilter[] Query,MarketCheck Result)> _quotes=[];
    private static bool SameQuery(PriceFilter[] a,PriceFilter[] b) =>
        a.Length==b.Length && a.Zip(b).All(pair=>
            (pair.First with {ModifierLines=null})==(pair.Second with {ModifierLines=null}) &&
            (pair.First.ModifierLines ?? []).SequenceEqual(pair.Second.ModifierLines ?? []));

    internal Task CheckMarket() => Run(token=>Research(token,false));

    private async Task Research(CancellationToken token,bool reuse)
    {
        if (_item==null || _base==null || _sample) return;
        if (_league.Length==0) throw new ArgumentException("Set your trade league in Settings first.");
        if (!int.TryParse(Sellers.Text,out var count) || count is <3 or >10)
            throw new ArgumentException("Choose 3 to 10 sellers.");
        var filters=_filters.Where(f=>f.Check.IsChecked==true).Select(f=>f.Box==null ? f.Filter :
            f.Filter with {Value=new PriceRange(Read(f.Box,"minimum for "+f.Filter.Label,true))}).ToArray();
        var market=new ProfitMarket(_item,_base.Name,Level(MinLevel),Level(MaxLevel),filters,
            Target.SelectedItem as SaleFamily,(Tier.SelectedItem as Threshold)?.Row.Low ?? 0);
        bool automatic=AutoPick.IsChecked==true && _base.Pool!=null;
        if (automatic) market=market with {Target=null,Minimum=0};
        var current=market.Filters(false);
        var league=_league;
        _forecast=null;
        _scenario=null;
        ClearComparisons();
        RefreshAdvice();
        RefreshMaterials();
        Origin.Text="Virtual rolls only   ·   Your item stays unchanged";
        UpdateForecast();
        if (automatic)
        {
            AdviceTitle.Text="Checking comparable items…";
            AdviceLabel.Text=MatchSummary();
        }
        Decision.Children.Clear();
        Evidence.Children.Clear();
        Trials.Children.Clear();
        ReportScroll.ScrollToTop();
        Sell.Clear(); Hit.Clear();
        Status.Text="Checking exchange rates…";
        ExchangeHour? rates=null;
        try
        {
            if (_store!.Latest() is { Current:true } cached) rates=cached;
            else
            {
                rates=await Task.Run(()=>ExchangeHour.Download(new BootCatalog().Rules.MarketIds,token),token);
                token.ThrowIfCancellationRequested();
                _store.Cache(rates);
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is not OutOfMemoryException)
        {
            Evidence.Children.Add(Line("Exchange unavailable. Using Ex listings only. "+ex.Message,"PendingBrush"));
        }
        token.ThrowIfCancellationRequested();
        SetCosts(rates);
        var oldest=DateTimeOffset.MaxValue;
        async Task<MarketCheck> Get(PriceFilter[] query,string label)
        {
            Status.Text="Searching trade   ·   "+label;
            var now=DateTimeOffset.UtcNow;
            _quotes.RemoveAll(x=>x.Result.League!=league || x.Result.Checked>now ||
                now-x.Result.Checked>=TimeSpan.FromMinutes(5));
            var cached=reuse ? _quotes.LastOrDefault(x=>SameQuery(query,x.Query)).Result : null;
            var check=cached ?? await Search(league,query,token,until=>Dispatcher.InvokeAsync(()=>
            {
                if (!token.IsCancellationRequested && _work?.Token==token)
                    Status.Text=$"{label}   ·   Trade cooldown until {until.LocalDateTime:HH:mm:ss}";
            }));
            token.ThrowIfCancellationRequested();
            if (cached==null)
            {
                _quotes.RemoveAll(x=>SameQuery(query,x.Query));
                if (_quotes.Count>=32) _quotes.RemoveAt(0);
                _quotes.Add((query,check));
            }
            if (check.Checked<oldest) oldest=check.Checked;
            return check;
        }
        var baseline=market.Summarize(await Get(current,"Current item"),false,rates,count);
        ShowSample("Current item",baseline);
        if (baseline.Estimate is {} nowPrice) Sell.Text=Format(nowPrice);
        if (_base.Pool is not {} pool)
        {
            if (_tree!=null && Sell.Text.Length>0) Origin.Text=$"Virtual rolls only   ·   Current ask {Sell.Text} Ex at {oldest.LocalDateTime:HH:mm}";
            Status.Text="Sale comparison only. No craft evaluated.";
            return;
        }
        if (baseline.Estimate==null)
        {
            AdviceTitle.Text="Too few comparable sellers";
            Notice.Text=Status.Text=AdviceLabel.Text="Clear a roll or widen the item levels, then check again.";
            return;
        }
        var asks=new List<TargetAsk>();
        int verified=0;
        var unavailable=new HashSet<string>();
        int groupSize=ProfitMarket.MaxUpgradesPerSearch;
        async Task SearchBatch(ProfitMarket[] batch,string label)
        {
            int offset=0;
            while (offset<batch.Length)
            {
                token.ThrowIfCancellationRequested();
                int end=Math.Min(offset+groupSize,batch.Length);
                var pending=batch[offset..end].Where(s=>!unavailable.Contains(s.Target!.Id)).ToArray();
                if (pending.Length==0) { offset=end; continue; }
                var query=automatic ? ProfitMarket.BatchFilters(pending) : pending[0].Filters(true);
                MarketCheck check;
                try { check=await Get(query,label); }
                catch (TradeQueryRejected ex) when (automatic && ex.TooComplex &&
                    pending.Length>1 && !token.IsCancellationRequested)
                {
                    // Retry only the unpriced part with fewer alternatives. Keep every
                    // required roll and carry the smaller size into subsequent groups.
                    groupSize=pending.Length/2;
                    AdviceLabel.Text="Trade needs a smaller search. Keeping your required rolls.";
                    continue;
                }
                catch (NotSupportedException ex) when (!token.IsCancellationRequested)
                {
                    Evidence.Children.Add(Line("Unavailable   ·   "+ex.Message,"PendingBrush"));
                    int index=ex.Data[nameof(PriceFilter)] is PriceFilter {AnyUpgrade:true} failed ?
                        Array.IndexOf(query,failed) : -1;
                    if (index>=query.Length-pending.Length)
                    {
                        // Only the unresolved optional stat may be removed.
                        // This fails during query construction, before a search is sent.
                        var skip=pending[index-(query.Length-pending.Length)];
                        unavailable.Add(skip.Target!.Id);
                        continue;
                    }
                    return;
                }
                verified+=pending.Length;
                foreach (var scope in pending)
                {
                    var family=scope.Target!;
                    var tier=family.Tiers.First(t=>t.Low==scope.Minimum);
                    var sample=scope.Summarize(check,true,rates,count);
                    var ask=new TargetAsk(family,tier,sample,automatic ? "Market comparison" : "Chosen upgrade");
                    if (sample.Forecast!=null)
                    {
                        asks.Add(ask);
                        if (!automatic) Hit.Text=Format(sample.Forecast.Value);
                    }
                    ShowSample(ask.Label,sample);
                }
                offset=end;
            }
        }
        if (automatic)
        {
            asks.AddRange(market.Discover(pool,baseline.Check,rates,count));
            var batches=market.Batches(pool,baseline,rates,asks);
            _eligible=batches.Sum(b=>b.Length)+asks.Count(a=>a.Tier.Low==a.Family.Tiers.Max(t=>t.Low));
            try
            {
                for (int i=0;i<batches.Length;i++)
                {
                    AdviceTitle.Text=$"Comparing upgrades   ·   {i+1} of {batches.Length}";
                    AdviceLabel.Text=$"{asks.Count} priced so far   ·   {MatchSummary()}";
                    await SearchBatch(batches[i],AdviceTitle.Text);
                }
                if (MoreResearch.IsChecked==true)
                    foreach (var batch in ProfitMarket.Widen(batches,asks))
                    {
                        AdviceTitle.Text="Checking more rolls…";
                        await SearchBatch(batch,AdviceTitle.Text);
                    }
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or MarketDelay)
            {
                _interrupted=true;
                Evidence.Children.Add(Line("Search stopped   ·   "+
                    (ex is TradeQueryRejected rejected ? rejected.Explanation : ex.Message),"PendingBrush"));
                if (asks.Count==0) throw;
            }
        }
        else await SearchBatch([market],"Chosen upgrade");
        token.ThrowIfCancellationRequested();
        if (asks.Count==0)
        {
            AdviceTitle.Text=verified==0 ? "Target filter unavailable" : "Too few comparable sellers";
            Notice.Text=Status.Text=AdviceLabel.Text=verified==0 ? "Check the trade filters in Advanced." :
                "No upgrade had three comparable sellers. Clear a roll or widen the search in Advanced.";
            return;
        }
        _asks.AddRange(asks);
        AdviceTitle.Text="Comparing crafting costs and odds…";
        AdviceLabel.Text=MarketCoverage();
        await Calculate(token);
        Origin.Text=$"Virtual rolls only   ·   Asking prices as of {oldest.LocalDateTime:HH:mm}";
    }

    private async void Solve_Click(object sender,RoutedEventArgs e) => await Run(Calculate);

    private async Task Calculate(CancellationToken token)
    {
        if (_base?.Sandbox is not {} rules || Target.SelectedItem is not SaleFamily target ||
            Tier.SelectedItem is not Threshold tier) return;
        Decision.Children.Clear();
        var costs=_prices.Where(p=>!string.IsNullOrWhiteSpace(p.Value.Text))
            .ToDictionary(p=>p.Key,p=>Read(p.Value,p.Key+" cost"));
        var vaal=new Dictionary<ForgeProcess,decimal>();
        foreach (var (kind,field) in new[]{(ForgeProcess.CorruptOnly,VaalUnchanged),(ForgeProcess.Socket,VaalSocket),
            (ForgeProcess.Enchant,VaalEnchant),(ForgeProcess.Reroll,VaalReroll)})
            if (!string.IsNullOrWhiteSpace(field.Text)) vaal[kind]=Read(field,"Vaal resale price");
        var anchors=_filters.Where(x=>x.Check.IsChecked==true).Select(x=>x.Filter.RolledText).ToHashSet();
        decimal finished=string.IsNullOrWhiteSpace(Hit.Text) && AutoPick.IsChecked==true && _asks.Count>0 ?
            _asks[0].Sample.Forecast!.Value : Read(Hit,"hit price");
        var scenario=new SaleScenario(target,tier.Row.Low!.Value,Read(Sell,"sell now value"),finished,
            Read(Miss,"miss price"),string.IsNullOrWhiteSpace(Budget.Text) ? 10_000_000_000m : Read(Budget,"spend cap"),costs)
        {
            Depth=(int)Depth.SelectedItem,
            MaxLossRisk=RiskPercent/100d,
            Retained=rules.Initial.Mods.Where(x=>x.Text.Split('\n').Any(anchors.Contains)).Select(x=>x.Id).ToArray(),
            LostHit=string.IsNullOrWhiteSpace(LostHit.Text) ? null : Read(LostHit,"lost modifier resale price"),
            Corruption=vaal
        };
        if (scenario.Salvage>scenario.Sell) throw new ArgumentException("On miss cannot exceed Sell now in this model.");
        if (scenario.Hit<=0) throw new ArgumentException("Enter a positive price for a successful craft.");
        Status.Text="Evaluating Conservative and Gamble…";
        await CompareAsks(rules,scenario,token);
        ReportScroll.ScrollToTop();
    }

    private Brush Ink(string key) => (Brush)FindResource(key);
    private TextBlock Line(string text,string brush="TextBrush",double size=13) => new()
    {
        Text=text, Foreground=Ink(brush),FontSize=size, TextWrapping=TextWrapping.Wrap,
        VerticalAlignment=VerticalAlignment.Center, Margin=new(0,3,5,3)
    };

    private void ShowSample(string label,SaleSample sample)
    {
        var row=new DockPanel {Margin=new(0,12,0,0)};
        var open=new Button {Content="View trade",ToolTip=sample.Check.Link};
        open.Click+=(_,_)=>
        {
            try { TradeMarket.Open(sample.Check.Link); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) {Status.Text=ex.Message;}
        };
        DockPanel.SetDock(open,Dock.Right);
        row.Children.Add(open);
        string value=sample.Estimate is {} price ? DisplayCost(price)+" Ex" : "Too few sellers";
        row.Children.Add(Line($"{label}   ·   {value}","GoldBrush",15));
        Evidence.Children.Add(row);
        Evidence.Children.Add(Line($"{sample.Check.Total:N0} matches   ·   {sample.Check.Listings.Length} fetched   ·   {sample.Prices.Length} sellers   ·   {sample.Check.Checked.LocalDateTime:HH:mm}","MutedBrush"));
        if (sample.Stronger>0 || sample.Unverified>0)
            Evidence.Children.Add(Line($"Excluded   ·   {sample.Stronger} stronger items   ·   {sample.Unverified} unmatched rolls","PendingBrush",13));
        if (sample.Estimate!=null)
            Evidence.Children.Add(Line($"Quick {DisplayCost(sample.Quick!.Value)}   ·   Market {DisplayCost(sample.Estimate.Value)}   ·   Optimistic {DisplayCost(sample.Optimistic!.Value)} Ex"+ListingAge(sample),"MutedBrush",13));
        if (sample.Prices.Length>0)
            Evidence.Children.Add(Line("Lowest asks per seller in Ex   ·   "+string.Join("   /   ",sample.Prices.Select(x=>x.ToString("0.####"))),"MutedBrush"));
    }

    private static string Money(double n) => n is >0 and <.005 ? "<0.005" : n is <0 and >-.005 ? "−<0.005" :
        n.ToString("+#,0.##;-#,0.##;0",CultureInfo.InvariantCulture);
    private static string Percent(double p) => p is >0 and <.0005 ? "<0.05%" :
        p is >.9995 and <.999999999999 ? ">99.95%" : (100*p).ToString("0.#",CultureInfo.InvariantCulture)+"%";

    private void Display(SaleReport report,SaleScenario scenario)
    {
        _forecast=report;
        _scenario=scenario;
        RefreshAdvice();
        RefreshMaterials();
        UpdateForecast();
        Limits.IsExpanded=report.Plans.Length==0;
        var best=report.Best;
        var first=best ?? report.Plans.FirstOrDefault();
        var summary=new StackPanel();
        string accent=best!=null && best.Outcome.Loss<.5 ? "SuccessBrush" : "GoldBrush";
        Notice.Text=(_sample ? "Practice" : _asks.Count>0 ? "Asking prices" : "Your estimates")+
            "   ·   Original item   ·   "+(report.Gamble ? "Gamble" : "Conservative");
        var title=Line(best?.Action ?? (first==null || report.Gamble ? "No priced path to this upgrade" : "Skip this craft"),accent,21);
        title.FontFamily=(System.Windows.Media.FontFamily)FindResource("SerifFont");
        summary.Children.Add(title);
        summary.Children.Add(Line(scenario.Alternatives.Length>0 ? UpgradeSummary(scenario) :
            (best==null ? "Upgrade checked   " : "Aim for   ")+scenario.Target.Text.Replace("#",scenario.Minimum.ToString()),"TextBrush",15));
        summary.Children.Add(Line(SaleValues(scenario),"TextBrush",15));
        if (first!=null && best==null && !report.Gamble)
            summary.Children.Add(Line(SellReason(report,scenario,first),"TextBrush",14));
        if (best!=null)
            summary.Children.Add(Line($"First step {DisplayCost(best.FirstCost)} Ex   ·   {Money(best.Outcome.Net)} Ex average profit   ·   {Percent(best.Outcome.Loss)} chance of loss",
                best.Outcome.Net<0 ? "DangerBrush" : "TextBrush",14));
        if (report.Gamble && best!=null) summary.Children.Add(Line(GambleSummary(best.Outcome),"GoldBrush",13));
        if (!_sample && _filters.Count>0 && _asks.Count>0)
            summary.Children.Add(Line(MatchSummary(),scenario.Retained.Length==0 ? "PendingBrush" : "MutedBrush"));
        if (first==null) summary.Children.Add(Line("Check your budget and currency costs."));
        Decision.Children.Add(new Border {Background=Ink("PanelBrush"),Padding=new(14,10,12,10),Child=summary});
        var detail=new StackPanel();
        if (first!=null)
        {
            var result=first.Outcome;
            detail.Children.Add(Line($"First step   ·   {first.Action}","TextBrush"));
            detail.Children.Add(Line($"Average {Money(result.Net)} Ex vs selling   ·   {Percent(result.Hit)} hit   ·   {Percent(result.Loss)} loss risk",
                result.Net<0 ? "DangerBrush" : accent,15));
            detail.Children.Add(Line($"First spend {first.FirstCost:0.####} Ex   ·   Average spend {result.Spend:0.####} Ex   ·   Worst result {Money(result.Worst)} Ex","MutedBrush"));
            detail.Children.Add(Line($"Estimate   ·   Up to {report.Depth} paid steps"+(report.Limited ? "   ·   Search limit reached" : ""),"MutedBrush"));
            Decision.Children.Add(new Expander {Header="What happens after the first step?",Content=detail,Margin=new(0,12,0,0)});
            foreach (var group in first.Branches.GroupBy(b=>b.Roll))
            {
                if (group.Count()==1)
                {
                    var b=group.Single();
                    detail.Children.Add(Line($"{Percent(b.Chance)}   {b.Roll}   →   {b.Next}"));
                }
                else detail.Children.Add(Line($"{Percent(group.Sum(b=>b.Chance))}   {group.Key}   →   Recheck the new item. The next step depends on the modifier."));
            }
            var alternatives=new StackPanel();
            foreach (var plan in report.Plans)
            {
                var m=plan.Outcome;
                alternatives.Children.Add(Line(plan.Action,"TextBrush",14));
                alternatives.Children.Add(Line($"{Money(m.Net)} Ex   ·   {Percent(m.Hit)} hit   ·   {Percent(m.Loss)} loss risk   ·   {m.Spend:0.####} Ex avg. spend","MutedBrush"));
            }
            if (report.Plans.Length>1)
                Decision.Children.Add(new Expander {Header=$"Compare {report.Plans.Length} ways to start", Content=alternatives,Margin=new(0,8,0,0)});
        }
        var extra=report.Missing.Length>0 ? $"Missing costs   ·   {string.Join(", ",report.Missing)}" : "";
        if (!_sample) Coverage.Text=$"Craft of Exile weights   ·   {_fetched.LocalDateTime:dd MMM HH:mm}\n"+Model+"\n\n"+extra;
        string counts=report.Missing.Length==0 ? "" : $"   ·   {report.Missing.Length} missing costs";
        if (report.Limited) counts+=$"   ·   Compared {report.Depth} of {scenario.Depth} steps";
        if (report.OverBudget>0) counts+=$"   ·   {report.OverBudget} above cap";
        Status.Text=(_sample ? "Example only" : _asks.Count>0 ? MarketCoverage() : "Based on the entered prices")+"   ·   "+report.Plans.Length+
            (report.Plans.Length==1 ? " starting action" : " starting actions")+counts;
    }

    private void Grade_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (!_binding && Rolls.IsExpanded) ShowRolls();
    }
    private void Rolls_Expanded(object sender,RoutedEventArgs e)
    {
        if (e.OriginalSource==Rolls) ShowRolls();
    }
    private void ShowRolls()
    {
        if (_base?.Pool is not {} pool || Target.SelectedItem is not SaleFamily goal) return;
        var grade=BootActions.All.Single(a=>a.Currency==Grade.SelectedItem as string && a.Omen==null);
        var groups=ProfitPlanner.Rolls(pool,grade.Floor).GroupBy(x=>x.Family)
            .OrderByDescending(g=>g.Key==goal).ThenByDescending(g=>g.Sum(r=>r.Probability)).ToList();
        PoolRows.Children.Clear();
        PoolHint.Text=groups.Count==0 ? "All slots filled. Compare replacement paths above." : $"One roll   ·   {groups.Count} available modifier families   ·   Expand a family to see its required levels and weights.";
        foreach (var group in groups)
        {
            var detail=new StackPanel {Margin=new(12,0,0,6)};
            foreach (var entry in group.OrderByDescending(g=>g.Row.Level))
            {
                var row=entry.Row;
                string value=row.Low==null ? "" : row.Low==row.High ? $"   ·   {row.Low}" : $"   ·   {row.Low}–{row.High}";
                detail.Children.Add(Line($"{Percent(entry.Probability)}{value}   ·   iLvl {row.Level}   ·   weight {row.Weight}","MutedBrush"));
            }
            PoolRows.Children.Add(new Expander {Header=$"{Percent(group.Sum(x=>x.Probability))}   {group.Key}",
                Content=detail,IsExpanded=group.Key==goal});
        }
    }
}
