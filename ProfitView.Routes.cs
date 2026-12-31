using System.Windows;
using Poe2BuildSync.Crafting;

namespace Poe2BuildSync;

public partial class ProfitView
{
    private CancellationTokenSource? _branchWork;
    private ForgeRoutes? _branch;
    internal Task BranchReady {get;private set;}=Task.CompletedTask;
    private int RiskPercent=>RiskLimit.SelectedItem is string s ? int.Parse(s.TrimEnd('%')) : 50;

    private SaleForecast? Active(bool gamble)
    {
        if (_tree is {Cursor:>=0}) return _branch?.Automatic(gamble);
        var rows=_routes?.For(gamble);
        if (rows==null) return null;
        return AutoPick.IsChecked==true ? _routes?.Automatic(gamble) :
            rows.FirstOrDefault(x=>x.Matches(Goal,Minimum)) ?? rows.FirstOrDefault();
    }

    private static string GambleSummary(SaleOutcome outcome)=>outcome.Win>0 ?
        $"Best hit {Money(outcome.BestHitNet)} Ex   ·   {Percent(outcome.Win)} chance of a profitable hit" :
        "No profitable hit at these prices";

    private string MatchSummary()
    {
        int n=_filters.Count(f=>f.Check.IsChecked==true);
        return n==0 ? "Base only. No rolls required." : $"{n} of {_filters.Count} rolls required.";
    }

    private static string SaleValues(SaleScenario s)
    {
        if (s.Alternatives.Length==0) return $"As is  {DisplayCost(s.Sell)} Ex     →     With upgrade  {DisplayCost(s.Hit)} Ex";
        var quotes=s.Alternatives.Select(q=>q.Price).Append(s.Hit).ToArray();
        string range=quotes.Min()==quotes.Max() ? DisplayCost(s.Hit) : $"{DisplayCost(quotes.Min())}–{DisplayCost(quotes.Max())}";
        return $"As is  {DisplayCost(s.Sell)} Ex     →     Priced upgrades  {range} Ex";
    }

    private static string UpgradeSummary(SaleScenario s)
    {
        var rolls=s.Alternatives.Prepend(new(s.Target,s.Minimum,s.Hit));
        return string.Join("   ·   ",rolls.Take(2).Select(q=>q.Family.Text.Replace("#",q.Minimum.ToString())))+
            (s.Alternatives.Length>1 ? $"   +{s.Alternatives.Length-1} more" : "");
    }

    private static string SellReason(SaleReport report,SaleScenario price,SalePlan craft)
    {
        if (report.OverRisk) return $"Every profitable plan exceeds your {Percent(report.MaxLossRisk)} loss risk limit.";
        var increase=price.Hit-price.Sell;
        if (price.Alternatives.Length==0 && craft.Outcome.Hit>0 && craft.Outcome.Win==0 && increase>=0 && increase<craft.FirstCost)
            return $"The upgrade adds {DisplayCost(increase)} Ex in estimated value. {craft.Action} costs {DisplayCost(craft.FirstCost)} Ex.";
        if (craft.Outcome.Net<0)
            return $"{craft.Action} loses {Money(-craft.Outcome.Net).TrimStart('+')} Ex on average compared with selling now.";
        return "None of the crafts checked improves your average profit.";
    }

    private void ResetBranchAdvice()
    {
        _branchWork?.Cancel();
        _branchWork=null;
        _branch=null;
        BranchReady=Task.CompletedTask;
    }

    private void ReevaluateBranch()
    {
        ResetBranchAdvice();
        if (_tree is not {Cursor:>=0} || _routes==null || _base?.Sandbox is not {} rules) return;
        var cts=new CancellationTokenSource();
        _branchWork=cts;
        var solve=_routes.Next(rules,_tree,AutoPick.IsChecked==true ? null : _scenario,cts.Token);
        RefreshAdvice();
        RefreshMaterials();
        UpdateForecast();
        BranchReady=RefreshBranch(solve,cts);
    }

