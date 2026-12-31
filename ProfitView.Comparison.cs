using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Poe2BuildSync.Crafting;
using Button=System.Windows.Controls.Button;

namespace Poe2BuildSync;

public partial class ProfitView
{
    private readonly List<TargetAsk> _asks=[];
    private int _eligible;
    private bool _interrupted;
    private string MarketCoverage()
    {
        int n=_asks.Select(a=>a.Family.Id).Distinct().Count();
        return _eligible==0 ? "Chosen upgrade" :
            (_interrupted ? "Partial results   ·   " : "")+$"{n} of {_eligible} modifiers priced";
    }
    private ForgeRoutes? _routes;
    private SaleForecast[] _ranked=>_routes?.For(IsGamble) ?? [];
    private bool IsGamble=>GambleRoute.IsChecked==true;

    private void ClearComparisons(bool keepAsks=false)
    {
        if (!keepAsks)
        {
            _asks.Clear();
            _eligible=0;
            _interrupted=false;
        }
        _routes=null;
        ResetBranchAdvice();
        CompareTargets.Visibility=Comparisons.Visibility=Comparison.Visibility=Visibility.Collapsed;
        Comparison.Children.Clear();
    }

    private void CompareTargets_Click(object sender,RoutedEventArgs e)
    {
        Mode(false);
        Comparisons.IsExpanded=true;
        ReportScroll.UpdateLayout();
        Comparisons.BringIntoView();
    }

    private void AutoPick_Click(object sender,RoutedEventArgs e)
    {
        UpdateGoalControls();
        if (!_sample && AutoPick.IsChecked==true && _eligible==0)
        {
            FilterChanged(sender,e);
            return;
        }
        SaveDraft();
        if (_ranked.Length>0 && _asks.Count>0) Present(SelectedTarget());
    }

    private void UpdateGoalControls()
    {
        var auto=AutoPick.IsChecked==true;
        MoreOptions.Visibility=Show(auto && _base?.Pool!=null);
        ManualGoal.Visibility=Show(!auto);
        PickHint.Text=!auto ? "Choose a modifier and its minimum roll." : IsGamble
            ? "Gamble favours valuable rolls, even if you lose money on average."
            : "Conservative picks the best average profit after costs, within your risk limit.";
    }

    private SaleForecast SelectedTarget()=>AutoPick.IsChecked==true ? _routes!.Automatic(IsGamble)! :
        _ranked.FirstOrDefault(r=>r.Matches(Goal,Minimum)) ?? _ranked[0];

    private async Task CompareAsks(ForgeRules rules,SaleScenario scenario,CancellationToken token)
    {
        SaleScenario[] inputs=_asks.Count==0 ? [scenario] : _asks.Select(ask=>scenario with
        {
            Target=ask.Family,Minimum=ask.Tier.Low!.Value,Hit=ask.Sample.Forecast!.Value
        }).ToArray();
        var combine=!_sample && _eligible>0;
        var routes=await Task.Run(()=>ForgeRoutes.Evaluate(rules,inputs,token,combine),token);
        token.ThrowIfCancellationRequested();
        _routes=routes;
        Present(SelectedTarget());
    }

    private void Route_Click(object sender,RoutedEventArgs e)
    {
        if (_routes!=null) Present(SelectedTarget(),reuseBranch:true);
        else { RefreshAdvice(); SaveDraft(); }
    }

    private void Present(SaleForecast target,bool reuseBranch=false)
    {
        if (_asks.Count>0)
        {
            _binding=true;
            try
            {
                Target.SelectedItem=target.Scenario.Target;
                Tier.SelectedItem=Tier.Items.OfType<Threshold>().First(x=>x.Row.Low==target.Scenario.Minimum);
                Hit.Text=Format(target.Scenario.Hit);
            }
            finally { _binding=false; }
        }
        if (Rolls.IsExpanded) ShowRolls();
        SaveDraft();
        Trials.Children.Clear();
        Decision.Children.Clear();
        Display(target.Report,target.Scenario);
        if (_asks.Count>0) DrawComparisons(target);
        if (!reuseBranch) ReevaluateBranch();
    }

    private static string ListingAge(SaleSample sample)=>sample.MedianAgeHours switch
    {
        null=>"",0=>"   ·   Median age <1h",int n when n<24=>$"   ·   Median age {n}h",
        int n=>$"   ·   Median age {n/24}d"
    };

    private void DrawComparisons(SaleForecast selected)
    {
        CompareTargets.Visibility=Show(Bench.Visibility==Visibility.Visible);
        CompareTargets.Content=_ranked.Length==1 ? "Why this price?" : $"Compare {_ranked.Length} upgrades";
        Comparisons.Header=_ranked.Length==1 ? "How we priced this upgrade" : $"Compare {_ranked.Length} upgrades";
        Comparison.Children.Clear();
        Comparisons.Visibility=Comparison.Visibility=Visibility.Visible;
        if (!_sample) Comparison.Children.Add(Line(MarketCoverage()+"   ·   At least 3 sellers per price","GoldBrush",13));
        Comparison.Children.Add(Line(selected.Scenario.Alternatives.Length>0 ?
            "The guide counts all priced rolls. Choose a row to target only that upgrade." :
            "Average profit for each upgrade compared with selling now","MutedBrush",13));
        foreach (var candidate in _ranked)
        {
            var ask=_asks.First(a=>candidate.Matches(a.Family,a.Tier.Low));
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
            if ((candidate.Report.Best ?? candidate.Report.Plans.FirstOrDefault()) is {} plan)
                body.Children.Add(Line($"{plan.Action}   ·   {Percent(plan.Outcome.Hit)} hit   ·   {Percent(plan.Outcome.Loss)} loss risk","MutedBrush",13));
            if (IsGamble && candidate.Report.Best is {} choice) body.Children.Add(Line(GambleSummary(choice.Outcome),"GoldBrush",12));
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
        Comparison.Children.Add(Line("Choose an upgrade to focus on it in the guide. Prices use the lower middle asking price in Ex.","MutedBrush",13));
    }
}
