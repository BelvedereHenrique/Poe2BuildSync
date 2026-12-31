namespace Poe2BuildSync.Crafting;

internal sealed record CraftMethod(string Currency, string From, string To, string? Side = null, string? Omen = null, bool Removes = false,
    string? Grants = null, int Floor = 0, bool Replaces = false, int Draws = 1, bool Reveals = false)
{
    internal ForgeProcess Process { get; init; }
    // The modifier the player chooses to mark, for methods where the player picks what to replace.
    public string? Mark { get; init; }
    // Only a validated single-mark route can identify an exact roll on a scanned item.
    public string? MarkedId { get; init; }
    // What the player must do beyond using the currency, such as choosing at the Well of Souls.
    public string? Hint { get; init; }
    public string Label => (Omen == null ? Currency : $"{Currency} + {Omen}") + (Mark == null ? "" : $" · mark {Mark}") +
        (Hint == null ? "" : $" · {Hint}");
    public string[] Materials => Omen == null ? [Currency] : [Currency, Omen];
}

// Reviewed actions for standard boots. See docs/crafting-milestone-3.md for source evidence.
internal static partial class BootActions
{
    internal const string Version = "1.0.0.5.3";
    internal static readonly CraftMethod Transmute = new("Orb of Transmutation", "Normal", "Magic");
    internal static readonly CraftMethod Augment = new("Orb of Augmentation", "Magic", "Magic");
    internal static readonly CraftMethod Regal = new("Regal Orb", "Magic", "Rare");
    internal static readonly CraftMethod Exalt = new("Exalted Orb", "Rare", "Rare");
    internal static readonly CraftMethod Prefix = Exalt with { Side = "prefix", Omen = "Omen of Sinistral Exaltation" };
    internal static readonly CraftMethod Suffix = Exalt with { Side = "suffix", Omen = "Omen of Dextral Exaltation" };
    internal static readonly CraftMethod Annul = new("Orb of Annulment", "Rare", "Rare", Removes: true);
    internal static readonly CraftMethod[] All = BuildMethods();
}

internal sealed record RouteStep(CraftMethod Method, Affix Roll, Affix[] Pool, bool AnyRoll,
    Affix? Gain = null, Dictionary<string, Affix[]>? AfterLoss = null, Affix[]? Extra = null)
{
    public string Goal => Method.Reveals ? $"Choose if offered · {Roll.Label}" :
        Gain != null ? $"Lose {Roll.Label} and add {Gain.Label}" :
        Extra != null ? string.Join("\n", Extra.Prepend(Roll).Select(a => (Method.Removes ? "Lose " : "Add ") + a.Label)) :
        AnyRoll ? "Any eligible addition" : (Method.Removes ? "Remove " : "Add ") + Roll.Label;
}
internal sealed record CraftRoute(string Name, RouteStep[] Steps, bool Fresh)
{
    public string Materials => string.Join("  ·  ", Steps.SelectMany(s => s.Method.Materials)
        .GroupBy(n => n).Select(g => $"{g.Count()} × {g.Key}"));
    public string Label => $"{Name}  ·  {Steps.Length} {(Steps.Length == 1 ? "step" : "steps")}";
}
internal sealed record CraftPlan(string Status, string Base, CraftRoute[] Routes, bool Complete = false);

internal sealed partial class RoutePlanner(BootCatalog catalog)
{
    private sealed record State(string Rarity, Affix[] Mods)
    {
        public string Key => Rarity + "|" + string.Join("|", Mods.Select(a => $"{a.Id}:{a.Fractured}:{a.Desecrated}").Order(StringComparer.Ordinal));
        public State Apply(CraftMethod method, Affix roll) => new(method.To,
            method.Removes ? Mods.Where(m => m.Id != roll.Id).ToArray() : [..Mods, roll]);
    }

