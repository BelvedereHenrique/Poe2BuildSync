using Poe2BuildSync.Crafting;
using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;

namespace Poe2BuildSync;

public partial class CraftingView
{
    private bool _lab;
    private ExchangeHour? _prices;
    private Sandbox? _sandbox;
    private CraftRoute[] _routes = [];
    private Policy? _policy;
    private long _cap;
    private decimal? _remaining;
    private bool _bindingLab;
    private readonly List<Affix> _draws = [];
    private DateTimeOffset _retry;
    private LabSettings Settings => _project!.Details.Lab with { League = _league };

    private void Lab_Click(object sender, RoutedEventArgs e)
    {
        _lab = true;
        _prepared = null;
        ShowTab();
    }

    private static string Money(decimal? value, string unit) => value is decimal amount ?
        (amount is > 0 and < .000001m ? "<0.000001" : amount.ToString("0.######")) +
        " " + unit.Replace(" Orb","") : "unknown";

    private string? BudgetBlock(CraftProject project, CraftMethod method)
    {
        var settings = project.Details.Lab with { League = _league };
        if (settings.Budget is not decimal budget) return null;
        var paid = Quote.Confirmed(_store.History(project.Profile,project.Id),settings);
        var prices = _store.Latest();
        if (prices?.Current != true || !prices.Markets.ContainsKey(settings.League))
            return "Budget check paused. Trading league or current prices unavailable.";
        var next = Quote.Price(method.Materials.Select(m => new SpendLine(m,1)),
            prices?.Current == true ? prices : null, settings.League,settings.Unit).Total;
        if (paid == null || next == null)
            return "Budget check paused. Confirm spend and check current prices in Simulate.";
        return budget - paid < next ? "This step exceeds your remaining budget." : null;
    }

    private void OpenLab()
    {
        _policy = null;
        _sandbox = new(_catalog,_project!);
        _prices = null;
        _remaining = null;
        Candidate.Clear();
        BuyPrice.Clear();
        BuyResult.Text = "";
        var lab = Settings;
        BudgetUnit.ItemsSource = DisplayUnit.ItemsSource = ExchangeHour.Units;
        BudgetUnit.SelectedItem = lab.Unit;
        DisplayUnit.SelectedItem = lab.Display;
        BudgetAmount.Text = lab.Budget?.ToString() ?? "";
        BasePrice.Text = lab.BaseCost?.ToString() ?? "";
        BindLabPrices();
        BindRoutes(_project!.Details.Strategy);
    }

    private void BindLabPrices()
    {
        var lab = Settings;
        _remaining = null;
        try
        {
            _prices = _store.Latest();
            var history = _store.History(_profile,_project!.Id);
            var paid = Quote.Confirmed(history,lab);
            _remaining = lab.Budget - paid;
            LabBalance.Text = "Confirmed · " + Money(paid,lab.Unit) +
                (lab.Budget == null ? "\nNo spending limit" : "\nRemaining · " + Money(_remaining,lab.Unit)) +
                (paid == null ? "\nPending confirmation or missing historical rates." : "") +
                "\n" + string.Join(" · ",history.SelectMany(a => a.Lines).GroupBy(l=>l.Material)
                    .Select(g=>$"{g.Sum(l=>(long)l.Quantity)} × {g.Key}"));
        }
        catch (Exception ex) when (IsStorageError(ex)) { LabBalance.Text = ex.Message; }
        BuyHelp.Text = lab.League.Length == 0 ? "Trade league unavailable. Select a league in Settings or reopen Crafting to retry."
            : $"Enter a current listing price in {lab.Unit} for {lab.League}.";
        BindMarket();
    }

    private void BindMarket()
    {
        var league = _league.Length == 0 ? "Trade league unavailable" : _league;
        MarketStatus.Text = league + "\n" + (_prices?.Markets.ContainsKey(_league) != true ? "Exchange prices unavailable" :
            $"{(_prices.Current ? "Completed hour" : "Stale · estimates only")} · {_prices.Stamp}\n" +
            "Volume ratios, direct or via one currency. Pairs below 2 units per side excluded.");
    }

