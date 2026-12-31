namespace Poe2BuildSync.Crafting;

// Vaal cards preview individual results. The optimizer always evaluates the whole orb.
internal enum ForgeProcess
{
    Standard, Mark, Reforge, Desecrate, Reveal, Echoes, Light,
    CorruptOnly, Socket, Enchant, Reroll, Vaal, Fracture
}

internal sealed record WellState(string Side,int Floor,bool Rerolled=false);

internal sealed record ForgeEquipment(int Level,string[] Marks,string Bone,bool Socket,SaleFamily[] Abyss,SaleFamily[] Enchants)
{
    internal static ForgeEquipment? For(string group,string type,bool martial,int level,SaleFamily[] abyss,SaleFamily[] enchants)
    {
        string[] hides=["Scarlet Hide","Incurable Hide","Undying Hide"];
        if (group is "6" or "7" || type=="Quiver")
            return new(level,["Crimson Iron","Sanguine Iron","Sovereign Iron"],"Jawbone",
                martial && type is not ("Quiver" or "Sceptre"),abyss,enchants);
        if (group is "2" or "3" or "4" or "5" or "8")
            return new(level,hides,"Rib",true,abyss,enchants);
        if (group=="1" && type is "Belt" or "Ring" or "Amulet")
            return new(level,type=="Belt" ? hides : ["Vermilion Gold","Auric Gold","Eternal Gold"],
                "Collarbone",false,abyss,enchants);
        return null;
    }

    internal IEnumerable<(string Name,int Floor)> Grades(bool mark)
    {
        if (Level<=OddsModel.ForgeLevel) yield return (mark ? Marks[0] : "Gnawed "+Bone,0);
        if (!mark || Level>=35) yield return mark ? (Marks[1],35) : ("Preserved "+Bone,0);
        if (Level>=(mark ? 50 : 40)) yield return mark ? (Marks[2],50) : ("Ancient "+Bone,40);
    }
}

internal sealed partial class ForgeRules
{
    private const string Left="Omen of Sinistral Necromancy",Right="Omen of Dextral Necromancy";
    private const string Light="Omen of Light",Echoes="Omen of Abyssal Echoes",Corruption="Omen of Corruption";

    private IEnumerable<string> SpecialMaterials()
    {
        if (equipment==null) return [];
        return equipment.Grades(true).Concat(equipment.Grades(false)).Select(x=>x.Name)
            .Concat([Left,Right,Echoes,Light,"Vaal Orb",Corruption,"Fracturing Orb"]);
    }