    private static Affix[] Outcomes(State state, CraftMethod action, Affix[] pool)
    {
        if (state.Rarity != action.From) return [];
        if (action.Reveals && (state.Mods.Any(a=>a.Desecrated) || state.Mods.Length >= 6 ||
            action.Omen == null && state.Mods.Count(a => a.Side != action.Side) != 3)) return [];
        if (action.Removes)
        {
            if (action.Omen == "Omen of Whittling" && state.Mods.Any(a=>a.Fractured || a.Desecrated)) return [];
            return state.Mods.Where(a => !a.Fractured && (action.MarkedId == null || a.Id == action.MarkedId) && (action.Side == null || a.Side == action.Side))
                .Where(a => action.Omen != "Omen of Light" || a.Desecrated)
                .Where(a => action.Omen != "Omen of Whittling" || a.Level == state.Mods.Min(m => m.Level)).ToArray();
        }
        int limit = action.To == "Magic" ? 1 : 3;
        var prefix = state.Mods.Count(a => a.Side == "prefix") < limit;
        var suffix = state.Mods.Count(a => a.Side == "suffix") < limit;
        var used = state.Mods.SelectMany(m => m.Groups).ToHashSet();
        // Retain the whole family as uncertain when the minimum would exclude it entirely.
        var excluded = action.Floor == 0 ? [] : pool.GroupBy(a => a.Family)
            .Where(g => g.Any(a => a.Level >= action.Floor)).Select(g => g.Key).ToHashSet();
        var grants = action.Grants?.Split('|');
        return pool.Where(a => (grants == null || grants.Contains(a.Id)) &&
            (a.Level >= action.Floor || !excluded.Contains(a.Family)) && (action.Draws > 1 || action.Side == null || a.Side == action.Side) &&
            (a.Side == "prefix" ? prefix : suffix) && !a.Groups.Any(used.Contains)).ToArray();
    }

    private static bool Done(State state, string[] targets) =>
        state.Rarity == "Rare" && targets.All(t => state.Mods.Any(m => m.Id == t));

    internal Affix[] NextDraw(Inspection item, RouteStep step, IReadOnlyList<Affix> selected)
    {
        if (selected.Count >= step.Method.Draws) return [];
        var state = new State(item.Rarity, item.Rows.Where(r=>r.Mod != null)
            .Select(r=>catalog.Mods[r.Mod!] with { Fractured=r.Fractured, Desecrated=r.Desecrated }).ToArray());
        foreach (var roll in selected) state = state.Apply(step.Method,roll);
        var pool = selected.Count == 0 ? step.Pool :
            Outcomes(state,step.Method.Removes ? BootActions.Annul : BootActions.Exalt,step.Pool);
        if (step.Method.Draws == 4 && step.Method.Side is string side)
            pool = pool.Where(a => a.Side == side || selected.All(s=>s.Side == side)).ToArray();
        return pool;
    }

    // Explore desired additions and promotion filler; keep the entire outcome pool on each step.
    private RouteStep[]? Find(State start, Affix[] pool, string[] targets, bool augmentation, string? focus,
        bool recover = false)
    {
        IEnumerable<(State, RouteStep)> ExpandState(State state)
        {
            var missing = targets.Where(t => !state.Mods.Any(a => a.Id == t)).ToHashSet();
            var method = state.Rarity switch
            {
                "Normal" => BootActions.Transmute,
                "Magic" when augmentation && state.Mods.Length == 1 => BootActions.Augment,
                "Magic" => BootActions.Regal,
                _ when focus == "prefix" && ReferenceEquals(state, start) => BootActions.Prefix,
                _ when focus == "suffix" && ReferenceEquals(state, start) => BootActions.Suffix,
                _ => BootActions.Exalt
            };
            if (catalog.Enabled(method))
            {
                var outcomes = Outcomes(state, method, pool);
                var choices = missing.Count == 0 ? outcomes.Take(1) : outcomes.Where(a => missing.Contains(a.Id));
                foreach (var roll in choices)
                    yield return (state.Apply(method, roll), new(method, roll, outcomes, missing.Count == 0));
            }
            if (!recover || state.Rarity != "Rare" || state.Mods.Length < 2 || !catalog.Enabled(BootActions.Annul))
                yield break;
            var losses = Outcomes(state, BootActions.Annul, pool);
            foreach (var loss in losses.Where(a => !targets.Contains(a.Id)))
            {
                if (!missing.Select(id => catalog.Mods[id]).Any(m => m.Groups.Intersect(loss.Groups).Any() ||
                    m.Side == loss.Side && state.Mods.Count(a => a.Side == m.Side) == 3)) continue;
                yield return (state.Apply(BootActions.Annul, loss), new(BootActions.Annul, loss, losses, false));
            }
        }
        return WitnessSearch.Shortest<State, string, RouteStep>(start, s => s.Key, s => Done(s, targets), ExpandState);
    }

