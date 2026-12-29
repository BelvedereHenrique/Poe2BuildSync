using Poe2BuildSync.Crafting;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Button=System.Windows.Controls.Button;

namespace Poe2BuildSync;

public partial class TabletAnalysisView
{
    private void Timing(TabletRun run)
    {
        if (imported==null && run.Market==null && run.Local && run.Offers.Count==0 && run.Status==TabletStatus.Completed)
        {
            Progress.Text=selected?.Samples>0
                ? "This run had no saved offers. Refresh analysis to include newly saved listings."
                : "This older report had no saved offers. Refresh analysis to search trade now.";
            return;
        }
        var now=DateTimeOffset.UtcNow;
        var elapsed=(run.Ended ?? now)-run.Started;
        var duration=$"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        var next=run.Next;
        var deadline=TabletEta.Deadline(run);
        string wait=deadline>now && run.Status==TabletStatus.Running
            ? $" · {next?.Error??"Pacing"} · {TabletEta.Duration(deadline-now)} until next request" : "";
        var eta=selected?.Eta.Label(run,now)??"";
        var timing=(eta.Length>0?eta+" · ":"")+$"{duration} elapsed{wait}";
        if (run.Phase==0)
        {
            Progress.Text=$"{run.Requests} HTTP requests · {timing}";
            return;
        }
        var empty=run.Local ? "unmatched in sample" : "without verified listings";
        Progress.Text=$"{run.Done}/{run.Searches.Count} {(run.Local?"local checks":"searches")} · {run.Requests} HTTP requests · {run.Empty} {empty} · {run.Failed} failed\n"+
            timing+
            (run.Phase is 3 or 4?$" · {run.Position} combinations · batch {(run.Position+99)/100}":
             next!=null?$" · {run.Plan.Label(next.Key)}":"");
    }

