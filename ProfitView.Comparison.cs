using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Poe2BuildSync.Crafting;
using Button=System.Windows.Controls.Button;

namespace Poe2BuildSync;

public partial class ProfitView
{
    private sealed record ComparedTarget(TargetAsk Ask,SaleScenario Scenario,SaleReport Report)
    {
        public SaleOutcome? Outcome=>Report.Plans.FirstOrDefault()?.Outcome;
    }

    private readonly List<TargetAsk> _asks=[];
    private ComparedTarget[] _ranked=[];

    private void ClearComparisons(bool keepAsks=false)
    {
        if (!keepAsks) _asks.Clear();
        _ranked=[];
        CompareTargets.Visibility=Comparison.Visibility=Visibility.Collapsed;
        Comparison.Children.Clear();
    }

    private void CompareTargets_Click(object sender,RoutedEventArgs e)
    {
        Mode(false);
        ReportScroll.UpdateLayout();
        Comparison.BringIntoView();
    }

    private void AutoPick_Click(object sender,RoutedEventArgs e)
    {
        if (AutoPick.IsChecked==true && _ranked.Length>0) Present(_ranked[0]);
    }

    private async Task CompareAsks(ForgeRules rules,SaleScenario scenario,CancellationToken token)
    {
        var asks=_asks.ToArray();
        var results=new List<ComparedTarget>();
        int depth=scenario.Depth;
        // A state limit can shorten one target's search. Rank every target
        // at the deepest horizon all of them completed, on the same budget.
        do
        {
            foreach (var ask in asks)
            {
                if (results.Any(r=>r.Ask==ask && r.Report.Depth==depth)) continue;
                token.ThrowIfCancellationRequested();
                Status.Text=$"Evaluating   ·   {ask.Label}";
                var input=scenario with {Target=ask.Family,Minimum=ask.Tier.Low!.Value,Hit=ask.Sample.Forecast!.Value,Depth=depth};
                var report=await Task.Run(()=>rules.Optimize(input,token),token);
                token.ThrowIfCancellationRequested();
                results.RemoveAll(r=>r.Ask==ask);
                results.Add(new(ask,input with {Depth=scenario.Depth},report with {Limited=report.Depth<scenario.Depth}));
                depth=report.Depth;
            }
        } while (results.Any(r=>r.Report.Depth!=depth));
        _ranked=results.OrderByDescending(r=>r.Outcome?.Net).ThenBy(r=>r.Outcome?.Loss)
            .ThenBy(r=>r.Outcome?.Spend).ThenByDescending(r=>r.Ask.Matches(Goal,Minimum)).ToArray();
        var selected=_ranked.FirstOrDefault(r=>r.Ask.Matches(Goal,Minimum));
        Present(AutoPick.IsChecked==true || selected==null ? _ranked[0] : selected);
    }

    private void Present(ComparedTarget target)
    {
        _binding=true;
        try
        {
            Target.SelectedItem=target.Ask.Family;
            Tier.SelectedItem=Tier.Items.OfType<Threshold>().First(x=>x.Row==target.Ask.Tier);
            Hit.Text=Format(target.Scenario.Hit);
        }
        finally { _binding=false; }
        if (Rolls.IsExpanded) ShowRolls();
        SaveDraft();
        Trials.Children.Clear();
        Decision.Children.Clear();
        Display(target.Report,target.Scenario);
        DrawComparisons(target);
    }

    private static string ListingAge(SaleSample sample)=>sample.MedianAgeHours switch
    {
        null=>"",0=>"   ·   Median age <1h",int n when n<24=>$"   ·   Median age {n}h",
        int n=>$"   ·   Median age {n/24}d"
    };

    private void DrawComparisons(ComparedTarget selected)
    {
        CompareTargets.Visibility=Show(Bench.Visibility==Visibility.Visible);
        CompareTargets.Content=_ranked.Length==1 ? "Market evidence" : $"Compare {_ranked.Length} targets";
        Comparison.Children.Clear();
        Comparison.Visibility=Visibility.Visible;
        var heading=Line("Target comparison","GoldBrush",16);
        Comparison.Children.Add(heading);
        Comparison.Children.Add(Line("First step   ·   Average gain vs selling now   ·   All prices in Ex","MutedBrush",12));
        foreach (var candidate in _ranked)
        {
            var ask=candidate.Ask;
            var sample=ask.Sample;
            var picked=candidate==selected;
            var body=new StackPanel();
            var header=new DockPanel();
            var profit=Line(candidate.Outcome==null ? "Unpriced" : Money(candidate.Outcome.Net)+" Ex",
                candidate.Outcome==null ? "MutedBrush" : candidate.Outcome.Net>0 ? "SuccessBrush" : "DangerBrush",15);
            DockPanel.SetDock(profit,Dock.Right);
            header.Children.Add(profit);
            header.Children.Add(Line((picked ? "✓  " : "")+ask.Label,picked ? "GoldBrush" : "TextBrush",15));
            body.Children.Add(header);
            if (candidate.Report.Plans.FirstOrDefault() is {} plan)
                body.Children.Add(Line($"{plan.Action}   ·   {Percent(plan.Outcome.Hit)} hit   ·   {Percent(plan.Outcome.Loss)} loss risk","MutedBrush",13));
            var metrics=new System.Windows.Controls.Primitives.UniformGrid {Columns=3};
            void Price(string name,decimal? value,string tone)
            {
                metrics.Children.Add(Line($"{name}  {DisplayCost(value!.Value)}",tone,13));
            }
            Price("Quick",sample.Quick,"MutedBrush");
            Price("Forecast",sample.Forecast,"TextBrush");
            Price("Optimistic",sample.Optimistic,"MutedBrush");
            body.Children.Add(metrics);
            body.Children.Add(Line($"{ask.Source}   ·   {sample.Prices.Length} sellers"+ListingAge(sample),"MutedBrush",12));
            var button=new Button
            {
                Style=(Style)FindResource("TargetRow"),Content=body,Margin=new(0,3,0,2),
                Background=Ink(picked ? "PanelBrush" : "ContentBrush"),
                BorderBrush=Ink(picked ? "GoldBrush" : "LineBrush"),
                ToolTip=$"Use {ask.Label}   ·   Median ask {DisplayCost(sample.Estimate!.Value)} Ex"
            };
            AutomationProperties.SetName(button,"Use "+ask.Label);
            button.Click+=(_,_)=>
            {
                AutoPick.IsChecked=false;
                Present(candidate);
                Mode(true);
            };
            Comparison.Children.Add(button);
        }
        Comparison.Children.Add(Line("Choose a row to keep that target. The forecast uses the lower middle asking price.","MutedBrush",12));
    }
}