    // Reconstruct an already replay-checked favorable sequence for a final reveal.
    private static State ApplyWitness(State state, RouteStep step)
    {
        state = state.Apply(step.Method,step.Roll);
        if (step.Gain != null) state = state.Apply(BootActions.Exalt,step.Gain);
        foreach (var extra in step.Extra ?? [])
            state = state.Apply(step.Method.Removes ? BootActions.Annul : BootActions.Exalt,extra);
        return state;
    }

    private bool Replay(State state, RouteStep[] steps, Affix[] pool, string[] targets, Evidence[] locks)
    {
        foreach (var step in steps)
        {
            if (step.Method.Removes && locks.Length != 0) return false;
            var outcomes = Outcomes(state, step.Method, pool);
            if (!outcomes.Contains(step.Roll) || !outcomes.SequenceEqual(step.Pool)) return false;
            if (step.Method.Replaces)
            {
                var branches = ReplacementPools(state, step.Method, pool);
                if (branches == null || step.AfterLoss == null || step.Gain == null ||
                    branches.Any(b => !step.AfterLoss.TryGetValue(b.Key, out var set) || !set.SequenceEqual(b.Value)) ||
                    !branches[step.Roll.Id].Contains(step.Gain)) return false;
            }
            state = state.Apply(step.Method, step.Roll);
            if (step.Gain != null) state = state.Apply(BootActions.Exalt, step.Gain);
            if ((step.Extra?.Length ?? 0) + 1 != step.Method.Draws) return false;
            foreach (var extra in step.Extra ?? [])
            {
                var draw = step.Method.Removes ? BootActions.Annul : BootActions.Exalt;
                if (!Outcomes(state, draw, pool).Contains(extra)) return false;
                state = state.Apply(draw, extra);
            }
            if (step.Method.Draws == 4 && step.Method.Side != null &&
                state.Mods.Count(a => a.Side == step.Method.Side) != 3) return false;
            if (locks.Any(l => !state.Mods.Any(a => a.Id == l.Mod))) return false;
        }
        return Done(state, targets);
    }

    private sealed record Setup(BootBase Basis, int Level, Affix[] Pool, State State, string[] Reveals);

