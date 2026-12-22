namespace Poe2BuildSync.Crafting;

internal sealed partial class BootCatalog
{
    internal string RevealStatus(Target target, Inspection? item)
    {
        const string pause = "Desecration · ";
        if (item?.Rarity != "Rare") return pause + "Requires rare armour. No reveal forecast.";
        if (item.Rows.Any(r=>r.Desecrated)) return pause + "Already desecrated. A second Rib is blocked.";
        if (item.Rows.Any(r=>r.Fractured)) return pause + "Combination with fractures unverified.";
        if (item.Flags.Length > 0 || item.Rows.Any(r => r.Source != "Implicit" && !(r.Source == "Rune" && KnownRune(r)) &&
            (r.Source is not ("Prefix" or "Suffix") || r.Mod == null || !Mods.ContainsKey(r.Mod))))
            return pause + "Special or unresolved item. Check for an existing unrevealed modifier at the Well of Souls.";
        var rolls = item.Rows.Where(r => r.Source is "Prefix" or "Suffix").Select(r => Mods[r.Mod!]).ToArray();
        if (rolls.Length >= 6) return pause + "Full item. A random modifier can be lost. No safe addition.";
        if (rolls.Count(a => a.Side == "suffix") >= 3)
            return pause + "No open suffix for an exclusive reveal in this snapshot.";
        var desired = target.Mods.Where(id => Mods.TryGetValue(id, out var a) && a.Special == "Desecration")
            .Select(id => Mods[id]).ToArray();
        if (desired.Any(a => a.Level > item.Level))
            return pause + "Target exceeds the listed modifier level. Other sources unknown.";
        if (desired.Any(a => rolls.Any(b => b.Groups.Intersect(a.Groups).Any())))
            return pause + "A target group is occupied. No verified reveal path.";
        var ribs = "Preserved Rib" + (item.Level <= 64 ? ", Gnawed Rib" : "") +
            (item.Level >= 40 ? ", Ancient Rib" : "");
        return pause + $"Level candidates · {ribs}. Exclusive entries use suffixes. " +
            "Enable Desecration with Abyss bones in Crafting methods for the conditional path. Choices and odds unknown.";
    }