    private void Draw()
    {
        if (Current is not {} run || selected==null) return;
        SearchProgress.Maximum=Math.Max(1,run.Searches.Count);
        SearchProgress.Value=run.Done;
        SearchProgress.Visibility=Show(run.Searches.Count>0);
        var p=run.Plan;
        Title.Text=$"{p.Base}  ·  {p.League}  ·  {p.Platform}";
        Conditions.Text=$"Available · Non-unique · {p.Uses} uses · Perfect rolls · Cheapest {run.SampleSize} · Asking prices";
        MarketStatus.Text="";
        if (imported!=null)
            MarketStatus.Text="Imported analysis · Read-only · Shared prices have not been independently verified.";
        else if (run.FullScan)
        {
            var next=run.Next;
            MarketStatus.Text=$"Full scan · {run.Offers.Count} verified listings · {run.RateLimits} rate limits"+
                (next?.Total is {} total ? $" · {next.Ids.Count} verified from {total} matches so far" : "");
        }
        if (run.Market is {} m)
        {
            string target=m.Key==""?"Quick sample":p.Label(m.Key);
            MarketStatus.Text=m.Checked==null ? $"{target} · {m.Total?.ToString()??"Waiting for"} trade matches":
                $"{target} · {m.Total} trade matches · {m.Returned} priced listings returned · {m.Matched} verified · {Stamp(m.Checked)}";
            if (m.Checked!=null && imported==null && !prior && run.Status==TabletStatus.Completed)
                MarketStatus.Text+="\nUse Search trade on a row to check that combination directly.";
        }
        Phase.Text=(imported!=null?"Shared report":prior?"Last completed":"Current run")+" · "+run.State+" · "+run.Stage+
            (run.FinishedEarly?" · Finished early":"")+
            (run.Status!=TabletStatus.Completed?" · Provisional scores may change":"")+
            (run.Error!=null?" · "+run.Error:"");
        Timing(run);
        Actions.Visibility=Visibility.Visible;
        Actions.IsEnabled=!busy;
        Primary.Content=ActionLabel(run);
        Primary.IsEnabled=worker.UsesMarket || ActionFor(run)!=TabletAction.Analyze || selected.Samples>0;
        Primary.Visibility=Show(!prior && imported==null);
        ReportBatch.Visibility=Show(!prior && imported==null && worker.UsesMarket && run.Status==TabletStatus.Completed);
        Cancel.Visibility=Show(!prior && imported==null && run.Active);
        FinishEarly.Visibility=Show(!prior && imported==null && run.Active && run.FullScan && run.Phase<=2);
        Previous.Content=prior?"Current run":"Last completed";
        Previous.Visibility=Show(imported==null && (prior || selected.Last!=null && selected.Last.Id!=run.Id));
        Recalculate.Visibility=Show(!prior && imported==null && run.Status==TabletStatus.Completed && run.Offers.Count>0);
        Correction.Visibility=CorrectionHint.Visibility=Recalculate.Visibility;
        ExportButton.Visibility=Show(run.Status is TabletStatus.Completed or TabletStatus.Errors);
        var validation=run.Validation;
        Details.Text=$"Started {Stamp(run.Started)} · Saved {Stamp(run.Saved)} · Ended {Stamp(run.Ended)}\n"+
            $"Catalog {p.Version} · Level ≤ {p.Level} · Algorithm {run.Algorithm} · {run.Offers.Count} {(imported==null?"offers":"sample offers")}\n"+
            $"Rates in Ex · {run.Rates.Source} · {Stamp(run.Rates.At)}\n"+
            string.Join(" · ",run.Rates.Values.Where(x=>run.Offers.Values.Any(o=>o.Currency==x.Key)).Select(x=>$"{x.Key} {x.Value:G5}"))+
            (run.FullScan?"\nEach search checks returned listing IDs in pages of ten. Partial means some evidence was unavailable.":
                "\nPartial coverage. Each live search samples up to ten listings. Targeted searches include earlier offers.")+
            " Extra affixes can affect asking prices. Each known seller contributes only their cheapest offer."+
            "\nTriples and quadruples use matching listings when available. The highest priced pair sets the minimum. Evidence quality does not predict sales."+
            (validation==null?"":$"\nHoldout groups {validation.Groups} · Median absolute error {Price(validation.MedianAbsoluteError)} · Ranking agreement {validation.Agreement?.ToString("P0")??"unavailable"}");
        foreach (Button b in Tabs.Children)
        {
            int n=(int)b.Tag;
            var count=n<=2?run.Searches.Keys.Count(k=>k.Contains('|')==(n==2)):run.Results.Values.Count(r=>r.Size==n);
            b.Content=$"{Names[n-1]} ({count})";
            b.Style=(Style)FindResource(n==size?"NavActive":"Nav");
        }
        RefreshRows();
    }

    private void FilterChanged(object sender,RoutedEventArgs e)
    {
        if (IsLoaded && selected!=null) RefreshRows();
    }