    // Validates the project and observed item shared by route planning and outcome analysis.
    private (Setup? Setup, string? Pause) Prepare(CraftProject project)
    {
        (Setup?, string?) Pause(string reason) => (null, reason);
        var target = project.Target;
        if (target.Slot != catalog.Slot || target.Version != catalog.Version || catalog.Rules.Version != BootActions.Version)
            return Pause("Rules changed. Revalidate this project before continuing.");
        if (project.Details.ReviewRequired is { } warning) return Pause(warning);
        var observed = project.Details.Current?.Item;
        if (catalog.Bases.Any(b => b.Runeforged && (b.Id == target.BaseId || b.Id == project.Details.Current?.BaseId)))
            return Pause("Runeforged armour can be inspected. Crafting routes and odds for this base are unverified.");
        var reveals = target.Mods.Where(id=>catalog.Mods.TryGetValue(id,out var a) && a.Special == "Desecration" &&
            observed?.Rows.Any(r=>r.Desecrated && r.Mod == id) != true).ToArray();
        if (reveals.Length > 0 && !project.Details.AllowReveals)
            return Pause(catalog.RevealStatus(target,observed));
        var result = catalog.Evaluate(target,observed,reveals.Length > 0);
        if (result.Status != PoolStatus.Eligible) return Pause(result.Reason);
        var current = project.Details.Current;
        var basis = result.Bases.OrderBy(b => b.Drop).First();
        var level = target.Level ?? Math.Max(basis.Drop, result.Minimum);
        var pool = catalog.Mods.Values.Where(a => a.Natural && a.Level <= level && a.Tags.Contains(basis.Tags[0])).ToArray();
        var state = new State("Normal", []);
        if (current != null)
        {
            var item = current.Item;
            if (basis.Id != current.BaseId || item.Level != level || project.Details.LockLost(item))
                return Pause("Base, level or lock changed. Review the current item.");
            if (item.Flags.Any(flag=>!Explained(flag,item))) return Pause($"Paused · {string.Join(", ", item.Flags)}. No verified steps for these flags.");
            if (item.Rows.Any(r=>r.Header?.Contains("Unrevealed",StringComparison.OrdinalIgnoreCase) == true ||
                r.Text.Contains("Unrevealed",StringComparison.OrdinalIgnoreCase)))
                return Pause("Unrevealed modifier. Review the choices at the Well of Souls and rescan before crafting.");
            if (item.Rows.Any(r=>r.Fractured && r.Desecrated) || item.Rows.Count(r=>r.Desecrated)>1 ||
                item.Rarity != "Rare" && item.Rows.Any(r=>r.Fractured || r.Desecrated))
                return Pause("Unverified fracture or desecration combination. Check the original item.");
            if (item.Properties.Any(s => s.StartsWith("Sockets:") && s[8..].Trim().Any(c => c != 'S' && !char.IsWhiteSpace(c))))
                return Pause("Unverified socket state. Inspect the item and check for special effects.");
            var runes = item.Rows.Where(r=>r.Source=="Rune").ToArray();
            var sockets = item.Properties.Where(p => p.StartsWith("Sockets:")).Sum(p => p[8..].Count(c => c == 'S'));
            if (runes.Length > sockets || runes.Any(row => !catalog.KnownRune(row)))
                return Pause("Unverified socket effect. Socket bonuses are separate from exact affix tiers.");
            if (item.Rows.Any(r => r.Source is not ("Implicit" or "Prefix" or "Suffix" or "Rune")))
                return Pause("Use advanced English item text. Special sources, socket effects and unclassified lines need review.");
            var mods = new List<Affix>();
            foreach (var row in item.Rows.Where(r => r.Source is not ("Implicit" or "Rune")))
            {
                var candidates = InspectionReader.Candidates(catalog, row, basis, level);
                if (row.Mod == null || candidates.Length != 1 || candidates[0].Id != row.Mod || row.Header == null)
                    return Pause("A modifier is uncertain. Check its tier and source before continuing.");
                mods.Add(candidates[0] with { Fractured=row.Fractured, Desecrated=row.Desecrated });
            }
            if (item.Rarity is not ("Normal" or "Magic" or "Rare") ||
                item.Rarity != "Rare" && mods.Any(m => m.Special != null) ||
                (item.Rarity == "Normal") != (mods.Count == 0) ||
                item.Rarity == "Magic" && mods.GroupBy(m => m.Side).Any(g => g.Count() > 1) ||
                mods.Count > 0 && catalog.Evaluate(target with { Mods = mods.Select(a => a.Id).ToArray() },item).Status != PoolStatus.Eligible)
                return Pause("Rarity or affix layout is inconsistent. Inspect again.");
            state = new(item.Rarity, mods.ToArray());
        }
        return (new(basis, level, pool, state, reveals), null);
    }

    // An exclusive Abyss suffix is a conditional final choice. Never put it in the
    // ordinary Exalt pool or infer its chance from ordinary modifier weights.
    private IEnumerable<RouteStep> FinalReveals(Setup setup, State state, Affix desired, CraftDetails details)
    {
        if (!details.AllowReveals || state.Rarity != "Rare" || state.Mods.Any(a => a.Desecrated || a.Fractured) ||
            state.Mods.Count(a => a.Side == desired.Side) >= 3) yield break;
        var needsOmen = state.Mods.Count(a => a.Side != desired.Side) < 3;
        if (needsOmen && !details.AllowOmens) yield break;
        var omen = !needsOmen ? null : desired.Side == "prefix" ? "Omen of Sinistral Necromancy" : "Omen of Dextral Necromancy";
        var pool = setup.Pool.Concat(catalog.Rules.Sources.Where(a => a.Special == "Desecration" &&
            a.Level <= setup.Level && a.Tags.Contains(setup.Basis.Tags[0]))).ToArray();
        foreach (var bone in AllowedBones(setup.Level))
        {
            if (bone.Floor > desired.Level) continue;
            var rib = bone with { Side = desired.Side, Omen = omen };
            if (!catalog.Enabled(rib)) continue;
            var candidates = Outcomes(state, rib, pool);
            if (candidates.Contains(desired)) yield return new(rib, desired, candidates, false);
        }
    }

