namespace Poe2BuildSync.Crafting;

// Use only a single exact natural family from the embedded, version-checked armour data.
// Other bases retain their clipboard evidence even if they have no local catalog.
internal sealed record InspectFamily(string Revision,Affix Modifier,InspectRoll[] ThisTier,
    InspectRoll[] AllTiers,InspectRoll[] AtLevel)
{
    internal int Tier => Modifier.Tier;
    internal int Required => Modifier.Level;
    private static readonly Dictionary<string,Lazy<BootCatalog>> Catalogs=Enum.GetValues<ArmourSlot>()
        .ToDictionary(s=>s.ItemClass(),s=>new Lazy<BootCatalog>(()=>new BootCatalog(slot:s)));

    internal static bool Supports(string itemClass) => Catalogs.ContainsKey(itemClass);

    internal static (BootCatalog Catalog,BootBase Base)? Resolve(InspectAffix[] groups,string itemClass,
        string name,bool magic,int level,Func<BootCatalog?>? activeBoots)
    {
        if (!Catalogs.TryGetValue(itemClass,out var source)) return null;
        try
        {
            var catalog=itemClass=="Boots" && activeBoots!=null ? activeBoots() : source.Value;
            if (catalog==null || catalog.Slot.ItemClass()!=itemClass ||
                InspectionReader.Bases(catalog,name,magic) is not [var basis] ||
                basis.Legacy || basis.Runeforged || basis.Tags.Length==0 || basis.Drop>level) return null;
            for (int i=0;i<groups.Length;i++)
            {
                var group=groups[i];
                if (group.Side==null || group.Source is not ("Explicit" or "Fractured") ||
                    group.Rolls.Any(r=>r.Conflict || r.Low<0)) continue;
                var row=new Evidence(group.Side,group.Text,group.Header);
                if (InspectionReader.Candidates(catalog,row,basis,level) is not [var match] ||
                    !match.Natural || match.Tier<=0) continue;
                var shape=InspectionReader.Normalize(group.Text);
                var actual=InspectionReader.Normalize(match.Text);
                if (shape.Values.Count==0 || shape.Values.Count!=actual.Values.Count) continue;
                InspectRoll[] Ranges(InspectionReader.Shape[] shapes) => shape.Values.Select((v,j) =>
                    InspectRoll.Create(v.Low,shapes.Min(s=>s.Values[j].Low),shapes.Max(s=>s.Values[j].High))).ToArray();
                var current=Ranges([actual]);
                if (group.Rolls.Length>0 && !group.Rolls.SequenceEqual(current.Where(r=>r.Low!=r.High))) continue;
                var family=catalog.Mods.Values.Where(m=>m.Natural && m.Side==match.Side &&
                    m.Family==match.Family && m.Tags.Contains(basis.Tags[0]) && m.Stats.SequenceEqual(match.Stats))
                    .Select(m=>(m.Level,Shape:InspectionReader.Normalize(m.Text)))
                    .Where(x=>x.Shape.Key==actual.Key && x.Shape.Values.Count==actual.Values.Count).ToArray();
                if (family.Length==0) continue;
                groups[i]=group with { Catalog=new(catalog.Version,match,current,
                    Ranges(family.Select(f=>f.Shape).ToArray()),Ranges(family.Where(f=>f.Level<=level).Select(f=>f.Shape).ToArray())) };
            }
            return (catalog,basis);
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or OverflowException or
            FormatException or System.Text.Json.JsonException or ArgumentNullException)
        {
            // A missing or mismatched catalog must not prevent inspection of the original copy.
            return null;
        }
    }
}
