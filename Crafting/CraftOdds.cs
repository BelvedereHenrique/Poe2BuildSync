namespace Poe2BuildSync.Crafting;

// One adaptive strategy as the player sees it. Budgeted strategies change their advice as the money runs down.
internal sealed record CraftStrategy(string Name, string Why, CraftMethod Next, double Actions, double? Cost,
    double Hit, double Loss, double? Median, double? P90, double? WithinBudget, bool Restarts,
    (string Then, double Chance)[] Follow, bool Budgeted = false)
{
    internal static string TrialPercent(double p) => p == 1 ? "all sampled trials" :
        p == 0 ? "no sampled trials" : Percent(p);

    internal static bool IncludeBudget(double chance, IEnumerable<CraftStrategy> rivals)
    {
        var estimates = rivals.Select(s => s.WithinBudget).OfType<double>().ToArray();
        return estimates.Length == 0 || chance > estimates.Max() + 0.01;
    }

    internal static string Amount(double v) => v >= 100 ? v.ToString("N0") : v >= 10 ? v.ToString("0.#") : v.ToString("0.##");
    internal static string Percent(double p) => p is > 0 and < 0.001 ? "under 0.1%" : p >= 0.995 && p < 1 ? p > 0.999 ? "over 99.9%" : p.ToString("0.#%") :
        p.ToString(p < 0.1 ? "0.#%" : "0%");
}

internal sealed record OddsReport(CraftStrategy[] Strategies, string[] Notes, int States, string Unit, bool Priced,
    string Source, double? Budget = null, double? Even = null, double? Likely = null)
{
    internal const string Assumptions = "Odds assume weighted draws from the legal pool and uniform removal. " +
        "Weights are community estimates, so treat every figure as an estimate.";
}

internal sealed partial class RoutePlanner
{
    // Test hook. Compares single-draw outcomes of the odds model with the planner's legality rules.
    internal Dictionary<string, (string[]? Expected, string[]? Actual)> OddsProbe(CraftProject project, string rarity, string[] mods)
    {
        var setup = Prepare(project).Setup ?? throw new InvalidOperationException("Project is paused.");
        var methods = catalog.MethodsFor(setup.Basis, setup.Level).Where(m => Allowed(m, project.Details, setup.Level) && m.Draws == 1).ToArray();
        var model = new OddsModel(setup.Pool, catalog.Mods, project.Target.Mods, methods, null, _ => 1, null, merge: false);
        var state = new State(rarity, mods.Select(id => catalog.Mods[id]).ToArray());
        var none = new HashSet<string>();
        string Key(State s) => model.Describe(model.Encode(s.Rarity, s.Mods, none));
        static string[]? Set(IEnumerable<string> keys) => keys.Distinct().Order(StringComparer.Ordinal).ToArray() is { Length: > 0 } a ? a : null;
        var actual = model.Moves(model.Encode(rarity, state.Mods, none))
            .ToDictionary(m => m.Action, m => Set(m.Branches.Select(b => model.Describe(b.State))));
        var result = new Dictionary<string, (string[]?, string[]?)>();
        foreach (var method in methods)
        {
            string[]? expected = null;
            if (method.From == rarity && method.Replaces)
            {
                var branches = ReplacementPools(state, method, setup.Pool);
                if (branches != null)
                    expected = Set(Outcomes(state, method, setup.Pool).SelectMany(l => branches[l.Id]
                        .Select(g => Key(state.Apply(method, l).Apply(BootActions.Exalt, g)))));
            }
            else if (method.From == rarity)
                expected = Set(Outcomes(state, method, setup.Pool).Select(a => Key(state.Apply(method, a))));
            result[method.Label] = (expected, actual.GetValueOrDefault(method));
        }
        return result;
    }

    internal CraftMethod[] AllowedForges(CraftDetails details, int level)
    {
        if (details.Locks is { Length: > 0 }) return [];
        return new[] { OddsModel.ScarletHide, OddsModel.IncurableHide, OddsModel.UndyingHide }
            .Where(m => (m != OddsModel.ScarletHide || level <= OddsModel.ForgeLevel) && catalog.Enabled(m) && Permitted(m, details, level)).ToArray();
    }

