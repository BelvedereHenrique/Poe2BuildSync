namespace Poe2BuildSync.Crafting;

internal sealed record CraftAnalysis(Reach Current, Reach? Fresh, bool Complete, int States, int SureSteps,
    IReadOnlyDictionary<CraftMethod, MoveSafety> Moves, IReadOnlyDictionary<CraftMethod, MoveSafety> FreshMoves,
    IReadOnlySet<CraftMethod> Losses, CraftMethod? Next, (string Setting, Reach Reach)[] Unlocks)
{
    internal static readonly string[] Unmodeled =
        ["Omen of Whittling (depends on hidden item levels)", "Abyss reveals (offered choices are unknown)",
         "Corruption, Forgemarks, fracturing, quality, sockets and other bases"];

    internal MoveSafety Safety(CraftRoute route, bool hasItem) =>
        (route.Fresh && hasItem ? FreshMoves : Moves).GetValueOrDefault(route.Steps[0].Method, MoveSafety.Unknown);

    internal string Note(CraftRoute route, bool hasItem) => Note(Safety(route, hasItem)) +
        (!(route.Fresh && hasItem) && Losses.Contains(route.Steps[0].Method) ? " Can remove a target you already have." : "");

    internal static string Describe(Reach reach, int steps) => reach switch
    {
        Reach.Sure => $"Guaranteed within {steps} {(steps == 1 ? "action" : "actions")}, whatever the rolls.",
        Reach.AlmostSure => "Every miss stays recoverable on this item with enough currency.",
        Reach.Possible => "A finishing sequence exists. Recovery after every miss is unproven.",
        Reach.Unreachable => "No sequence of enabled methods reaches every target on this item.",
        _ => "Analysis incomplete. Treat every outcome as unverified."
    };

    internal static string Short(Reach reach) => reach switch
    {
        Reach.Sure => "guaranteed whatever the rolls",
        Reach.AlmostSure => "every miss stays recoverable",
        Reach.Possible => "possible",
        Reach.Unreachable => "unreachable",
        _ => "unverified"
    };

    internal string Summary
    {
        get
        {
            var lines = new List<string> { Describe(Current, SureSteps) };
            if (Next != null)
                lines.Add($"Suggested next · {Next.Label}. {Note(Moves[Next])}");
            if (Fresh is { } fresh && fresh > Current)
                lines.Add($"On a separate item: {Short(fresh)}.");
            foreach (var (setting, reach) in Unlocks)
                lines.Add($"With “{setting}” on: {Short(reach)}.");
            lines.Add($"Checked {States:N0} distinct item states{(Complete ? "" : " before stopping")}. " +
                "Weights are unverified, so no odds are shown.");
            if (!Complete || Current == Reach.Unreachable)
                lines.Add("Within modeled methods only. Not modeled: " + string.Join("; ", Unmodeled) + ".");
            return string.Join("\n", lines);
        }
    }

    internal static string Note(MoveSafety safety) => safety switch
    {
        MoveSafety.Guaranteed => "Every outcome leads to a guaranteed finish.",
        MoveSafety.Safe => "No outcome strands this item. Misses stay recoverable.",
        MoveSafety.Risky => "Some outcomes make the goal unreachable on this item.",
        MoveSafety.DeadEnd => "No outcome of this step can reach the goal.",
        MoveSafety.NoChange => "This step cannot change the item.",
        _ => "Outcome check unavailable for this method."
    };
}

internal sealed partial class RoutePlanner
{
    // Exact support model for boots. Non-target modifiers whose group no target, grant or hybrid
    // touches are interchangeable: every modeled action treats them by side and group occupancy only.
    // Their identity is dropped from the state key so the reachable graph stays small. Rare items never
    // return to magic, so groups that only magic essences grant can also merge once the item is rare.
    private sealed class BootModel : ICraftModel<State, CraftMethod>
    {
        private readonly RoutePlanner _planner;
        private readonly Affix[] _pool;
        private readonly string[] _targets;
        private readonly HashSet<string> _locked;
        private readonly CraftMethod[] _methods;
        private readonly HashSet<string> _anonymousMagic, _anonymousRare;
        private readonly Dictionary<(string, bool), string> _classes = [];