    private IEnumerable<CraftMethod> AllowedBones(int level)
    {
        yield return OddsModel.PreservedRib;
        if (level <= OddsModel.ForgeLevel) yield return OddsModel.GnawedRib;
        if (level >= OddsModel.AncientRib.Floor) yield return OddsModel.AncientRib;
    }

    internal CraftPlan Plan(CraftProject project)
    {
        var (setup, pause) = Prepare(project);
        if (setup == null) return new(pause!, "", []);
        CraftPlan Pause(string reason) => new(reason, "", []);
        var (basis, level, pool, state, reveals) = setup;
        var target = project.Target;
        var current = project.Details.Current;
        var observed = current?.Item;
        string BaseText() => $"{basis.Name} · iLvl {level}";
        var routes = new List<CraftRoute>();
        var locks = project.Details.Locks ?? [];
        var fresh = new State("Normal", []);
        if (current != null && Done(state, target.Mods)) return new("All exact targets met. Stop crafting.", BaseText(), [], true);
        void Add(string name, State initial, RouteStep[]? steps, bool restart)
        {
            if (steps is not { Length: > 0 } || steps.Any(s=>!catalog.Enabled(s.Method)) ||
                !Replay(initial, steps, pool, target.Mods, restart ? [] : locks)) return;
            routes.Add(new(name, steps, restart));
        }

        if (reveals.Length > 0)
        {
            if (reveals.Length != 1 || state.Mods.Any(a => a.Desecrated || a.Fractured) ||
                state.Mods.Count(a => a.Side == "suffix") >= 3)
                return Pause(catalog.RevealStatus(target,observed));
            var desired = catalog.Mods[reveals[0]];
            void Finish(State rare, CraftRoute? prior)
            {
                foreach (var reveal in FinalReveals(setup,rare,desired,project.Details))
                {
                    if (!Done(rare.Apply(reveal.Method, desired), target.Mods)) continue;
                    var name = $"Well of Souls · {reveal.Method.Label}";
                    routes.Add(prior == null ? new(name,[reveal],false) :
                        new($"{prior.Name} then {name}",[..prior.Steps,reveal],prior.Fresh));
                }
            }
            var other = target.Mods.Except(reveals).ToArray();
            if (Done(state,other)) Finish(state,null);
            else if (other.Length == 0)
            {
                // With a reveal as the only goal, promote first. "Any roll" is only
                // appropriate when no ordinary outcome can block the desired group.
                if (pool.Any(a => a.Groups.Intersect(desired.Groups).Any()))
                    return Pause("Start with rare armour with an open suffix and no conflicting modifier. Scan it before using a Rib.");
                var promote = Find(state,pool,[],false,null);
                if (promote != null && Replay(state,promote,pool,[],locks))
                    Finish(promote.Aggregate(state,ApplyWitness),new("Promote to rare",promote,current == null));
            }
            else
            {
                // Pin the chosen base and level. The final reveal can have a higher
                // minimum level than any of the preceding ordinary steps.
                var prior = Plan(project with
                {
                    Target = target with { Mods = other, BaseId = basis.Id, Level = level },
                    Details = project.Details with { AllowReveals = false }
                });
                foreach (var route in prior.Routes.Where(r => r.Steps.All(s => s.Method.MarkedId == null)))
                {
                    var rare = route.Fresh ? fresh : state;
                    foreach (var step in route.Steps) rare = ApplyWitness(rare,step);
                    Finish(rare,route);
                }
            }
            return routes.Count > 0
                ? new("Conditional reveal · the target may not be offered.",BaseText(),routes.ToArray())
                : new(!project.Details.AllowOmens ? "Enable omens to constrain desecration when both sides are open." :
                    catalog.RevealStatus(target,observed),BaseText(),[]);
        }
        var standard = Find(state, pool, target.Mods, false, null);
        Add(current == null ? "Start from normal" : "Keep existing rolls", state, standard, current == null);
        if (state.Rarity == "Normal" || state.Rarity == "Magic" && state.Mods.Length == 1)
        {
            var alt = Find(state, pool, target.Mods, true, null);
            if (alt != null && alt.Length == standard?.Length)
                Add("Augment before Regal", state, alt, current == null);
        }
        if (state.Rarity == "Rare" && standard != null && project.Details.AllowOmens)
        {
            var sides = standard[0].Pool.Select(a => a.Side).Distinct().ToArray();
            if (sides.Length > 1)
                foreach (var side in sides)
                    Add($"Target a {side}", state, Find(state, pool, target.Mods, false, side), false);
        }
        if (standard == null && state.Rarity == "Rare" && state.Mods.Length > 1 && project.Details.AllowRemoval && locks.Length == 0)
        {
            var removable = Outcomes(state,BootActions.Annul,pool);
            foreach (var removed in removable.Where(a => !target.Mods.Contains(a.Id)))
            {
                var follow = Find(state.Apply(BootActions.Annul, removed), pool, target.Mods, false, null);
                if (follow != null)
                    Add($"Risk losing a roll · {removed.Side} T{removed.Tier} {removed.Text}", state, [new(BootActions.Annul, removed, removable, false), ..follow], false);
            }
        }
        Expand(state, project, pool, level, routes, Add);
        OfferForgemarks(state, project, pool, level, Add);
        var remaining = target.Mods.Except(state.Mods.Select(a => a.Id)).ToArray();
        if (remaining.Length == 1 && catalog.Mods[remaining[0]] is { Natural: true } last)
            foreach (var step in FinalReveals(setup,state,last,project.Details))
                routes.Add(new($"Well of Souls · {step.Method.Label}",[step],false));
        if (state.Rarity == "Rare" && project.Details.AllowRemoval && locks.Length == 0 &&
            routes.Count == 0 && target.Mods.All(id => state.Mods.Any(a => a.Id == id) || pool.Any(a => a.Id == id)))
            Add("Clear blockers and rebuild · random removal", state, Find(state, pool, target.Mods, false, null, recover: true), false);
        if (current != null && state.Rarity != "Normal")
            Add("Start over on a separate item", fresh, Find(fresh, pool, target.Mods, false, null), true);
        var status = current == null ? "Preview · inspect the starting item first."
            : standard != null ? "You can keep every existing roll on this path."
            : routes.Any(r => !r.Fresh && r.Steps.All(s => !s.Method.Removes)) ? "An additive route was found. Review its conditions before spending."
            : locks.Length > 0 ? $"No additive path found. Random removal blocked by locks · {string.Join(", ", locks.Select(l => l.Text))}."
            : routes.Any(r => !r.Fresh) ? "Only risky paths found. Review every possible loss before spending."
            : target.Mods.Any(id => catalog.Mods[id].Special != null) ? "Special replacement needs a rare item, an open slot and removal enabled. No reviewed path found."
            : "No reviewed route found on this item. This does not prove the target is impossible.";
        if (catalog.Changes != null && !routes.Any(r=>!r.Fresh))
            status = $"Limited by rule revision {catalog.Changes.Revision}. {catalog.Changes.Note}";
        return new(status, BaseText(), routes.ToArray());
    }