    // Optimal adaptive strategies under the odds model. Null when the plan is paused, a target needs a reveal,
    // or no weights are available for this base. Prices are optional. Without them every action counts as one.
    // With prices and a budget, the lead strategy is the one most likely to finish before the money runs out.
    internal OddsReport? Odds(CraftProject project, RollWeights? weights, ExchangeHour? prices, decimal? budget,
        CancellationToken token = default, int trials = 4000)
    {
        var (setup, _) = Prepare(project);
        if (setup == null || setup.Reveals.Length > 0 || weights == null ||
            weights.CatalogKey != null && weights.CatalogKey != RollWeights.Fingerprint(catalog) ||
            !weights.ByTag.TryGetValue(setup.Basis.Tags[0], out var table)) return null;
        var details = project.Details;
        var lab = details.Lab;
        var targets = project.Target.Mods;
        if (Done(setup.State, targets)) return null;
        bool priced = lab.League.Length > 0 && prices?.Current == true;
        if (budget == null && lab.Budget != null)
            return new([], ["Budget paused until remaining spend is known."], 0, lab.Unit, false, weights.Label);
        if (budget != null && (!priced || budget <= 0))
            return new([], [budget <= 0 ? "No budget remaining." : "Budget paused until current prices are available."],
                0, lab.Unit, false, weights.Label, (double?)budget);
        double? limit = priced && budget is decimal b ? (double)b : null;
        var notes = new List<string>();
        var unpriced = new SortedSet<string>();
        var costly = new SortedSet<string>();
        double? Price(CraftMethod method)
        {
            if (!priced) return 1;
            var quote = Quote.Price(method.Materials.Select(m => new SpendLine(m, 1)), prices, lab.League, lab.Unit);
            if (quote.Total is not decimal total || total <= 0)
            {
                foreach (var material in method.Materials.Where(m => Quote.Rate(prices, lab.League, m, lab.Unit) == null)) unpriced.Add(material);
                return null;
            }
            if (limit is { } cap && (double)total > cap) { costly.Add(method.Label); return null; }
            return (double)total;
        }
        // One use of a material in the budget unit. Without prices a currency counts as one action and an omen as none.
        double? Material(string name)
        {
            if (!priced) return name == OddsModel.Echo.Currency ? 1 : name.StartsWith("Omen ", StringComparison.Ordinal) ? 0 : 1;
            var rate = Quote.Rate(prices, lab.League, name, lab.Unit);
            if (rate is not decimal value || value <= 0) { unpriced.Add(name); return null; }
            if (limit is { } cap && (double)value > cap) { costly.Add(name); return null; }
            return (double)value;
        }
        // Whittling needs modifier levels, which are only known for the scanned item. The model offers it there.
        var methods = catalog.MethodsFor(setup.Basis, setup.Level).Where(m => (Allowed(m, details, setup.Level) ||
            m.Omen == "Omen of Whittling" && details.AllowOmens && details.AllowRemoval)).ToList();
        var types = weights.Types?.GetValueOrDefault(setup.Basis.Tags[0]);
        if (types != null && (setup.Pool.Any(a => !types.TryGetValue(a.Id, out var tags) || tags.Length == 0) ||
            setup.Pool.GroupBy(a => (a.Side, Groups: string.Join("|",a.Groups.Order()))).Any(group =>
                group.Select(a => string.Join(",", types[a.Id].Order())).Distinct().Skip(1).Any())))
            types = null;
        if (details.AllowOmens && types != null)
            methods.AddRange(new[] { OddsModel.HomogenisingExalt, OddsModel.HomogenisingRegal }.Where(catalog.Enabled));
        var cost = methods.ToDictionary(m => m, Price);
        // Scarlet Hide and the Gnawed Rib only work up to item level 64.
        bool young = setup.Level <= OddsModel.ForgeLevel;
        var extras = new OddsExtras(setup.Level, Material,
            AllowedForges(details, setup.Level),
            catalog.Enabled(OddsModel.FracturingOrb),
            details.AllowReveals ? AllowedBones(setup.Level).Where(catalog.Enabled).ToArray() : [],
            details.AllowOmens, details.AllowOmens && catalog.Enabled(OddsModel.Echo), types,
            setup.State.Mods.Where(a => a.Special != null).ToArray(), details.AllowBatch,
            name => catalog.Enabled(new CraftMethod(name, "Rare", "Rare")));
        double? restart = lab.BaseCost is decimal baseCost ? priced ? Math.Max((double)baseCost, 1e-9) : 1 : null;
        if (restart > limit) restart = null;
        OddsReport Report(CraftStrategy[] strategies, int states, double? even = null, double? likely = null) =>
            new(strategies, notes.ToArray(), states, priced ? lab.Unit : "actions", priced, weights.Label, limit, even, likely);

        // The richest method set that still fits is used. Desecration and fracturing multiply the item states most.
        var attempts = new List<(string? Dropped, OddsExtras Extras)> { (null, extras) };
        if (extras.Bones.Length > 0) attempts.Add(("desecration", extras with { Bones = [] }));
        if (extras.Fracture) attempts.Add((extras.Bones.Length > 0 ? "desecration and the Fracturing Orb" : "the Fracturing Orb",
            extras with { Bones = [], Fracture = false }));
        if (extras.Forges.Length > 0)
            attempts.Add((extras.Bones.Length > 0 ? "desecration, fracturing and Forgemarks" : "fracturing and Forgemarks",
                extras with { Bones = [], Fracture = false, Forges = [] }));
        OddsModel model = null!;
        CraftGraph<ulong, CraftMethod> graph = null!;
        string? dropped = null;
        foreach (var (name, attempt) in attempts)
        {
            try
            {
                model = new(setup.Pool, catalog.Mods, targets, methods.ToArray(), table, m => cost[m], restart, extras: attempt);
                var start = model.Encode(setup.State.Rarity, setup.State.Mods,
                    (details.Locks ?? []).Select(l => l.Mod).OfType<string>().ToHashSet(), root: true);
                graph = CraftGraph<ulong, CraftMethod>.Explore(model, start, 150_000, token);
            }
            catch (NotSupportedException ex)
            {
                notes.Add(ex.Message);
                return Report([], 0);
            }
            dropped = name;
            if (graph.Complete) break;
        }
        if (!graph.Complete)
        {
            notes.Add("Too many item states to evaluate. Reduce the enabled methods or targets.");
            return Report([], graph.Count);
        }
        if (dropped != null) notes.Add($"Left out to keep this calculation manageable · {dropped}. Fewer targets or methods bring it back.");
        var blind = Enumerable.Range(0, graph.Count).SelectMany(s => graph.Moves(s)).Where(e => e.Chance == null)
            .Select(e => e.Action.Label).Distinct().Order().ToArray();
        static string Few(IEnumerable<string> names)
        {
            var all = names.ToArray();
            return string.Join(", ", all.Take(6)) + (all.Length > 6 ? $" and {all.Length - 6} more" : "");
        }
        if (blind.Length > 0) notes.Add("No odds for · " + Few(blind));
        if (unpriced.Count > 0) notes.Add("No current price for · " + Few(unpriced));
        if (costly.Count > 0) notes.Add("Costs more than your budget per use · " + Few(costly));
        if (!priced) notes.Add("No prices loaded. Strategies minimize the number of actions instead of cost.");
        if (setup.State.Rarity == "Normal" && details.Current == null) notes.Add("Assumes you already own the starting base.");
        if (restart == null && lab.BaseCost == null) notes.Add("Enter a base price in Simulate to let strategies consider starting over.");
        if (!details.AllowReveals) notes.Add("Turn on desecration in Crafting methods to include Abyss bones.");
        if (details.AllowOmens && types == null) notes.Add("Update prices and odds to include the Homogenising omens.");
        var skipped = new List<string> { "Vaal Orb and other corruption (it ends the craft and cannot add a target tier)",
            "Bloodvials and exclusive abyssal modifiers (their weights are unpublished)", "recombination", "Hinekora's Lock" };
        if (setup.Level >= OddsModel.ExclusiveLevel) skipped.Add("suffix desecration from item level 65 (an exclusive modifier takes an option)");
        if (!young) skipped.Add("Scarlet Hide and the Gnawed Rib (item level 64 or lower only)");
        notes.Add("Not evaluated · " + string.Join(", ", skipped) + ".");
        notes.Add("Forgemark, fracturing and desecration follow community guides. A desecration miss assumes one random option of the three.");

        (double Hit, double Loss) Swing(CraftGraph<ulong, CraftMethod>.Edge edge)
        {
            int held = model.Targets(graph.States[0]);
            double hit = 0, loss = 0;
            for (int i = 0; i < edge.Next.Length; i++)
            {
                if (model.Targets(graph.States[edge.Next[i]]) > held) hit += edge.Chance![i];
                if (!model.Keeps(graph.States[0], graph.States[edge.Next[i]])) loss += edge.Chance![i];
            }
            return (hit, loss);
        }
        static (string, double)[] Top(Dictionary<string, double> follow) =>
            follow.OrderByDescending(f => f.Value).Take(4).Select(f => (f.Key, f.Value)).ToArray();

        bool Keeps(int s, CraftGraph<ulong, CraftMethod>.Edge e) => e.Action != OddsModel.Restart &&
            e.Next.All(n => model.Keeps(graph.States[s], graph.States[n]));
        var objectives = new List<(string Name, string Why, Func<int, CraftGraph<ulong, CraftMethod>.Edge, double?> Cost,
            Func<int, CraftGraph<ulong, CraftMethod>.Edge, bool>? Allowed)>();
        if (priced) objectives.Add(("Cheapest", "Lowest expected spend, counting every miss and recovery.", (_, e) => e.Cost, null));
        objectives.Add(("Safest", "Never risks a target you already have and never abandons the item.", (_, e) => e.Cost, Keeps));
        if (limit == null)
            objectives.Add(("Fastest", "Fewest expected actions, whatever they cost.", (_, e) => e.Cost == null ? null : 1, null));

        notes.Add($"Estimates from {trials:N0} seeded trials per policy. Sampling error near 50% is approximately ±{98 / Math.Sqrt(trials):0.##} percentage points at 95% confidence. Model uncertainty is additional.");
        var strategies = new List<CraftStrategy>();
        var policies = new List<int[]>();
        bool SamePolicy(int[] left, int[] right)
        {
            var pending = new Stack<int>();
            var seen = new HashSet<int>();
            pending.Push(0);
            while (pending.TryPop(out int state))
            {
                if (!seen.Add(state) || graph.Goal(state)) continue;
                if (left[state] < 0 || left[state] != right[state]) return false;
                foreach (var next in graph.Moves(state)[left[state]].Next) pending.Push(next);
            }
            return true;
        }
        foreach (var (name, why, objective, allowed) in objectives)
        {
            var (value, choice, converged) = graph.Optimize(objective, allowed, token);
            if (value[0] == null || !converged || choice[0] < 0)
            {
                notes.Add(value[0] != null ? $"{name} · calculation did not converge."
                    : name == "Safest" ? "Safest · no guaranteed recovery found with these restrictions."
                    : $"{name} · no strategy finishes with certainty in the evaluated subset.");
                continue;
            }
            var actions = graph.Evaluate(choice, (_, _) => 1, token: token);
            var spend = priced ? graph.Evaluate(choice, (_, e) => e.Cost!.Value, token: token) : null;
            if (actions == null || priced && spend == null) continue;
            var first = graph.Moves(0)[choice[0]];
            var twin = policies.FindIndex(previous => SamePolicy(previous, choice));
            if (twin >= 0)
            {
                var same = strategies[twin];
                strategies[twin] = same with { Name = $"{same.Name} · {name}", Why = $"{same.Why} {why}" };
                continue;
            }
            var (totals, unfinished) = graph.Simulate(choice, (_, e) => priced ? e.Cost!.Value : 1, trials, 1, token: token);
            if (unfinished > 0)
            {
                notes.Add($"{name} · {unfinished} trials hit the step cap. Distribution unavailable.");
                if (limit != null) continue;
            }
            double? Quantile(double q) => unfinished > 0 || totals.Length == 0 ? null
                : totals[Math.Min(totals.Length - 1, (int)Math.Ceiling(q * totals.Length) - 1)];
            double? within = limit is { } cap ? totals.Count(t => t <= cap) / (double)(totals.Length + unfinished) : null;
            var (hit, loss) = Swing(first);
            var follow = new Dictionary<string, double>();
            for (int i = 0; i < first.Next.Length; i++)
            {
                var n = first.Next[i];
                var then = graph.Goal(n) ? "finished" : choice[n] >= 0 ? "then " + graph.Moves(n)[choice[n]].Action.Label : "stop";
                follow[then] = follow.GetValueOrDefault(then) + first.Chance![i];
            }
            bool restarts = false;
            var seen = new HashSet<int> { 0 };
            var queue = new Queue<int>([0]);
            while (queue.TryDequeue(out var s) && !restarts)
            {
                if (graph.Goal(s) || choice[s] < 0) continue;
                var e = graph.Moves(s)[choice[s]];
                restarts = e.Action == OddsModel.Restart;
                foreach (var n in e.Next) if (seen.Add(n)) queue.Enqueue(n);
            }
            policies.Add(choice);
            strategies.Add(new(name, why, first.Action, actions.Value, spend, hit, loss, Quantile(.5), Quantile(.9), within,
                restarts, Top(follow)));
        }

        double? even = priced ? strategies.Min(s => s.Median) : null, likely = priced ? strategies.Min(s => s.P90) : null;
        if (limit is { } money)
        {
            // The budget plan may gamble or play safe depending on what is left, which no fixed strategy can do.
            notes.Add("Budget choices use rounded levels. Trials check the actual remaining balance.");
            var plan = graph.Plan((_, e) => e.Cost, money, token: token);
            var move = plan.Choose(0, money);
            if (move >= 0)
            {
                var (finished, spend, actions) = plan.Trials(trials, 1, token: token);
                double chance = finished.Length / (double)trials;
                var first = graph.Moves(0)[move];
                var (hit, loss) = Swing(first);
                var follow = new Dictionary<string, double>();
                for (int i = 0; i < first.Next.Length; i++)
                {
                    var n = first.Next[i];
                    var next = plan.Choose(n, (double)((decimal)money - (decimal)first.Cost!.Value));
                    var then = graph.Goal(n) ? "finished" : next >= 0 ? "then " + graph.Moves(n)[next].Action.Label : "stop · no funded step selected";
                    follow[then] = follow.GetValueOrDefault(then) + first.Chance![i];
                }
                if (plan.Truncated > 0) notes.Add($"Budget estimate withheld. {plan.Truncated} trials hit the step cap.");
                else if (CraftStrategy.IncludeBudget(chance, strategies))
                    strategies.Insert(0, new("Budget estimate", "Chooses each step by how much money is left, and stops before overspending.",
                        first.Action, actions, spend, hit, loss, finished.Length > 0 ? finished[(finished.Length - 1) / 2] : null, null,
                        chance, restart != null && Enumerable.Range(0, graph.Count).Any(s => graph.Moves(s).Any(m => m.Action == OddsModel.Restart)),
                        Top(follow), true));
            }
            strategies = strategies.OrderByDescending(s => s.Budgeted).ThenByDescending(s => s.WithinBudget ?? 0).ToList();
            if (strategies.Count == 0) notes.Add("Nothing affordable was found in the evaluated plans. Other paths may exist.");
        }
        return Report(strategies.ToArray(), graph.Count, even, likely);
    }
}
