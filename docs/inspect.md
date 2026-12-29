# Inspect

## Try it without the game

Open either sample, copy the full text and choose **Inspect → Paste item**. Unpin a previous inspection first if you want to skip the comparison prompt. Both examples are synthetic copies used for local testing.

- [Quill Rain](inspect-samples/quill-rain.txt) should show **Drop tier T2** and **Rolls 75%** with two modifiers scored. Click the Dexterity bar once to see 25% and again to restore 75%.
- [Rare helmet](inspect-samples/helmet.txt) should show 752 Armour. Expand **Base comparison** for 325 / 374 Armour (86.9%). Expand **Quality** for about 903 at 20% and choose Greater Iron Rune for about 984. Change the grade to Perfect for about 993. The actual item stays at 752.

## Unique drops and rolls

Use **F8** or **Paste item** with an advanced English copy. Expand the first gold line for the drop classification, the reference date and the score calculation. T1, T2 and T3 are drop tiers in the reference table. Boss, League and other sources are categories. None predicts a price or a drop probability. A name and ordinary base must match a single indexed identity. Unmatched variants still get a roll breakdown.

Each explicit variable modifier gets one vote. For example, 100% Dexterity and 50% Arrow Speed on Quill Rain give 75%, regardless of the fixed damage penalty. Multiple variable components of one modifier share its vote equally. Implicits, fixed effects, incomplete ranges and unknown directions contribute no points and add no weight. Read the scored count beside the result to see coverage.

For a modifier marked **Position**, click its bar to choose lower, higher, then return to undecided. Clicking a known direction reverses it and a second click restores it. This preference lasts for the inspected item. It does not edit your saved priority rules.

## Base comparison

Expand **Base comparison** to see how each original stat compares with the strongest base in the same class and defence combination at 0% quality. All required levels in the snapshot participate. Item level and the level needed to equip a base are different. The ranking ignores every affix, socket and quality bonus. A hybrid with 80 Energy Shield against a best of 100 displays 80% for Energy Shield and a separate Armour row. Ties list every winner. Weapons compare average physical hit, attacks per second, critical chance and physical DPS separately.

## Quality and Iron Runes

The target is 20% or the existing quality, whichever is higher. **Now** comes from the copied item. The quality column keeps existing rune effects. The rune column applies the selected grade at the target quality. The change is measured from **Now**. Selecting a grade only changes the preview. It never uses an item or sends input to the game.

Waymark checks the native base plus flat bonuses against the displayed value after local increases and quality. For a verified base it computes each proposed stat from those components. Replacing a recognized Iron Rune removes its percentage before adding the new one. The weapon calculation rounds the physical endpoints separately and multiplies their average by the copied attack speed. Elemental damage is excluded. On armour, each defence uses its own local increases.

The preview models one empty socket or one identifiable Iron Rune replacement. Combined bonuses, unknown socket effects, restricted items and inconsistent totals disable rune estimates. Where ordinary quality scaling still applies, the fallback multiplies the rounded current value by (100 + target quality) / (100 + current quality). Unique mechanics and altered quality effects are excluded. All figures are estimates from the local snapshot.

## Offline inspection sources

Rebuild with `node Crafting/BuildInspectData.mjs` from the repository root. Supply these files in `obj/` with the exact bytes checked by the generator.

- `inspect-drop-tiers.json` from the [Exile UI PoE2 drop table](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/data/global/item%20drop-tiers%202.json) and `inspect-items.ndjson` from the [English item index](https://github.com/Kvan7/Exiled-Exchange-2/blob/a025aebee21c7cda8076186806df482bba791204/renderer/public/data/en/items.ndjson). The join retains 482 identities and excludes ambiguous names and special bases.
- `base_items.json` and `augments.json` from [RePoE 1.0.0.5.3](crafting-sources.json). The index uses 684 released, craftable equipment bases with known level and native stats, excluding special variants, conflicting duplicates and unsupported archetypes. The generator verifies the local stat identifiers for all four grades. See [third-party notices](../THIRD-PARTY-NOTICES.md).

The pack is bundled. Inspect performs no market lookup and cannot verify changes in the live patch.

## Personal modifier priorities

Pin a copy and expand **Priorities**. Pick a modifier and choose the base, the item class or all items. Use **Prefer** for a green marker or **Avoid** for a red one. Each marker includes a word and a tooltip naming the preset and the winning rule. You can also tab through the controls and use the arrow keys and Space.

The most specific rule wins. **Neutral** hides a broader preference on this base or class. **Reset** removes the selected override so the broader choice applies again. **Undo** restores your last rule edit within this preset. These choices never change imported build priorities, crafting targets or trade filters.

For a single variable roll you can enter a signed threshold and choose **At least** or **At most**. Leave it empty to include every roll. A threshold tests the actual value independently of the bar direction. If a more specific rule misses its threshold, the modifier stays unmarked.

Use **+ Preset** to create a blank preset. Select a saved preset to update the current card immediately. Each character has its own presets. Unpinning hides the editor and leaves the marks visible. If a magic item's base cannot be established, the editor offers only class and all-item rules.

## Crafting potential

Use the slot summary below the item to expand the evidence. An open slot tells you which side can accept another modifier. The possible additions list considers one modifier at a time and makes no prediction about which one a currency will choose.

The standard limits follow the [PoE2 crafting reference](https://www.poe2wiki.net/wiki/Crafting). The local rule set uses one prefix and one suffix for magic items, three of each on standard rare equipment and two of each on ordinary rare Ruby, Sapphire and Emerald jewels. [Modifiers that change the limits](https://poe2db.tw/us/Changes_to_Allowed_Modifier_Count) and unverified special bases suppress the estimate. Item classes outside this scope have no inferred slot count.

Advanced copies keep hybrid lines in the same modifier group. Rune bonuses, implicit effects and enchants do not consume those slots. Fractured modifiers count and retain their label. If the copy is missing the prefix or suffix headers, use **Ctrl+Alt+C**. For tablets, an unambiguous local catalog match can establish the side without a header.

- Armour uses the same slot catalogs as Crafting. The catalog generator checks positive spawn weights against base tags. Boot inspections use the active local rules, including a locally applied revision. A missing or ambiguous match suppresses suggestions. The list excludes occupied groups, full sides and tiers above the item level. A stronger tier of the same family is a comparison only.
- Tablets use the local Tablet Analysis pool, including tablet-specific tags, level gates, slot limits and mutually exclusive groups. Four effects are unresolved in the bundled snapshot. The list can be incomplete.
- Other supported equipment and jewels get slot counts only. No pool is inferred from trade stat identifiers.

**Review in Crafting** opens the same English copy in the armour review screen. Confirm the base, any ambiguous modifiers and the destination before accepting. Opening the preview does not accept a craft, change the copied item, create a project or record spending. The rule revision is local and can differ from the live game.
