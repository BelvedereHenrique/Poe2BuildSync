namespace Poe2BuildSync.Crafting;

internal static partial class BootActions
{
    internal static CraftMethod[] ForSlot(ArmourSlot slot, Affix[] sources)
    {
        if (slot == ArmourSlot.Boots) return All;
        var grants = sources.Where(a => a.Supported).Select(a => (a.Special!, a.Id)).ToList();
        if (slot == ArmourSlot.Helmet) grants.Add(("Essence of Hysteria", "GlobalMinionSpellSkillGemLevel1"));
        if (slot == ArmourSlot.BodyArmour) grants.Add(("Essence of Hysteria", "AttackerTakesDamage6"));
        return BuildMethods(slot, grants);
    }

    // Match exact ranges, not translated stat labels. See docs/crafting-mechanics.md.
    private static CraftMethod[] BuildMethods(ArmourSlot slot = ArmourSlot.Boots, IEnumerable<(string, string)>? grants = null)
    {
        List<CraftMethod> actions = [Transmute, Augment, Regal, Exalt, Prefix, Suffix, Annul];
        void Pair(CraftMethod action, string type)
        {
            actions.Add(action with { Side = "prefix", Omen = $"Omen of Sinistral {type}" });
            actions.Add(action with { Side = "suffix", Omen = $"Omen of Dextral {type}" });
        }
        Pair(Regal, "Coronation");
        Pair(Annul, "Annulment");
        actions.Add(Annul with { Omen = "Omen of Light" });
        var rib = new CraftMethod("Preserved Rib","Rare","Rare","suffix",Reveals:true);
        actions.Add(rib);
        actions.Add(rib with { Omen = "Omen of Dextral Necromancy" });
        var chaos = new CraftMethod("Chaos Orb", "Rare", "Rare", Removes: true, Replaces: true);
        actions.Add(chaos);
        Pair(chaos, "Erasure");
        actions.Add(chaos with { Omen = "Omen of Whittling" });
        foreach (var (currency, id) in grants ?? new[] {
            ("Essence of Hysteria", "MovementVelocity5"), ("Essence of Horror", "EssenceLocalRuneAndSoulCoreEffect1"),
            ("Mystic Alloy", "AlloySpiritOnBoots1"), ("Cyclonic Alloy", "AlloySkillEffectDuration1"),
            ("Sovereign Alloy", "AlloyLocalWardIncreasePercent1"),
            ("Expansive Alloy", "AlloyTemporaryMinionSkillLimit1") })
        {
            var replacement = chaos with { Currency = currency, Grants = id };
            actions.Add(replacement);
            Pair(replacement, "Crystallisation");
        }
        foreach (var action in new[] { Transmute, Augment, Regal, Exalt, chaos })
        {
            bool magic = action.To == "Magic";
            actions.Add(action with { Currency = "Greater " + action.Currency, Floor = magic ? 44 : 35 });
            actions.Add(action with { Currency = "Perfect " + action.Currency, Floor = magic ? 70 : 50 });
        }
        var alchemy = new CraftMethod("Orb of Alchemy", "Normal", "Rare", Draws: 4);
        actions.Add(alchemy);
        Pair(alchemy, "Alchemy");
        actions.Add(Exalt with { Omen = "Omen of Greater Exaltation", Draws = 2 });
        actions.Add(Annul with { Omen = "Omen of Greater Annulment", Draws = 2 });

        void Essence(string name, string family, int lesser, int regular, int greater)
        {
            foreach (var (grade, index) in new[] { ("Lesser ", lesser), ("", regular), ("Greater ", greater) })
            {
                // One export identifier carries a trailing underscore.
                var ids = string.Join("|", family.Split('|').Select(f => f + index +
                    (f == "LocalIncreasedEvasionAndEnergyShield" && index == 5 ? "_" : "")));
                actions.Add(Regal with { Currency = $"{grade}Essence of {name}", Grants = ids });
            }
        }
        if (slot is ArmourSlot.BodyArmour or ArmourSlot.Helmet) Essence("the Body", "IncreasedLife", 3, 7, 8);
        else Essence("the Body", "IncreasedLife", 3, 6, 7);
        if (slot != ArmourSlot.BodyArmour)
        {
            Essence("the Mind", "IncreasedMana", 3, 6, 7);
            Essence("Opulence", "ItemFoundRarityIncrease", 1, 2, 3);
        }
        if (slot == ArmourSlot.Gloves)
            actions.Add(Regal with { Currency = "Greater Essence of Battle", Grants = "IncreasedAccuracy7" });
        Essence("Ruin", "ChaosResist", 1, 2, 4);
        Essence("Insulation", "FireResist", 2, 4, 6);
        Essence("Thawing", "ColdResist", 2, 4, 6);
        Essence("Grounding", "LightningResist", 2, 4, 6);
        // Enhancement grants the defence roll of the base's own type. Only one of these is ever in a base's pool.
        Essence("Enhancement", "LocalIncreasedPhysicalDamageReductionRatingPercent|LocalIncreasedEvasionRatingPercent|" +
            "LocalIncreasedEnergyShieldPercent|LocalIncreasedArmourAndEvasion|LocalIncreasedArmourAndEnergyShield|" +
            "LocalIncreasedEvasionAndEnergyShield", 2, 4, 5);
        // The Infinite grants an attribute the base can roll: one on pure bases, either of two on hybrids.
        Essence("the Infinite", "Strength|Dexterity|Intelligence", 2, 4, 6);
        return actions.ToArray();
    }
}