    private async void FetchRates_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;
        if (_retry > DateTimeOffset.UtcNow)
        {
            MarketStatus.Text = $"Next refresh available at {_retry:HH:mm:ss} UTC.";
            return;
        }
        var session = Session;
        FetchRates.IsEnabled = false;
        MarketStatus.Text = "Checking the latest completed hour…";
        try
        {
            var prices = _store.Latest();
            if (prices?.Current != true)
            {
                _retry = DateTimeOffset.UtcNow.AddSeconds(15);
                prices = await Task.Run(() => ExchangeHour.Download(_catalog.Rules.MarketIds, CancellationToken.None));
                _store.Cache(prices);
            }
            if (session != Session || !_lab) return;
            _prices = prices;
            _analyzed = null;
            BindMarket();
            ShowForecast();
        }
        catch (Exception ex) when (IsStorageError(ex) || ex is HttpRequestException or OperationCanceledException or KeyNotFoundException or FormatException)
        {
            if (ex is ExchangeDelay pause) _retry = pause.Retry;
            if (session == Session) MarketStatus.Text = $"Refresh unavailable · {ex.Message}\n" +
                (_prices == null ? "Raw costs only." : $"Cached · {_prices.Stamp}");
        }
        finally { FetchRates.IsEnabled = true; }
    }

    private static decimal? Amount(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!decimal.TryParse(text.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out var amount)
            || amount is < 0 or > 1000000000 || decimal.Round(amount,6) != amount)
            throw new InvalidDataException("Use a nonnegative amount up to one billion with at most six decimals.");
        return amount;
    }

    private void SaveLab_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;
        try
        {
            var lab = _project.Details.Lab with
            {
                Budget = Amount(BudgetAmount.Text), Unit = (string)BudgetUnit.SelectedItem,
                Display = (string)DisplayUnit.SelectedItem, BaseCost = Amount(BasePrice.Text)
            };
            var selected = _sandbox?.Used.Length == 0 ? (LabRoute.SelectedItem as CraftRoute)?.Name : _project.Details.Strategy;
            Save(_project with { Details = _project.Details with { Lab = lab, Strategy = selected } });
        }
        catch (InvalidDataException ex) { Message.Text = ex.Message; }
    }

    private void BindRoutes(string? selected = null)
    {
        var branch = _sandbox!;
        var plan = new RoutePlanner(_catalog).Plan(branch.Current);
        var lab = Settings;
        LabStatus.Text = (branch.Used.Length > 0 ? "Virtual · " : "") + plan.Status +
            "\n" + (lab.Budget == null ? "No limit" : Money(lab.Budget,lab.Unit) + " budget");
        _bindingLab = true;
        _routes = plan.Routes;
        LabRoute.ItemsSource = _routes;
        LabRoute.SelectedItem = _routes.FirstOrDefault(r=>r.Name == selected) ?? _routes.FirstOrDefault();
        _bindingLab = false;
        ShowForecast();
    }

    private void LabRoute_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_bindingLab && _sandbox != null) ShowForecast();
    }

    private string CostText(CraftRoute route)
    {
        var cost = Quote.Route(route,Settings,_prices,Settings.Display);
        if (cost.Total == null && cost.Known == 0) return "Unpriced";
        return (cost.Total == null ? "Partial · " : "") + Money(cost.Known,Settings.Display) +
            (cost.Total == null ? "\nMissing · " + string.Join(", ",cost.Missing) : "");
    }

    private void CompareStrategies(Sandbox branch)
    {
        var lab = Settings;
        var prices = _prices?.Current == true ? _prices : null;
        var simulated = Quote.Price(branch.Used.Select(m=>new SpendLine(m,1)),prices,lab.League,lab.Unit);
        var available = _remaining - simulated.Total;
        var comparison = _routes.Select(route =>
        {
            var cost = Quote.Route(route,lab,prices,lab.Unit).Total;
            var next = Quote.Price(route.Steps[0].Method.Materials.Select(m=>new SpendLine(m,1)),prices,lab.League,lab.Unit);
            var policy = Policy.For(route,lab,prices);
            var allowance = lab.Budget == null ? long.MaxValue : available is decimal remaining
                ? (long?)decimal.Floor(Math.Max(0,remaining)*Policy.Scale) : null;
            var forecast = allowance is long limit ? policy?.Solve(limit,route.Steps.Length) : null;
            var detail = forecast != null ?
                $"Finish {forecast.Success:P0} · expected to stop at {Money(forecast.Spend/Policy.Scale,lab.Unit)}" :
                "Completion and expected spend unknown";
            if (lab.Budget != null)
                detail += available == null || next.Total == null ? "\nAllowance unverified" :
                    available < next.Total ? "\nNext action over budget" :
                    cost == null ? "\nFull route unpriced" : available < cost ? "\nFirst try exceeds budget" : "\nFirst try fits budget";
            return (route, cost, forecast, detail);
        }).OrderByDescending(x=>x.forecast?.Success).ThenBy(x=>x.forecast?.Loss)
            .ThenBy(x=>x.cost ?? decimal.MaxValue).ToArray();
        LabCompare.Text = "Partial search · priced completion estimates first. Missing odds are excluded from optimization.\n\n" +
            string.Join("\n\n",comparison.Select(x=>$"{x.route.Name}\nFirst try · {CostText(x.route)}\n{x.route.Materials}" +
                (x.route.Fresh ? "\nSeparate base required" : "") +
                (x.route.Steps.Any(s=>s.Method.Removes) ? "\nRemoval risk" : "") + "\n" + x.detail));
    }

    private void ShowForecast()
    {
        var branch = _sandbox!;
        var lab = Settings;
        BuyResult.Text = LabOdds.Text = LabCost.Text = LabMaterials.Text = TrialResult.Text = "";
        _policy = null;
        Curve.Visibility = Visibility.Collapsed;
        var route = LabRoute.SelectedItem as CraftRoute;
        UseRoute.IsEnabled = route != null && branch.Used.Length == 0;
        UndoStep.IsEnabled = branch.Used.Length > 0;
        var options = branch.FractureOptions();
        FracturePreview.Visibility = options.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        FractureChoice.ItemsSource = options;
        FractureChoice.SelectedIndex = 0;
        VirtualInventory.Text = (branch.Current.Details.LastOutcome ?? "") + "\n" +
            string.Join("\n",branch.Current.Details.Current?.Item.Rows.Select(r=>r.Text) ?? []) +
            "\nVirtual spend · " + (branch.Used.Length == 0 ? "none" : string.Join(", ",branch.Used));
        var canTry = route is { Fresh:false };
        _draws.Clear();
        VirtualRoll.ItemsSource = null;
        VirtualRoll.Visibility = TryStep.Visibility = canTry ? Visibility.Visible : Visibility.Collapsed;
        VirtualGain.Visibility = Visibility.Collapsed;
        VirtualStatus.Text = "Scan an item and select a current-item route to try a virtual action.";
        CompareStrategies(branch);
        if (route == null) return;
        var step = route.Steps[0];
        LabCost.Text = "First try · " + CostText(route);
        LabMaterials.Text = route.Materials + (route.Fresh ? "\nPlus a separate base · " + Money(lab.BaseCost,lab.Unit) : "");
        var partial = Quote.Route(route,lab,_prices,lab.Display);
        if (partial.Known == 0 && partial.Total == null && lab.League != "")
            LabMaterials.Text += "\n" + string.Join(", ",partial.Missing);
        if (canTry) SelectDraw(step);
        var certain = Policy.Certain(step);
        LabOdds.Text = "Next step · " + (certain ? "100% for the modeled goal" : "odds unknown") +
            "\nStop after a miss and replan. ";
        if (route.Steps.Any(s=>!Policy.Certain(s)) || route.Steps.SkipLast(1).Any(s=>s.AnyRoll))
        {
            LabOdds.Text += "Missing roll weights. Completion and expected spend unknown." +
                (route.Steps.Any(s=>s.Method.Removes) ? " Removal risk unknown." : " No removal steps.");
            return;
        }
        _policy = Policy.For(route,lab,_prices);
        if (_policy == null || lab.Budget != null && _remaining == null)
        {
            LabOdds.Text += "Modeled outcome fixed. Budget curve needs current prices, confirmed spend and any starting base cost.";
            return;
        }
        var simulated = Quote.Price(branch.Used.Select(m=>new SpendLine(m,1)),_prices,lab.League,lab.Unit);
        if (lab.Budget != null && (simulated.Total == null || branch.Used.Any(m=>m != lab.Unit) && _prices?.Current != true))
        {
            LabOdds.Text += "Virtual spend is unpriced.";
            return;
        }
        var total = (long)_policy.Solve(long.MaxValue,route.Steps.Length).Spend;
        _cap = lab.Budget == null ? total * 2 :
            (long)decimal.Floor(Math.Max(0,_remaining!.Value - simulated.Known)*Policy.Scale);
        Curve.Visibility = Visibility.Visible;
        CurveLine.Points.Clear();
        double edge = _cap == 0 ? 321 : 320d*total/_cap;
        CurveLine.Points.Add(new(0,78));
        CurveLine.Points.Add(new(edge,78));
        CurveLine.Points.Add(new(edge,2));
        CurveLine.Points.Add(new(320,2));
        Allowance.Value = 100;
        UpdateCurve();
    }

    private long Limit => (long)decimal.Floor(_cap * (decimal)Allowance.Value / 100);
    private void Allowance_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_policy != null && Curve.Visibility == Visibility.Visible) UpdateCurve();
    }
    private void UpdateCurve()
    {
        if (_policy == null || LabRoute.SelectedItem is not CraftRoute route) return;
        var result = _policy.Solve(Limit,route.Steps.Length);
        CursorLine.X1 = CursorLine.X2 = 3.2*Allowance.Value;
        CurveLabel.Text = $"Finish · {result.Success:P0} at {Money((decimal)Limit/Policy.Scale,Settings.Unit)}";
        CurveSummary.Text = $"Expected spend · {Money(result.Spend/Policy.Scale,Settings.Unit)}\n" +
            $"Exhausted {result.Exhausted:P0} · target loss {result.Loss:P0}\n" +
            "Fixed route. Costs rounded up to 0.000001 per step. Slider changes virtual budget only.";
        TrialResult.Text = "";
    }

    private void Trials_Click(object sender, RoutedEventArgs e)
    {
        if (_policy == null || LabRoute.SelectedItem is not CraftRoute route) return;
        var t = _policy.Sample(Limit,route.Steps.Length,10000,630);
        TrialResult.Text = $"{t.Count:N0} trials · {t.Success:P2} finished\n95% Wilson interval · {t.Low:P2} – {t.High:P2}\n" +
            $"Mean {t.Mean/Policy.Scale:0.######} ± {t.Margin/Policy.Scale:0.######} (95%)\n" +
            $"Median {t.Median/(decimal)Policy.Scale:0.######} · P90 {Money(t.P90/(decimal)Policy.Scale,Settings.Unit)}\nDestroyed {t.Destroyed:P1}";
    }

    private void SelectDraw(RouteStep step)
    {
        var item = _sandbox!.Current.Details.Current!.Item;
        var pool = new RoutePlanner(_catalog).NextDraw(item,step,_draws);
        VirtualStatus.Text = step.Method.Label + " · " + (step.Method.Removes ? "Choose a loss." : "Choose an outcome.") +
            " Real gear and spend stay unchanged." +
            (_draws.Count == 0 ? "" : "\nSelected · " + string.Join(", ",_draws.Select(a=>a.Text)));
        var preferred = (step.Extra ?? []).Prepend(step.Roll);
        VirtualRoll.ItemsSource = pool.OrderByDescending(a=>a == step.Roll).ThenByDescending(preferred.Contains).ToArray();
        VirtualRoll.SelectedIndex = 0;
        TryStep.Content = _draws.Count+1 == step.Method.Draws ? "Try roll" : $"Choose {_draws.Count+1} of {step.Method.Draws}";
        UndoStep.IsEnabled = _draws.Count > 0 || _sandbox.Used.Length > 0;
    }

    private void VirtualRoll_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (LabRoute.SelectedItem is not CraftRoute route || VirtualRoll.SelectedItem is not Affix roll) return;
        var step = route.Steps[0];
        VirtualGain.Visibility = step.AfterLoss == null ? Visibility.Collapsed : Visibility.Visible;
        VirtualGain.ItemsSource = step.AfterLoss?[roll.Id].OrderByDescending(a=>a == step.Gain).ToArray();
        VirtualGain.SelectedIndex = 0;
    }

    private void Fracture_Click(object sender, RoutedEventArgs e)
    {
        if (FractureChoice.SelectedItem is not Evidence row) return;
        try { _sandbox!.TryFracture(row); BindRoutes(); }
        catch (InvalidOperationException ex) { VirtualStatus.Text = ex.Message; }
    }

    private void TryStep_Click(object sender, RoutedEventArgs e)
    {
        if (LabRoute.SelectedItem is not CraftRoute route || VirtualRoll.SelectedItem is not Affix roll) return;
        try
        {
            if (_draws.Count+1 < route.Steps[0].Method.Draws)
            {
                _draws.Add(roll);
                SelectDraw(route.Steps[0]);
                return;
            }
            _sandbox!.Apply(route,roll,VirtualGain.SelectedItem as Affix,_draws.ToArray());
            BindRoutes();
        }
        catch (InvalidOperationException ex) { VirtualStatus.Text = ex.Message; }
    }

    private void UndoStep_Click(object sender, RoutedEventArgs e)
    {
        if (_draws.Count > 0 && LabRoute.SelectedItem is CraftRoute route)
        {
            _draws.RemoveAt(_draws.Count-1);
            SelectDraw(route.Steps[0]);
            return;
        }
        _sandbox!.Undo();
        BindRoutes();
    }
    private void ResetLab_Click(object sender, RoutedEventArgs e) => OpenLab();

    private void UseRoute_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || LabRoute.SelectedItem is not CraftRoute route || _sandbox?.Used.Length != 0) return;
        if (Save(_project with { Details = _project.Details with { Strategy = route.Name } }))
        {
            _compare = _lab = false;
            _guided = true;
            ShowTab();
        }
    }

    private void Quote_Changed(object sender, TextChangedEventArgs e)
    {
        if (BuyResult != null) BuyResult.Text = "";
    }

    private void CheckBuy_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;
        try
        {
            if (_sandbox?.Used.Length != 0 || _league.Length == 0 ||
                Amount(BuyPrice.Text) is not decimal asking || asking <= 0)
                throw new InvalidDataException("Reset virtual rolls and enter a positive price for the trade league in Settings.");
            var evidence = Listing.Verify(_catalog,_project,Candidate.Text);
            BuyResult.Text = $"{evidence}\n{Settings.League} · entered {DateTimeOffset.UtcNow:HH:mm} UTC · listing age unverified\n" +
                $"Buy · {Money(asking,Settings.Unit)}";
            if (Settings.Budget != null && (_remaining == null || _remaining < asking))
            {
                BuyResult.Text += "\nNo recommendation. Purchase outside confirmed allowance.";
                return;
            }
            if (_prices?.Current != true || LabRoute.SelectedItem is not CraftRoute route || Policy.For(route,Settings,_prices) is not { } policy)
            {
                BuyResult.Text += "\nNo recommendation. Expected crafting cost unknown.";
                return;
            }
            var cost = policy.Solve(long.MaxValue,route.Steps.Length).Spend/Policy.Scale;
            BuyResult.Text += $"\nRemaining craft · {Money(cost,Settings.Unit)}\n" +
                (asking < cost ? "Buy costs less for this route. Recheck availability." :
                asking == cost ? "Same modeled price." : "This craft costs less at the current estimate.");
        }
        catch (InvalidDataException ex) { BuyResult.Text = "No verified quote. " + ex.Message; }
    }
}