    // Reference entries never become executable actions through a text match.
    internal IEnumerable<string> Reference(CraftProject project, bool includeUnmapped = false)
    {
        var item = project.Details.Current?.Item;
        var rows = item?.Rows.Where(r => r.Source is "Prefix" or "Suffix").ToArray() ?? [];
        var rare = item?.Rarity == "Rare";
        var locked = project.Details.Locks is { Length: > 0 };
        var level = project.Target.Level;
        var basis = Bases.FirstOrDefault(b => b.Id == project.Target.BaseId);
        yield return "Exact tiers only · A route shows one favorable sequence. Alternatives and outcome weights are incomplete.";
        yield return $"{Rules.Inventory.Length} currency, omen and soul core records audited by ID. Search to include unmapped and legacy names. Multiple active omens are unverified.";
        yield return "Essences · Magic upgrades require a matching target, compatible base, level and open group. Rare replacements can destroy a roll.";
        var fracture = rows.Where(r=>!r.Fractured && !r.Desecrated && r.Mod!=null &&
            Mods.TryGetValue(r.Mod,out var mod) && mod.Natural).ToArray();
        yield return "Fracturing Orb · " + (rows.Any(r=>r.Fractured) ? "Fracture present. Permanent modifiers excluded from removals." :
            !rare || fracture.Length < 4 ? "Needs four verified fracturable modifiers on a rare item. Desecrated rolls excluded." :
            "Potential permanent results · " + string.Join(" / ",fracture.Select(r=>r.Text)) + ". Selection odds unknown.");
        yield return "Forgemarks · " + (rows.Any(r=>r.Fractured) ? "Blocked by an existing fracture." :
            "Enable removal to replace a chosen roll permanently. Scarlet Hide works up to iLvl 64. Enable upgraded materials for Incurable Hide (floor 35) or Undying Hide (floor 50).");
        if (Slot == ArmourSlot.BodyArmour) yield return "Essence of Delirium · Random notable. No exact passive or odds can be promised.";
        yield return RevealStatus(project.Target, item);
        yield return "Desecration · Necromancy omens constrain the side. Abyssal Echoes allows one reroll. Light targets desecrated removal. Putrefaction risks all rolls and corruption. Mark of the Abyssal Lord is replaced on desecration.";
        yield return "Corruption · Vaal Orb and Omen of Corruption · Unpredictable changes can end the craft. Architect's Orb can destroy corrupted equipment.";
        yield return "Kopec's Orb of Sacrifice · Upgrading a corruption enchantment risks a random modifier. No safe exact-tier path.";
        yield return "Vaal Armourer's Infuser · Quality gain risks corruption. No verified exact-tier benefit.";
        yield return "Sockets · Artificer's Orb, runes and soul cores · " +
            (item?.Properties.FirstOrDefault(p => p.StartsWith("Sockets:")) ?? "Capacity unverified") +
            ". Socket bonuses never satisfy exact affix targets.";
        yield return "Armourer's Scrap and Divine Orb · Quality or value changes cannot add a missing exact affix tier.";
        yield return "Recombination, Runemastered bases, sanctification, multi-omen interactions and special item states · No reviewed route.";
        foreach (var m in Methods)
        {
            string effect = m.Grants != null ? string.Join(" or ", m.Grants.Split('|').Select(id => Mods[id].Label))
                : m.Draws > 1 ? $"Adds {m.Draws} modifiers"
                : m.Replaces ? "Random replacement"
                : m.Removes ? "Random removal" : "Random addition";
            if (m.Draws == 2 && m.Removes) effect = "Removes two random modifiers";
            if (m.Side != null) effect += $" · {m.Side} {(m.Removes ? "loss" : "addition")}";
            if (m.Floor > 0) effect += $" · minimum {m.Floor} with family exceptions";
            if (!Enabled(m)) effect += " · disabled by rule update";
            else if (item?.Flags.Any(f=>!RoutePlanner.Explained(f,item)) == true) effect += " · item state blocked";
            else if (m.Omen != null && !project.Details.AllowOmens) effect += " · enable omens";
            else if (m.Floor != 0 && !project.Details.AllowTiered) effect += " · enable upgraded orbs";
            else if (m.Draws > 1 && !project.Details.AllowBatch) effect += " · enable multiple rolls";
            else if (m.Removes && (locked || !project.Details.AllowRemoval)) effect += locked ? " · locked" : " · removal disabled";
            else if (m.Reveals) effect += " · conditional reveal only";
            else if (m.Omen == "Omen of Light" && !rows.Any(r=>r.Desecrated)) effect += " · needs a desecrated modifier";
            else if (item != null && item.Rarity != m.From) effect += $" · needs {m.From} rarity";
            else if (level < m.Floor) effect += " · below minimum";
            else if (m.Grants != null && m.Grants.Split('|').Select(id => Mods[id]).Any(a =>
                a.Level > level || basis != null && !a.Tags.Contains(basis.Tags[0]) ||
                rows.Any(r => r.Mod != null && Mods.TryGetValue(r.Mod, out var existing) && existing.Groups.Intersect(a.Groups).Any())))
                effect += " · outside reviewed pool or group occupied";
            yield return $"{m.Label} · {effect}";
        }
        foreach (var a in Mods.Values.Where(a => !a.Supported && !a.Id.StartsWith("query:")))
        {
            var reason = level < a.Level ? $"below listed level {a.Level}" :
                rows.Any(r => r.Mod != null && Mods.TryGetValue(r.Mod, out var mod) && mod.Groups.Intersect(a.Groups).Any()) ?
                "group occupied" : "outcome unverified";
            yield return $"{a.Special ?? "Corruption"} · {a.Side} · {a.Text} · {reason}";
        }
        foreach (var name in Rules.Materials.Except(Methods.SelectMany(m => m.Materials)))
            yield return $"{name} · No reviewed exact-tier step for {Slot.Name()}.";
        foreach (var socket in Rules.Sockets)
            yield return $"Socket · {socket.Name} · {socket.Text}";
        if (includeUnmapped)
        {
            var reviewed = Rules.Materials.Concat(Rules.Sockets.Select(s=>s.Name))
                .Concat(Methods.SelectMany(m=>m.Materials)).ToHashSet();
            foreach (var record in Rules.Inventory.Where(m=>!reviewed.Contains(m.Name)).DistinctBy(m=>m.Name))
                yield return $"{record.Name} · unverified or legacy export. No reviewed action.";
        }
    }
}