    private IEnumerable<CraftMethod> SpecialChoices(ForgeItem item)
    {
        if (equipment==null || item.Corruption!=null) yield break;
        if (item.Well is {} well)
        {
            foreach (var offer in item.Offers)
                yield return new CraftMethod("Well of Souls","Rare","Rare",well.Side)
                    {Process=ForgeProcess.Reveal,Hint=offer.Text,MarkedId=offer.Id};
            if (!well.Rerolled) yield return new CraftMethod(Echoes,"Rare","Rare"){Process=ForgeProcess.Echoes};
            yield break;
        }

        if (item.Rarity=="Rare")
        {
            int marked=item.Mods.Count(x=>x.MarkFloor!=null);
            if (marked>0)
                yield return new CraftMethod("Reforging Bench","Rare","Rare")
                    {Process=ForgeProcess.Reforge,Hint=$"Reforge {marked} marked "+(marked==1 ? "modifier" : "modifiers")};
            if (!item.Mods.Any(x=>x.Fractured))
                foreach (var (name,floor) in equipment.Grades(true))
                    foreach (var mod in item.Mods.Where(x=>!x.Desecrated && x.MarkFloor==null))
                        yield return new CraftMethod(name,"Rare","Rare",mod.Prefix ? "prefix" : "suffix",Floor:floor)
                            {Process=ForgeProcess.Mark,Mark=mod.Text,MarkedId=mod.Id};
            if (marked>0) yield break;
            if (item.Mods.Length>=4 && !item.Mods.Any(x=>x.Fractured) && item.Mods.Any(x=>!x.Desecrated))
                yield return new CraftMethod("Fracturing Orb","Rare","Rare"){Process=ForgeProcess.Fracture};

            if (item.Mods.Any(x=>x.Desecrated))
                yield return BootActions.Annul with {Process=ForgeProcess.Light,Omen=Light};
            else
            {
                bool full=item.Mods.Length==6;
                bool HasRoom(bool prefix)=>item.Count(prefix)<3 || item.Mods.Any(x=>!x.Fractured && x.Prefix==prefix);
                bool prefix=HasRoom(true),suffix=HasRoom(false);
                if (prefix || suffix)
                    foreach (var (name,floor) in equipment.Grades(false))
                    {
                        var bone=new CraftMethod(name,"Rare","Rare",Floor:floor,Removes:full){Process=ForgeProcess.Desecrate};
                        yield return bone;
                        if (prefix) yield return bone with {Side="prefix",Omen=Left,Removes=item.Count(true)==3};
                        if (suffix) yield return bone with {Side="suffix",Omen=Right,Removes=item.Count(false)==3};
                    }
            }
        }

        var vaal=new CraftMethod("Vaal Orb",item.Rarity,item.Rarity);
        yield return vaal with {Process=ForgeProcess.Vaal};
        yield return vaal with {Process=ForgeProcess.Vaal,Omen=Corruption};
        yield return vaal with {Process=ForgeProcess.CorruptOnly,Hint="No stat change"};
        foreach (var use in new[]{vaal,vaal with {Omen=Corruption}})
        {
            if (equipment.Socket) yield return use with {Process=ForgeProcess.Socket,Hint="+1 socket"};
            if (equipment.Enchants.Length>0) yield return use with {Process=ForgeProcess.Enchant,Hint="Random Vaal enchantment"};
            if (item.Mods.Any(x=>!x.Fractured))
                yield return use with {Process=ForgeProcess.Reroll,Hint="Reroll up to three modifiers",Removes=true};
        }
    }

    // Craft of Exile 1.0.1.1 uses four equiprobable equipment entries.
    // The omen removes only the explicit no-change entry. An inapplicable
    // socket or reroll still consumes the orb.
    private ForgeProcess[] VaalTable(ForgeItem item,CraftMethod m)
    {
        var rolls=new List<ForgeProcess>();
        if (m.Omen==null) rolls.Add(ForgeProcess.CorruptOnly);
        rolls.Add(item.Mods.Any(x=>!x.Fractured) ? ForgeProcess.Reroll : ForgeProcess.CorruptOnly);
        rolls.Add(equipment!.Enchants.Length>0 ? ForgeProcess.Enchant : ForgeProcess.CorruptOnly);
        rolls.Add(equipment.Socket ? ForgeProcess.Socket : ForgeProcess.CorruptOnly);
        return rolls.ToArray();
    }

    private ForgeItem Lock(ForgeItem item,ForgeMod mod) => item with
    {
        Mods=item.Mods.Select(x=>x!=mod ? x : x with
            {Fractured=true,LockedOriginal=initial.Mods.Any(m=>ReferenceEquals(m,x))}).ToArray()
    };