        internal BootModel(RoutePlanner planner, BootCatalog catalog, Affix[] pool, string[] targets, IEnumerable<string> locked,
            CraftMethod[] methods)
        {
            _planner = planner;
            _targets = targets;
            _locked = locked.ToHashSet();
            _methods = methods;
            var grants = methods.Where(m => m.Grants != null)
                .SelectMany(m => m.Grants!.Split('|').Select(id => (m.From, Id: id)))
                .Where(g => catalog.Mods.ContainsKey(g.Id)).ToArray();
            HashSet<string> Anonymous(IEnumerable<string> distinct)
            {
                var named = distinct.SelectMany(id => catalog.Mods[id].Groups).ToHashSet();
                foreach (var a in pool.Where(a => a.Groups.Length != 1)) named.UnionWith(a.Groups);
                foreach (var g in pool.SelectMany(a => a.Groups.Select(x => (Group: x, a.Side))).GroupBy(p => p.Group)
                             .Where(g => g.Select(p => p.Side).Distinct().Count() > 1))
                    named.Add(g.Key);
                // A family split across named and anonymous groups would change floor exclusions.
                foreach (var family in pool.GroupBy(a => a.Family).Where(f => f.Any(a => a.Groups.Any(named.Contains))))
                    named.UnionWith(family.SelectMany(a => a.Groups));
                return pool.SelectMany(a => a.Groups).Where(g => !named.Contains(g)).ToHashSet();
            }
            _anonymousMagic = Anonymous(targets.Concat(grants.Select(g => g.Id)));
            _anonymousRare = Anonymous(targets.Concat(grants.Where(g => g.From == "Rare").Select(g => g.Id)));
            // Targets and grants keep their identity. Every other mod only matters through its group and,
            // for currency floors, its family's highest level, so one representative per family suffices.
            var keep = targets.Concat(grants.Select(g => g.Id)).ToHashSet();
            _pool = pool.Where(a => keep.Contains(a.Id))
                .Concat(pool.Where(a => !keep.Contains(a.Id)).GroupBy(a => a.Family)
                    .Select(f => f.OrderByDescending(a => a.Level).ThenBy(a => a.Id, StringComparer.Ordinal).First()))
                .ToArray();
        }

        private string Class(Affix a, string rarity)
        {
            var rare = rarity == "Rare";
            if (!_classes.TryGetValue((a.Id, rare), out var name))
            {
                var anonymous = rare ? _anonymousRare : _anonymousMagic;
                name = _targets.Contains(a.Id) || _locked.Contains(a.Id) ? "=" + a.Id :
                    a.Groups.Length == 1 && anonymous.Contains(a.Groups[0]) ? "~" + a.Side :
                    "g:" + a.Side + ":" + string.Join("+", a.Groups.Order(StringComparer.Ordinal));
                _classes[(a.Id, rare)] = name;
            }
            return name + (a.Fractured ? ":F" : "") + (a.Desecrated ? ":D" : "");
        }

        internal string Key(State s) =>
            s.Rarity + "|" + string.Join("|", s.Mods.Select(a => Class(a, s.Rarity)).Order(StringComparer.Ordinal));

        public bool Goal(State state) => Done(state, _targets);

        public IEnumerable<Move<State, CraftMethod>> Moves(State state)
        {
            foreach (var method in _methods)
                if (method.From == state.Rarity && Apply(state, method) is { Count: > 0 } next)
                    yield return new(method, next.Select(n => new Branch<State>(n)).ToArray());
        }

        // Equal classes yield equal keys, so one modifier per class covers every distinct outcome.
        private IEnumerable<Affix> Distinct(IEnumerable<Affix> mods, string rarity) => mods.DistinctBy(a => Class(a, rarity));

        // Every outcome the planner's transition rules allow. Null means the action is unmodeled here.
        private List<State>? Apply(State state, CraftMethod method)
        {
            if (method.Replaces)
            {
                var losses = Outcomes(state, method, _pool);
                if (losses.Length == 0 || losses.Any(a => _locked.Contains(a.Id))) return null;
                var branches = _planner.ReplacementPools(state, method, _pool);
                if (branches == null) return null;
                return Distinct(losses, state.Rarity).SelectMany(l =>
                {
                    var reduced = state.Apply(method, l);
                    return Distinct(branches[l.Id], method.To).Select(g => reduced.Apply(BootActions.Exalt, g));
                }).ToList();
            }
            var first = Outcomes(state, method, _pool);
            if (first.Length == 0) return null;
            if (method.Removes && first.Any(a => _locked.Contains(a.Id))) return null;
            var layer = new Dictionary<string, State>();
            foreach (var a in Distinct(first, method.Removes ? state.Rarity : method.To))
            {
                var n = state.Apply(method, a);
                layer.TryAdd(Key(n), n);
            }
            var follow = method.Removes ? BootActions.Annul : BootActions.Exalt;
            for (int draw = 1; draw < method.Draws; draw++)
            {
                var next = new Dictionary<string, State>();
                foreach (var current in layer.Values)
                {
                    var options = Outcomes(current, follow, first);
                    if (options.Length == 0 || method.Removes && options.Any(a => _locked.Contains(a.Id))) return null;
                    foreach (var a in Distinct(options, current.Rarity))
                    {
                        var n = current.Apply(follow, a);
                        next.TryAdd(Key(n), n);
                    }
                }
                layer = next;
            }
            if (method.Draws == 4 && method.Side is { } side)
                layer = layer.Where(p => p.Value.Mods.Count(a => a.Side == side) == 3).ToDictionary();
            return layer.Values.ToList();
        }
    }

    private static bool Allowed(CraftMethod m, CraftDetails details, int level) =>
        !m.Reveals && m.Omen != "Omen of Whittling" && Permitted(m, details, level);

