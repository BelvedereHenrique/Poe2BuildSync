# Inspect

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