internal sealed partial class RoutePlanner
{
    // The odds model can explore multiple marks. Guidance names one exact roll and
    // stops at the bench result, since every revealed replacement is permanent.
    private void OfferForgemarks(State state, CraftProject project, Affix[] pool, int level, Offer offer)
    {
        if (state.Rarity != "Rare" || state.Mods.Length < 2 ||
            state.Mods.Any(a => a.Fractured || a.Desecrated || !a.Natural)) return;
        var goals = project.Target.Mods;
        var remaining = goals.Except(state.Mods.Select(a => a.Id)).ToArray();
        if (remaining.Length != 1 || catalog.Mods[remaining[0]] is not { Natural: true } desired) return;
        foreach (var hide in AllowedForges(project.Details, level))
        foreach (var loss in state.Mods.Where(a => a.Side == desired.Side && !goals.Contains(a.Id)))
        {
            if (desired.Level < hide.Floor) continue;
            var mark = hide with { Mark = loss.Label, MarkedId = loss.Id, Side = loss.Side };
            var branches = ReplacementPools(state, mark, pool);
            if (branches == null || !branches.TryGetValue(loss.Id, out var gains) || !gains.Contains(desired)) continue;
            offer(mark.Label, state, [new(mark,loss,[loss],false,desired,branches)], false);
        }
    }

    private Dictionary<string, Affix[]>? ReplacementPools(State state, CraftMethod method, Affix[] pool)
    {
        // Do not infer that a forced mod can bypass an occupied group or a full side.
        var addition = BootActions.Exalt with { Grants = method.Grants, Floor = method.Floor,
            Side = method.MarkedId == null ? null : method.Side };
        if (method.Grants != null && catalog.Mods[method.Grants] is { Special: not null } forced)
        {
            if (!forced.Supported || forced.Special != method.Currency) return null;
            pool = [forced];
        }
        if (method.Grants != null && Outcomes(state, addition, pool).Length == 0) return null;
        var branches = new Dictionary<string, Affix[]>();
        foreach (var lost in Outcomes(state, method, pool))
        {
            var gains = Outcomes(state.Apply(method, lost), addition, pool);
            if (gains.Length == 0) return null;
            branches.Add(lost.Id, gains);
        }
        return branches;
    }

    private delegate void Offer(string name, State initial, RouteStep[]? steps, bool fresh);