    private static bool Permitted(CraftMethod m, CraftDetails details, int level) =>
        (m.Omen == null || details.AllowOmens) &&
        (m.Floor == 0 || details.AllowTiered && level >= m.Floor) &&
        (!m.Removes || details.AllowRemoval) &&
        (m.Draws == 1 || details.AllowBatch);

    private BootModel Model(Setup setup, CraftDetails details, string[] targets, string[] locked) =>
        new(this, catalog, setup.Pool, targets, locked,
            catalog.MethodsFor(setup.Basis, setup.Level).Where(m => Allowed(m, details, setup.Level)).ToArray());

    private CraftGraph<State, CraftMethod> Explore(Setup setup, CraftDetails details, State start, string[] targets,
        string[] locked, CancellationToken token)
    {
        var model = Model(setup, details, targets, locked);
        return CraftGraph<State, CraftMethod>.Explore(model, start, model.Key, token: token);
    }

    // Exposes one transition layer so tests can check that merged states have identical successors.
    internal (string Key, Dictionary<CraftMethod, string[]> Next) Probe(CraftProject project, string rarity, string[] mods)
    {
        var setup = Prepare(project).Setup ?? throw new InvalidOperationException("Project is paused.");
        var model = Model(setup, project.Details, project.Target.Mods,
            (project.Details.Locks ?? []).Select(l => l.Mod).OfType<string>().ToArray());
        var state = new State(rarity, mods.Select(id => catalog.Mods[id]).ToArray());
        return (model.Key(state), model.Moves(state).ToDictionary(m => m.Action,
            m => m.Branches.Select(b => model.Key(b.State)).Distinct().Order(StringComparer.Ordinal).ToArray()));
    }

    // Weight-free outcome analysis within the modeled boot actions. Returns null when the plan is paused
    // or a target needs a reveal, which this model does not cover.
    internal CraftAnalysis? Analyze(CraftProject project, CancellationToken token = default)
    {
        var (setup, _) = Prepare(project);
        if (setup == null || setup.Reveals.Length > 0) return null;
        var details = project.Details;
        var targets = project.Target.Mods;
        var locked = (details.Locks ?? []).Select(l => l.Mod).OfType<string>().ToArray();
        var graph = Explore(setup, details, setup.State, targets, locked, token);

        Dictionary<CraftMethod, MoveSafety> Safeties(CraftGraph<State, CraftMethod> g) =>
            g.Moves(0).Select((e, i) => (e.Action, Safety: g.Safety(0, i))).ToDictionary(p => p.Action, p => p.Safety);
        var moves = Safeties(graph);
        var present = setup.State.Mods.Where(a => targets.Contains(a.Id)).Select(a => a.Id).ToArray();
        var losses = graph.Moves(0).Where(e => e.Next.Any(n => present.Any(id => graph.States[n].Mods.All(a => a.Id != id))))
            .Select(e => e.Action).ToHashSet();

        CraftMethod? next = graph.Moves(0).Select((e, i) => (e, i))
            .Where(p => graph.Safety(0, p.i) == MoveSafety.Guaranteed && graph.SureSteps(0) > 0 &&
                        p.e.Next.All(n => graph.SureSteps(n) < graph.SureSteps(0)) ||
                        graph.Safety(0, p.i) == MoveSafety.Safe && graph.Progress(0, p.i))
            .OrderByDescending(p => graph.Safety(0, p.i))
            .ThenBy(p => losses.Contains(p.e.Action))
            .ThenBy(p => p.e.Action.Removes)
            .ThenBy(p => p.e.Action.Materials.Length)
            .ThenBy(p => p.e.Next.Length)
            .Select(p => p.e.Action).FirstOrDefault();

        Reach? fresh = null;
        IReadOnlyDictionary<CraftMethod, MoveSafety> freshMoves = new Dictionary<CraftMethod, MoveSafety>();
        if (setup.State.Rarity != "Normal" || setup.State.Mods.Length > 0)
        {
            var restart = Explore(setup, details, new State("Normal", []), targets, [], token);
            fresh = restart.Reach(0);
            freshMoves = Safeties(restart);
        }

        var unlocks = new List<(string, Reach)>();
        if (graph.Reach(0) < Reach.AlmostSure)
        {
            foreach (var (name, enabled) in new (string, CraftDetails)[]
                     {
                         ("Risk losing modifiers", details with { AllowRemoval = true }), ("Include reviewed omens", details with { AllowOmens = true }),
                         ("Greater and Perfect orbs", details with { AllowTiered = true }), ("Multiple rolls per action", details with { AllowBatch = true })
                     })
            {
                if (enabled == details || name == "Risk losing modifiers" && locked.Length > 0) continue;
                var reach = Explore(setup, enabled, setup.State, targets, locked, token).Reach(0);
                if (reach > graph.Reach(0)) unlocks.Add((name, reach));
            }
        }
        return new(graph.Reach(0), fresh, graph.Complete, graph.Count, graph.SureSteps(0), moves, freshMoves, losses, next,
            unlocks.ToArray());
    }
}