    internal static bool Explained(string flag, Inspection item) =>
        flag == "Fractured Item" && item.Rows.Any(r=>r.Fractured) ||
        flag == "Desecrated" && item.Rows.Any(r=>r.Desecrated);

    internal static (string? Pause, string? Outcome) Compare(Inspection? before, Inspection after,
        RouteStep? planned, bool replaced, string[] targets)
    {
        if (before == null) return (null, null);
        if (replaced) return ("Base, level or lock changed. Verify the current item and remaining locks.", null);
        if (before.Rows.Any(r=>r.Fractured && !after.Rows.Contains(r)))
            return ("A permanent fractured modifier changed. Verify this is the same item.",null);
        if (planned == null) return (null, null);
        if (before.Rarity != planned.Method.From || after.Flags.Any(f=>!Explained(f,after)) ||
            after.Rows.Except(before.Rows).Any(r=>r.Fractured != (planned.Method.MarkedId != null) || r.Desecrated != planned.Method.Reveals) ||
            before.Level != after.Level ||
            !before.Properties.Where(IsFixed).SequenceEqual(after.Properties.Where(IsFixed)))
            return ("Unexpected item state. Verify rarity, flags and sockets before continuing.", null);
        static bool IsFixed(string text) => text.StartsWith("Sockets:") || text.StartsWith("Quality:");
        var added = after.Rows.Except(before.Rows).ToArray();
        var lost = before.Rows.Except(after.Rows).ToArray();
        if (added.Length == 0 && lost.Length == 0 && before.Rarity == after.Rarity)
            return ("No change detected. Check the copied item and any currency used before continuing.", null);
        var remove = planned.Method.Removes;
        if (planned.Method.Replaces)
        {
            if (after.Rarity != planned.Method.To || lost.Length != 1 || added.Length != 1 ||
                lost[0].Mod is not string id || planned.AfterLoss == null ||
                !planned.AfterLoss.TryGetValue(id, out var gains) || !gains.Any(a => a.Id == added[0].Mod))
                return ("Unexpected replacement. Review both changes and spend.", null);
            var expected = id == planned.Roll.Id && added[0].Mod == planned.Gain?.Id;
            return (null, $"{(expected ? "Hit" : "Miss")} · Lost {lost[0].Text} · Added {added[0].Text}");
        }
        if (planned.Extra != null)
        {
            if (remove)
            {
                if (after.Rarity != planned.Method.To || added.Length != 0 || lost.Length != planned.Method.Draws ||
                    lost.Any(row => !planned.Pool.Any(a => a.Id == row.Mod)))
                    return ("Unexpected removal. Review the lost rolls and spend.", null);
                var success = planned.Extra.Prepend(planned.Roll).All(a => lost.Any(r => r.Mod == a.Id));
                return (null, $"{(success ? "Hit" : "Miss")} · Lost {string.Join(" and ", lost.Select(r => r.Text))}");
            }
            var ids = added.Select(r => r.Mod).ToArray();
            if (lost.Length != 0 || ids.Length != planned.Method.Draws || after.Rarity != planned.Method.To ||
                planned.Method.Side != null && added.Count(r => r.Source.Equals(planned.Method.Side, StringComparison.OrdinalIgnoreCase)) != 3 ||
                ids.Distinct().Count() != ids.Length || ids.Any(id => !planned.Pool.Any(a => a.Id == id)) ||
                planned.Pool.Where(a => ids.Contains(a.Id)).SelectMany(a => a.Groups).GroupBy(g => g).Any(g => g.Count() > 1) ||
                after.Rows.Where(r => r.Source is "Prefix" or "Suffix").GroupBy(r => r.Source).Any(g => g.Count() > 3))
                return ("Unexpected batch. Review the new modifiers and spend.", null);
            return (null, $"{(planned.Extra.Prepend(planned.Roll).All(a => ids.Contains(a.Id)) ? "Hit" : "Miss")} · {ids.Length} modifiers added");
        }
        var change = remove ? lost : added;
        if (after.Rarity != planned.Method.To || change.Length != 1 || (remove ? added : lost).Length != 0 ||
            !planned.Pool.Any(m => m.Id == change[0].Mod))
            return ("Unexpected result. Verify the item, modifier sources and spend before continuing.", null);
        var hit = planned.AnyRoll || (remove ? change[0].Mod == planned.Roll.Id : targets.Contains(change[0].Mod!));
        return (null, $"{(hit ? "Hit" : "Miss")} · {(remove ? "Removed" : "Added")} {change[0].Text}");
    }
}
