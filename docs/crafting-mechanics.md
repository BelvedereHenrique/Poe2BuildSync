# Guided Craft · standard boots review

This extends [Milestone 3](crafting-milestone-3.md). It covers exact modifiers on standard boots in the pinned snapshot. No live patch match, probability model, cost ranking, release or exhaustive search is implied.

## Try it without spending

1. Open F10 → Crafting. Create a test project and paste the following synthetic copy.

```text
Item Class: Boots
Rarity: Magic
Swift Sekhema Sandals
--------
Item Level: 82
--------
{ Prefix Modifier (Tier: 2) }
30% increased Movement Speed
```

2. Search for **Greater Essence of the Body**. Select the +100–119 maximum life tier and open Guided Craft. Compare the exact upgrade with a random Regal. The numeric value within the selected tier can still vary.
3. For a simulated result, change the rarity to Rare, replace `Swift Sekhema Sandals` with `Sekhema Sandals` and append the following two lines. Paste and accept. Confirm **No spend**. The project should show completion.

```text
{ Prefix Modifier (Tier: 3) }
+108(100-119) to maximum Life
```

4. Add the Mystic Alloy Spirit suffix. In Guided Craft → Route options allow removal. Inspect the possible losses, then lock a roll in the workbench. All removal options should disappear. Scanning also clears removal consent.
5. Search **Mechanics and limits** for a rune, an omen or a stat. Clear **Only compatible affixes** to inspect unknown special targets.

## Coverage

| Mechanic | Reviewed behavior | Remaining limits |
| --- | --- | --- |
| Upgrade essences | 27 Lesser, regular and Greater variants across life, mana, rarity, chaos and elemental resistances, Enhancement and the Infinite. Exact grants are offered before random upgrades on magic boots. | The granted tier must be in the base and level pool and unblocked. Enhancement grants the defence roll of the base's own type. The Infinite grants an attribute the base can roll: exact on pure bases, either of two with unknown odds on hybrid bases. No extrapolation to inaccessible tiers. |
| Rare essences and alloys | Hysteria, Horror, Expansive, Cyclonic, Mystic and Sovereign. Model one lost modifier, then the specific addition. Crystallisation limits the removal side. | Requires an open side and group before removal. At least two existing rolls and a disposable roll are required by the planner. Perfect essences have no boot target. Mark of the Abyssal Lord remains reference only. |
| Single rolls | Normal, Greater and Perfect Transmutation, Augmentation, Regal, Exalted and Chaos. Coronation, Exaltation, Annulment, Erasure and Whittling variants. | Greater and Perfect alternatives are offered at the current decision. Minimum levels are 44/70 for magic and 35/50 for rare. If a family would vanish, the pool conservatively retains it. No favorable path relies on an exception. Whittling keeps all ties as risks. |
| Several rolls | Normal-base Alchemy, side Alchemy, Greater Exaltation and Greater Annulment omens. | Offers additions only when enough exact targets remain. Replays one favorable sequence and checks unordered deltas. Double removal requires two blockers, at least three rolls, removal consent, multi-roll consent and omens. Magic Alchemy and stacked omens remain unverified. |
| Desecration | Level, slot and group checks, 15 exclusive suffix entries, Rib eligibility, full-item loss warning, Well of Souls and omen notes. | No exact reveal distribution or spending instruction. Revealed and fractured clipboard states still pause. |
| Other mechanics | Searchable corruption entries, 114 socket references including missing effect descriptions, quality, Divine, fracture threshold, special currencies and omens. | Reference only. No spending advice for corruption, sockets, fracturing, sanctification, recombination, Forgemarks, Runemastered bases or unsupported league systems. |

The ordinary search retains its six-step and 256-state bounds. Alternative generators offer representative first decisions and favorable continuations. A missing route means that the search found no reviewed example. The comparison UI counts materials once per step. No retry loop is advised. Matching roll ranges are evidence for an exact stat, never proof of earlier spend.

## Evidence and regeneration

Use [RePoE revision 2e0642b](https://github.com/repoe-fork/poe2/tree/2e0642bd1010e1c8ecfa8a24980883f9e8399da6/data). Place `base_items.json`, `mods.json` and `augments.json` from that revision under `obj/` and run `node Crafting/BuildCatalog.mjs`. The generator checks the input digests before writing either embedded resource. The released-item list includes legacy records. A name in the ledger or reference does not establish live availability.

The grant mappings are manually reviewed against the [essence and alloy table](https://poe2db.tw/us/Essence) and [Hysteria](https://poe2db.tw/us/Essence_of_Hysteria). See also the [currency table](https://poe2db.tw/us/Currency), [minimum modifier level exception](https://poe2db.tw/us/Minimum_Modifier_Level), [desecration and bone limits](https://poe2db.tw/us/Desecrated_Modifiers) and [reveal choices](https://www.poe2wiki.net/wiki/Desecrated_modifier). Omen restrictions use the pinned item descriptions. Recheck mappings, redistribution rights and patch compatibility before publishing.

Run `dotnet test Tests/Crafting.Tests.csproj -c Release` and `dotnet build Poe2BuildSync.csproj -c Release` for regression checks.
