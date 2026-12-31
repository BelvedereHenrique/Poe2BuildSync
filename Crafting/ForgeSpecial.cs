namespace Poe2BuildSync.Crafting;

// These are interactive branches. In particular a Vaal outcome is a scenario,
// never a recipe or a distribution for ProfitPlanner to optimise.
internal enum ForgeProcess
{
    Standard, Mark, Reforge, Desecrate, Reveal, Echoes, Light,
    CorruptOnly, Socket, Enchant, Reroll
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
            .Concat([Left,Right,Echoes,Light,"Vaal Orb",Corruption]);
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

            if (item.Mods.Any(x=>x.Desecrated))
                yield return BootActions.Annul with {Process=ForgeProcess.Light,Omen=Light};
            else
            {
                bool full=item.Mods.Length==6;
                bool HasRoom(bool prefix)=>full ? item.Mods.Any(x=>!x.Fractured && x.Prefix==prefix) : item.Count(prefix)<3;
                bool prefix=HasRoom(true),suffix=HasRoom(false);
                if (prefix || suffix)
                    foreach (var (name,floor) in equipment.Grades(false))
                    {
                        var bone=new CraftMethod(name,"Rare","Rare",Floor:floor,Removes:full){Process=ForgeProcess.Desecrate};
                        yield return bone;
                        if (prefix) yield return bone with {Side="prefix",Omen=Left};
                        if (suffix) yield return bone with {Side="suffix",Omen=Right};
                    }
            }
        }

        var vaal=new CraftMethod("Vaal Orb",item.Rarity,item.Rarity);
        yield return vaal with {Process=ForgeProcess.CorruptOnly,Hint="No stat change"};
        foreach (var use in new[]{vaal,vaal with {Omen=Corruption}})
        {
            if (equipment.Socket) yield return use with {Process=ForgeProcess.Socket,Hint="+1 socket"};
            if (equipment.Enchants.Length>0) yield return use with {Process=ForgeProcess.Enchant,Hint="Random Vaal enchantment"};
            if (item.Mods.Length>=2 && item.Mods.Any(x=>!x.Fractured))
                yield return use with {Process=ForgeProcess.Reroll,Hint="Reroll up to half the modifiers",Removes=true};
        }
    }

    private ForgeItem? ApplySpecial(ForgeItem item,CraftMethod m,Random rng)
    {
        switch (m.Process)
        {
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
                int count=rng.Next(1,1+Math.Min(unlocked.Length,item.Mods.Length/2));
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

    // Sample distinct options from compatible families for illustration. The
    // real distribution of Well choices is unknown, even with natural weights.
    private ForgeItem? Offer(ForgeItem item,WellState well,Random rng)
    {
        var options=WellPool(item,well.Side).ToArray();
        rng.Shuffle(options.AsSpan());
        var offers=options.DistinctBy(x=>x.Text).Take(3).Select(f=>
        {
            var rows=ProfitPlanner.Tiers(f,well.Floor).ToArray();
            return RollMod(f,rows[rng.Next(rows.Length)],rng) with {Desecrated=true};
        }).ToArray();
        return offers.Length==0 ? null : item with {Well=well,Offers=offers};
    }
}