    private ForgeItem? ApplySpecial(ForgeItem item,CraftMethod m,Random rng)
    {
        switch (m.Process)
        {
            case ForgeProcess.Fracture:
                var eligible=item.Mods.Where(x=>!x.Desecrated).ToArray();
                return Lock(item,eligible[rng.Next(eligible.Length)]);
            case ForgeProcess.Mark:
                return item with {Mods=item.Mods.Select(x=>x.Id==m.MarkedId ? x with {MarkFloor=m.Floor} : x).ToArray()};
            case ForgeProcess.Reforge:
                var forged=item with {Mods=item.Mods.Where(x=>x.MarkFloor==null).ToArray()};
                foreach (var mark in item.Mods.Where(x=>x.MarkFloor!=null))
                {
                    var action=BootActions.Exalt with {Side=mark.Prefix ? "prefix" : "suffix",Floor=mark.MarkFloor!.Value};
                    if (Draw(forged,action,rng) is not {} rolled) return null;
                    forged=forged with {Mods=[..forged.Mods,rolled with {Fractured=true}]};
                }
                return forged;
            case ForgeProcess.Desecrate:
                if (m.Removes)
                {
                    var victims=Victims(item,m);
                    var lost=victims[rng.Next(victims.Length)];
                    item=item with {Mods=item.Mods.Where(x=>x!=lost).ToArray()};
                }
                var sides=new[]{"prefix","suffix"}.Where(s=>(m.Side==null || s==m.Side) &&
                    item.Count(s=="prefix")<3 && WellPool(item,s).Any()).ToArray();
                return sides.Length==0 ? null : Offer(item,new(sides[rng.Next(sides.Length)],m.Floor),rng);
            case ForgeProcess.Echoes:
                return Offer(item,item.Well! with {Rerolled=true},rng);
            case ForgeProcess.Reveal:
                var chosen=item.Offers.Single(x=>x.Id==m.MarkedId);
                return item with {Well=null,Offers=[],Mods=[..item.Mods,chosen]};
            case ForgeProcess.Light:
                return item with {Mods=item.Mods.Where(x=>!x.Desecrated).ToArray()};
            case ForgeProcess.Vaal:
                var table=VaalTable(item,m);
                var result=table[rng.Next(table.Length)];
                return ApplySpecial(item,m with {Process=result,Hint=result==ForgeProcess.Socket ? "+1 socket" : "No stat change"},rng);
            case ForgeProcess.CorruptOnly:
            case ForgeProcess.Socket:
                return item with {Corruption=m.Hint};
            case ForgeProcess.Enchant:
                var enchants=equipment!.Enchants;
                var family=enchants[rng.Next(enchants.Length)];
                var row=family.Tiers[rng.Next(family.Tiers.Length)];
                return item with {Corruption=Render(family,row,rng,out _)};
            case ForgeProcess.Reroll:
                var unlocked=Victims(item,m);
                rng.Shuffle(unlocked.AsSpan());
                int count=Math.Min(unlocked.Length,rng.Next(1,4));
                var changed=item with {Mods=item.Mods.Except(unlocked.Take(count)).ToArray()};
                for (int i=0;i<count;i++)
                {
                    if (Draw(changed,m,rng) is not {} replacement) return null;
                    changed=changed with {Mods=[..changed.Mods,replacement]};
                }
                return changed with {Corruption=count==1 ? "Rerolled 1 modifier" : $"Rerolled {count} modifiers"};
            default: return null;
        }
    }

    private IEnumerable<SaleFamily> WellPool(ForgeItem item,string side)
    {
        var method=BootActions.Exalt with {Side=side};
        return Available(item,method).Concat(Available(item,method,equipment!.Abyss));
    }

    // Craft of Exile PoE2 emulator (1.0.1.1), DESECRATION_MOD_SPAWN_RATE.
    // Number of exclusive offers among three, followed by weighted natural
    // offers. Taking a family removes every tier of that family from this draw.
    internal static readonly double[] WellMix=[.8464,.1472,.0064];
    private (SaleFamily Family,SaleTier[] Rows,int Weight)[] WellFamilies(ForgeItem item,WellState well,bool exclusive)
    {
        var method=BootActions.Exalt with {Side=well.Side};
        return Available(item,method,exclusive ? equipment!.Abyss : families).Select(f=>
        {
            var rows=ProfitPlanner.Tiers(f,well.Floor).ToArray();
            return (f,rows,rows.Sum(t=>t.Weight));
        }).ToArray();
    }

    private ForgeItem? Offer(ForgeItem item,WellState well,Random rng)
    {
        var p=rng.NextDouble();
        int special=p<WellMix[0] ? 1 : p<WellMix[0]+WellMix[1] ? 2 : 3;
        var offers=new List<ForgeMod>();
        foreach (bool exclusive in new[]{true,false})
        {
            var pool=WellFamilies(item,well,exclusive).ToList();
            while (pool.Count>0 && offers.Count<(exclusive ? special : 3))
            {
                var pick=rng.NextInt64(pool.Sum(x=>(long)x.Weight));
                var option=pool.First(x=>(pick-=x.Weight)<0);
                pool.Remove(option);
                var tier=rng.Next(option.Weight);
                var row=option.Rows.First(t=>(tier-=t.Weight)<0);
                offers.Add(RollMod(option.Family,row,rng) with {Desecrated=true});
            }
        }
        return offers.Count==0 ? null : item with {Well=well,Offers=offers.ToArray()};
    }
}