    private async void RefreshRows()
    {
        if (Current is not {} run) return;
        var request=++render;
        int n=size, quality=Quality.SelectedIndex,source=Source.SelectedIndex,sort=Sort.SelectedIndex;
        var terms=Required.Text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var rows=await Task.Run(()=>
        {
            var results=run.Results.Values.Where(r=>r.Size==n);
            if (n<=2) results=results.Concat(run.Searches.Values.Where(s=>s.Key.Contains('|')==(n==2) && !run.Results.ContainsKey(s.Key))
                .Select(s=>new TabletResult(s.Key,null,TabletQuality.Low,s.Error??"Pending",s.At??default,[])));
            var ranks=TabletPricing.Rank(results);
            var filtered=ranks.Where(r=>(quality<=0 || (int)r.Result.Quality==quality-1) &&
                (source<=0 || source==(r.Result.IsEstimate?2:1)) &&
                terms.All(t=>run.Plan.Label(r.Result.Key).Contains(t,StringComparison.OrdinalIgnoreCase)));
            var ordered=filtered.OrderBy(r=>r.Result.Price==null);
            var sorted=sort switch
            {
                1=>ordered.ThenBy(r=>r.Result.Price),
                2=>ordered.ThenByDescending(r=>r.Result.Quality),
                3=>ordered.ThenBy(r=>run.Plan.Label(r.Result.Key)),
                _=>ordered
            };
            bool first=true;
            return sorted.Select(r=>
            {
                bool header=first && r.Result.Price==null;
                if (header) first=false;
                return new Line(run,r,expanded,header,worker.UsesMarket && imported==null && !run.FullScan && !prior && run.Status==TabletStatus.Completed);
            }).ToArray();
        });
        if (request!=render) return;
        var old=(Rows.SelectedItem as Line)?.Key;
        var scroll=FindScroll(Rows);
        double offset=scroll?.VerticalOffset??0;
        var focused=Rows.IsKeyboardFocusWithin;
        Rows.ItemsSource=rows;
        if (old!=null) Rows.SelectedItem=rows.FirstOrDefault(r=>r.Key==old);
        scroll?.ScrollToVerticalOffset(offset);
        if (focused && Rows.SelectedItem!=null)
        {
            Rows.UpdateLayout();
            (Rows.ItemContainerGenerator.ContainerFromItem(Rows.SelectedItem) as ListBoxItem)?.Focus();
        }
        Counts.Text=n>=3 && run.Phase<3?"Waiting for pair analysis":
            $"{rows.Count(l=>l.Priced)} priced · {rows.Count(l=>!l.Priced)} unpriced"+
            (!run.Maxima.ContainsKey(n)?" · No data. No eligible sample yet.":"")+
            (n>=3?" · Matching listings and pair estimates":run.FullScan?" · Verified asking prices":" · Partial market coverage");
    }