    private async Task RefreshBranch(Func<ForgeRoutes> solve,CancellationTokenSource cts)
    {
        using (cts)
        {
            ForgeRoutes result;
            try { result=await Task.Run(solve,cts.Token); }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (_branchWork!=cts) return;
                result=new([],[],"Cannot evaluate this step");
                Status.Text=ex.Message;
            }
            if (_branchWork!=cts) return;
            _branchWork=null;
            _branch=result;
            RefreshAdvice();
            RefreshMaterials();
            UpdateForecast();
        }
    }

    private void RefreshAdvice()
    {
        bool branch=_tree is {Cursor:>=0};
        var waiting=branch && _branchWork!=null;
        var ending=_tree?.Item.Corruption!=null ? "Corrupted   ·   End of path" : _branch?.Stop;
        var forecast=Active(IsGamble);
        var best=forecast?.Report.Best;
        bool broad=!branch && !_sample && _asks.Count>0 && _filters.Count>0 && !_filters.Any(f=>f.Check.IsChecked==true);
        bool partial=!branch && _eligible>0 && (_interrupted || _asks.Select(a=>a.Family.Id).Distinct().Count()<_eligible);
        var free=branch && (_tree!.Item.Well!=null || _tree.Item.Mods.Any(m=>m.MarkFloor!=null));
        if (free) best??=forecast?.Report.Plans.FirstOrDefault(x=>x.FirstCost==0);
        _suggested=best?.Start;
        if (_suggested==null && free)
            _suggested=_choices.FirstOrDefault(m=>m.Process==ForgeProcess.Reforge);
        string Caption(bool gamble)
        {
            var row=Active(gamble);
            if (waiting) return "Evaluating…";
            if (ending!=null) return "Finished";
            if (row==null) return gamble ? "Valuable hits" : "Average gain";
            if (row.Report.Best is {} plan) return plan.Action;
            if (free) return "Finish this step";
            if (row.Report.Plans.Length==0) return "Check budget";
            return gamble ? "No target hit" : row.Report.OverRisk ? "Above risk limit" :
                partial ? "No profit found yet" : broad ? "Skip this craft" : "Sell now";
        }
        ConservativeRoute.Tag=Caption(false);
        GambleRoute.Tag=Caption(true);
        UpdateGoalControls();
        AdviceLabel.Text=waiting ? "" : ending!=null ? "Undo to try another path." :
            forecast==null ? "You can still try a currency below." :
            forecast.Report.Plans.Length==0 ? "Check your budget and currency costs in Advanced." :
            IsGamble ? "Try another upgrade in Advanced." : "Choose Gamble to explore higher-risk rolls.";
        AdviceTitle.Text=waiting ? "Evaluating this roll…" : ending ?? _suggested?.Label ??
            (free ? "Finish this step" : forecast==null ? "Check market for a recommendation" :
             forecast.Report.Plans.Length==0 ? "Check costs and budget" :
             IsGamble ? "No target hit within these limits" : "Sell now");
        AdviceOdds.Visibility=Show(best!=null || forecast!=null && !IsGamble && !free && forecast.Report.Plans.Length>0);
        AdviceOdds.Foreground=Ink("MutedBrush");
        AdviceOdds.Text=forecast?.Report.Plans.FirstOrDefault() is {} alternative ?
            SellReason(forecast.Report,forecast.Scenario,alternative) : "";
        if (broad && !waiting && ending==null && best==null && forecast?.Report.Plans.Length>0)
        {
            if (!IsGamble) AdviceTitle.Text="Skip this craft";
            AdviceLabel.Text="For a closer estimate, tick a roll on the left and press Check market.";
        }
        if (best?.Outcome is {} r)
        {
            AdviceLabel.Text=$"Avg. profit {Money(r.Net)} Ex   ·   {Percent(r.Loss)} chance of loss";
            AdviceOdds.Text=IsGamble ? GambleSummary(r) : $"{Percent(r.Hit)} chance of success   ·   {r.Spend:0.##} Ex average cost";
            AdviceOdds.Foreground=IsGamble && r.Win==0 ? Ink("DangerBrush") : RiskColor(r.Loss);
        }
        if (partial && forecast!=null && !waiting && ending==null)
        {
            if (!IsGamble && best==null && forecast.Report.Plans.Length>0)
                AdviceTitle.Text=forecast.Report.OverRisk ? "Above your risk limit" : "No profit found yet";
            AdviceLabel.Text=MarketCoverage()+"   ·   "+AdviceLabel.Text;
        }
        UseAdvice.Visibility=Show(_suggested!=null);
    }
}