    private void Expand(State start, CraftProject project, Affix[] pool, int level,
        List<CraftRoute> routes, Offer offer)
    {
        var details = project.Details;
        var targets = project.Target.Mods;
        bool fresh = details.Current == null;
        var missing = targets.Where(t => start.Mods.All(m => m.Id != t)).ToHashSet();
        bool Allowed(CraftMethod m) => Permitted(m, details, level) &&
            (!m.Removes || details.Locks is not { Length: > 0 });

        // A forced rare replacement needs a disposable roll. Never propose adding
        // speculative filler to an existing rare just to make a replacement possible.
        if (start.Rarity != "Rare" && details.AllowRemoval && details.Locks is not { Length: > 0 })
        {
            foreach (var method in catalog.Methods.Where(m => m.Replaces && m.Omen == null &&
                         m.Grants != null && missing.Contains(m.Grants) && !catalog.Mods[m.Grants].Natural))
            {
                var required = targets.Where(t => t != method.Grants).ToArray();
                if (required.Any(id => !catalog.Mods[id].Natural)) continue;
                var filler = pool.FirstOrDefault(a => a.Side == "prefix" &&
                    !start.Mods.Any(b => b.Groups.Intersect(a.Groups).Any()) &&
                    !targets.Any(id => catalog.Mods[id].Groups.Intersect(a.Groups).Any()));
                if (filler == null) continue;
                var prior = Find(start, pool, [..required, filler.Id], false, null);
                if (prior == null) continue;
                var rare = prior.Aggregate(start, (s, step) => s.Apply(step.Method, step.Roll));
                var branches = ReplacementPools(rare, method, pool);
                if (branches == null || !branches.TryGetValue(filler.Id, out var gains)) continue;
                offer($"Promote then risk {method.Currency}", start,
                    [..prior, new(method, filler, rare.Mods, false, gains.Single(), branches)], fresh);
            }
        }

        // Reserve the desired essence tier for promotion, even when it is the only target.
        foreach (var method in catalog.Methods.Where(m => m.From == "Magic" && m.Grants != null &&
                     m.Grants.Split('|').Any(missing.Contains) && start.Rarity != "Rare"))
        {
            var magic = start;
            RouteStep[] prior = [];
            // A grant list covers every base type. Only the entries this base can roll apply.
            var ids = method.Grants!.Split('|').Where(id => pool.Any(a => a.Id == id)).ToArray();
            if (ids.Length == 0) continue;
            if (start.Rarity == "Normal")
            {
                var first = pool.FirstOrDefault(a => missing.Contains(a.Id) && !ids.Contains(a.Id)) ??
                    pool.FirstOrDefault(a => !ids.Contains(a.Id) &&
                        !pool.Any(b => targets.Contains(b.Id) && a.Groups.Intersect(b.Groups).Any()));
                if (first == null) continue;
                prior = [new(BootActions.Transmute, first, pool, false)];
                magic = start.Apply(BootActions.Transmute, first);
            }
            var options = Outcomes(magic, method, pool);
            if (options.Length != ids.Length) continue;
            foreach (var desired in options.Where(a => missing.Contains(a.Id)))
            {
                var tail = Find(magic.Apply(method, desired), pool, targets, false, null);
                if (tail == null) continue;
                var before = routes.Count;
                offer(method.Label + (ids.Length > 1 ? $" · {desired.Family}" : ""), start,
                    [..prior, new(method, desired, options, false), ..tail], fresh);
                if (start.Rarity == "Magic" && options.Length == 1 && routes.Count > before)
                {
                    var route = routes[^1];
                    routes.RemoveAt(before);
                    routes.Insert(0, route);
                }
            }
        }

        foreach (var method in catalog.Methods.Where(m => !m.Reveals && m.From == start.Rarity && Allowed(m)))
        {
            if (method.Removes)
            {
                if (method.Grants != null && !missing.Contains(method.Grants)) continue;
                if (start.Mods.Length < 2 || method == BootActions.Annul) continue;
                var losses = Outcomes(start, method, pool);
                if (method.Draws == 2)
                {
                    if (losses.Length < 3 || routes.Any(r => !r.Steps[0].Method.Removes)) continue;
                    var disposable = losses.Where(a => !targets.Contains(a.Id)).ToArray();
                    foreach (var first in disposable)
                    foreach (var second in disposable.Where(a => string.CompareOrdinal(a.Id, first.Id) > 0))
                    {
                        var reduced = start.Apply(method, first).Apply(method, second);
                        var follow = Find(reduced, pool, targets, false, null);
                        if (follow == null || Find(start.Apply(method, first), pool, targets, false, null) != null ||
                            Find(start.Apply(method, second), pool, targets, false, null) != null) continue;
                        offer($"{method.Label} · {first.Family} + {second.Family}", start,
                            [new(method, first, losses, false, Extra: [second]), ..follow], false);
                    }
                    continue;
                }
                if (method.Omen != null && losses.Length == start.Mods.Count(a=>!a.Fractured)) continue;
                if (method.Floor > 0 && !pool.Any(a => a.Level >= method.Floor && missing.Contains(a.Id))) continue;
                var branches = method.Replaces ? ReplacementPools(start, method, pool) : null;
                if (method.Replaces && branches == null) continue;
                foreach (var loss in losses.Where(a => !targets.Contains(a.Id)))
                {
                    var reduced = start.Apply(method, loss);
                    var name = $"{method.Label} · lose {loss.Family}";
                    if (branches == null)
                    {
                        if (routes.Any(r => !r.Steps[0].Method.Removes)) continue;
                        var follow = Find(reduced, pool, targets, false, null);
                        if (follow != null) offer(name, start, [new(method, loss, losses, false), ..follow], false);
                        continue;
                    }
                    foreach (var gain in branches[loss.Id].Where(a => missing.Contains(a.Id) && a.Level >= method.Floor))
                    {
                        var follow = Find(reduced.Apply(BootActions.Exalt, gain), pool, targets, false, null);
                        if (follow == null) continue;
                        offer(name + $" → {gain.Family}", start,
                            [new(method, loss, losses, false, gain, branches), ..follow], false);
                        break;
                    }
                }
                continue;
            }
            if (method.Draws > 1)
            {
                if (missing.Count < method.Draws || start.Mods.Length + method.Draws > 6) continue;
                var draws = pool.Where(a => missing.Contains(a.Id)).OrderByDescending(a => a.Side == method.Side)
                    .Take(method.Draws).ToArray();
                if (draws.Length != method.Draws) continue;
                var next = start.Apply(method, draws[0]);
                foreach (var a in draws.Skip(1)) next = next.Apply(BootActions.Exalt, a);
                var follow = Find(next, pool, targets, false, null);
                if (follow != null) offer(method.Label, start,
                    [new(method, draws[0], Outcomes(start, method, pool), false, Extra: draws[1..]), ..follow], fresh);
                continue;
            }
            if (method.Floor == 0 && !(method.From == "Magic" && method.Side != null)) continue;
            var options = Outcomes(start, method, pool);
            foreach (var roll in options.Where(a => a.Level >= method.Floor && missing.Contains(a.Id)))
            {
                var follow = Find(start.Apply(method, roll), pool, targets, false, null);
                if (follow == null) continue;
                offer(method.Label, start, [new(method, roll, options, false), ..follow], fresh);
                break;
            }
        }
    }
}