    private static ScrollViewer? FindScroll(DependencyObject parent)
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
        {
            var child=VisualTreeHelper.GetChild(parent,i);
            if (child is ScrollViewer s) return s;
            if (FindScroll(child) is {} nested) return nested;
        }
        return null;
    }

    private sealed class Line(TabletRun run,TabletRank rank,HashSet<string> expanded,bool section,bool searchable)
    {
        private TabletResult Row=>rank.Result;
        public string Key=>Row.Key;
        public Visibility SearchVisibility=>Show(searchable && Row.Size<=2);
        public string SearchName=>"Search trade for "+Name;
        public bool Priced=>Row.Price!=null;
        public string? Section=>section?"Unpriced":null;
        private bool NoMatch => Row.Size<=2 && Row.Reason=="Empty" && Row.Raw==0;
        private string Reason
        {
            get
            {
                if (!NoMatch) return Row.Reason;
                if (run.Local && run.Market?.Key!=Key) return "Not found in sample";
                var total=run.Local ? run.Market?.Total : run.Searches.GetValueOrDefault(Key)?.Total;
                return total==0 ? "No trade matches" : "No verified matches in returned listings";
            }
        }
        public string Head=>Priced?$"#{rank.Rank}     {Price(Row.Price)}     ·     Score {rank.Score:0.##}":Reason;
        public string Name=>run.Plan.Label(Key);
        public string Meta=>NoMatch && run.Local && run.Market?.Key!=Key ? $"Checked {run.Offers.Count} saved listings locally" :
            Row.At==default || !Priced && run.Searches.GetValueOrDefault(Key)?.Status==SearchStatus.Pending?"Awaiting sample":(Row.IsEstimate?"Estimate":"Observed")+" · "+Row.Quality+
            (Row.At==default?"":$" · {Stamp(Row.At)}")+(Row.Truncated?" · Partial":"");
        public bool Expanded { get=>expanded.Contains(Key); set { if(value) expanded.Add(Key); else expanded.Remove(Key); } }
        public string Evidence
        {
            get
            {
                var parts=new List<string>{Reason};
                if (NoMatch && run.Local && run.Market?.Key!=Key)
                    return $"{Reason}. This row was checked against the sample only. Market availability is unknown.";
                if (Row.Size<=2)
                {
                    parts.Add($"{Row.Raw} matches · {Row.Eligible} convertible · {Row.Sellers} after seller filtering · {Row.Sample.Length} used"+
                        (Row.Dispersed?" · High dispersion":""));
                    if (run.Searches.GetValueOrDefault(Key) is {} s) parts.Add(s.Skipped
                        ? "Finished early · Based on listings collected before stopping."
                        : $"{s.Status} · {s.Attempts} attempts · {s.Error}");
                    if (Row.Factor!=null) parts.Add($"Pair factor {Row.Factor:0.###}× the higher single");
                    if (Row.Size==2) foreach(var id in Key.Split('|')) parts.Add($"{run.Plan.Label(id)} · {Price(run.Results.GetValueOrDefault(id)?.Price)}");
                }
                else
                {
                    parts.Add($"{Row.ObservedPairs}/{(Row.Size==3?3:6)} observed pairs · {Row.Incidental} matching listings");
                    if (Row.ListingMedian is {} median)
                        parts.Add($"Listing median {Price(median)} · {Row.Sample.Length} sellers used");
                    foreach(var pair in TabletPricing.Pairs(Key.Split('|')))
                    {
                        var descriptor=Row.Imputed!.Contains(pair)?"Imputed from singles":Row.Missing!.Contains(pair)?"Missing":
                            Price(run.Results.GetValueOrDefault(pair)?.Price);
                        parts.Add($"{(pair==Row.BestPair?"Highest · ":"")}{run.Plan.Label(pair)} · {descriptor}");
                    }
                }
                foreach(var id in Row.Sample)
                {
                    var o=run.Offers[id];
                    parts.Add($"{o.Amount} {o.Currency} → {Price(o.Ex)} · {Stamp(o.Collected)}\n"+string.Join(" · ",o.Lines));
                }
                return string.Join("\n",parts);
            }
        }
        public override string ToString()=>Head+" "+Name;
    }

    private async void Paste_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var raw=System.Windows.Clipboard.GetText();
            var context=league;
            var result=await Task.Run(()=>Evaluate(raw,context,store));
            if (context==league) Evaluation.Text=result;
        }
        catch(Exception ex) { Evaluation.Text="Could not evaluate copied item. "+ex.Message; }
    }

    internal static string Evaluate(string raw,string league,ProjectStore store)
    {
        var item=PriceItem.Parse(raw);
        var catalog=TabletCatalog.Current;
        var b=catalog.Bases.FirstOrDefault(b=>b.Name==item?.BaseType);
        if (b==null || item?.UniqueName!=null) return "Copy a non-unique Tablet in English first.";
        var plan=catalog.Plan(b,league);
        var run=store.ReadTablet(plan.Context,true);
        var match=plan.Match(item!.Filters.Where(f=>f.Group=="stat:explicit").Select(f=>f.RolledText??f.Label));
        var perfect=plan.Perfect(match.Rolls);
        var lines=new List<string>{$"{b.Name} · Perfect-roll reference · {b.Uses} uses"};
        foreach(var (key,actual) in match.Rolls)
            lines.Add(perfect.Contains(key)?"Match · "+actual:$"Different · {actual} → {plan.Label(key)}");
        foreach(var unknown in match.Unknown.Concat(item.Unsearchable.Select(m=>m.Text))) lines.Add("Unrecognized · "+unknown);
        if (run==null) lines.Add("No completed report for this league.");
        else
        {
            var subsets=run.Results.Values.Where(r=>r.Key.Split('|').All(match.Rolls.ContainsKey)).OrderByDescending(r=>r.Size);
            foreach(var r in subsets) lines.Add($"{plan.Label(r.Key)} · {Price(r.Price)}"+(r.IsEstimate?" estimate":""));
            if (!subsets.Any()) lines.Add("No compatible recognized subset.");
        }
        return string.Join("\n",lines);
    }
}
