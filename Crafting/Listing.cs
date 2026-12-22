namespace Poe2BuildSync.Crafting;

internal static class Listing
{
    internal static string Verify(BootCatalog catalog, CraftProject project, string text)
    {
        var item = InspectionReader.Parse(text, catalog.Slot);
        var target = project.Target;
        var bases = InspectionReader.Bases(catalog,item.Base);
        if (item.Rarity != "Rare" || item.Flags.Length != 0 || bases.Length != 1 ||
            target.BaseId != null && target.BaseId != bases[0].Id || target.Level > item.Level ||
            target.Mods.Length == 0 || catalog.Evaluate(target).Status != PoolStatus.Eligible)
            throw new InvalidDataException("Check the base, level, target and item state.");
        var rows = item.Rows.Select(row =>
        {
            if (row.Source == "Implicit") return row;
            var mods = InspectionReader.Candidates(catalog,row,bases[0],item.Level);
            if (row.Source is not ("Prefix" or "Suffix") || row.Header == null || mods.Length != 1)
                throw new InvalidDataException("Use full advanced text with unambiguous tiers.");
            return row with { Mod = mods[0].Id };
        }).ToArray();
        var obs = new Observation(Guid.NewGuid(), DateTimeOffset.UtcNow,bases[0].Id,item with { Rows = rows });
        var test = project with { Target = target with { BaseId = bases[0].Id, Level = item.Level },
            Details = new CraftDetails(obs,project.Details.Locks) };
        if (!new RoutePlanner(catalog).Plan(test).Complete)
            throw new InvalidDataException("Incomplete match. Check exact tiers and locked rolls.");
        return $"{item.Base} · iLvl {item.Level}\n" + string.Join("\n",target.Mods.Select(id=>"✓ " + catalog.Mods[id].Label));
    }
}
