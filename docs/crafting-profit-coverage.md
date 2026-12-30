# Craft for profit · mechanics coverage

**Design requirement** — For each item and each subsequent outcome, consider every applicable crafting mechanic and legal combination. Include destructive choices. Selling now competes with continuing at every step. This applies to every item class and rarity, including cases with very few legal choices.

This review describes gaps in the first local profit calculator at `d7cc2a3`. It is a starting point for the [guided design](craft-for-profit.md#guided-crafting-design-review). The list of examples below is open-ended. A future patch can introduce more actions.

## Why the current advice is narrow

- [ProfitCatalog](../Crafting/ProfitCatalog.cs) admits standard six-affix items with identifiable groups. Full rares can enter the [sandbox](../Crafting/ForgeRules.cs) for removal and replacement. The profit forecast still needs an open slot and one positive single-number modifier selected before checking prices.
- [ProfitPlanner](../Crafting/ProfitPlanner.cs) starts from a subset of the boots action list. It drops removals, reveals and most granted modifiers before valuation. It can choose one follow-up to rare, with no follow-up after Alchemy. Every outcome that fails the selected target shares a single resale assumption.
- [BootMechanics](../Crafting/BootMechanics.cs), [CraftOdds](../Crafting/CraftOdds.cs) and [OddsModel](../Crafting/OddsModel.cs) cover additional operations for armour. Their existing objective is meeting exact affix targets. A route that fails that objective may leave a valuable item for sale.
- [Mechanics.json](../Crafting/Mechanics.json) contains 1,253 inventory entries in the bundled 1.0.0.5.3 snapshot. Many are unrelated to crafting. Counting currency names or finding an icon cannot establish a supported crafting transition.

## Coverage by operation

| Operation to check at each state | Profit today | What the next model must account for |
| --- | --- | --- |
| Transmutation, Augmentation, Regal, Exalted, Alchemy and grades | Partial | Item level, current rarity, side capacity, excluded groups, multi-roll order and later actions |
| Removal and replacement, including Annulment, Chaos and Whittling | Annulment and Chaos in simulation only | Price lost affixes and recovery. Verify Whittling, ties and protected properties. |
| Essences and alloys | Some single-result magic upgrades | All applicable grades, special grants, multi-result grants and effects that replace an existing affix |
| Omens and other modifiers of a craft | Some sided or double additions | Every compatible combination, conflicts, consumption conditions, altered probabilities and total cost |
| Desecration, Well of Souls and reveal choices | Excluded | Item-specific bones, omens, existing special modifiers, reveal sets, choosing among the actual offers and reroll options |
| Fracturing, forgemarks and other persistent item changes | Excluded | Which properties change or become fixed, legal actions afterward and the resale value of each changed state |
| Rerolling values, quality, catalysts and other enhancements | Excluded | Current rolls, new ranges, affected stats, thresholds valued by buyers and subsequent eligibility |
| Sockets, runes, soul cores and other augments | Excluded | Allowed slots, existing contents, cost of changes and the resulting item properties |
| Corruption, sanctification, chance outcomes and transformations | Excluded | Destruction, restricted future choices, conversions to other item states and outcomes that still have resale value |
| Recombination, crafting stations and other multi-input actions | Excluded | Eligibility and opportunity cost of every input, preservation, failure and resulting bases |
| Class-specific, unique and league mechanics | Pricing only on some items | Separate applicability for jewels, tablets, waystones, flasks, charms, uniques and every other item family |
| Stop, sell, resume, change the target or obtain a different base | Limited comparison with selling | Reprice the actual outcome, compare optional purchases after acquisition costs and keep confirmed spending separate |

For each supported game version, reconcile operations against item data, currency descriptions, station choices and the crafting reference. Track the result separately for each item class, rarity, item state, method and compatible modifier. Distinguish an ineligible action with a known reason, an unresolved rule, a missing price, a supported transition and a branch the search has yet to evaluate. An unclassified operation is a gap to investigate.

## What Craft of Exile supplies

- The [PoE2 data used by Waymark](https://www.craftofexile.com/json/poe2/main/poec_data.json) includes base items, modifier groups, tiers, weights and essence mappings. Check the source revision before combining it with bundled rules.
- The [weighting methodology](https://www.craftofexile.com/weightings?game=poe2) describes community estimates derived from recombinations or sampled listings. A precisely calculated result inherits uncertainty from the input weights.
- The [calculator guide](https://beta.craftofexile.com/calculator-usage) notes that some crafting methods lack handlers. The [simulator guide](https://beta.craftofexile.com/simulator-usage) describes evaluating a strategy with configured steps and conditions. Use supported cases to cross-check transitions and distributions.

Waymark still needs to discover the candidate strategies, price each materially different outcome, decide when to stop and compare the alternatives in the player's league. Sampling an omitted transition zero times gives no information about its value.

Two checks on the local reference snapshot illustrate why the import needs its own tests.

- **Ornate Knife, level 80.** The data contains eight natural prefix families. The current profit target picker accepts only three. Four flat damage ranges and the hybrid physical damage and Accuracy modifier contribute weight but cannot become goals. Preserve their multiple values together and test their resale effects.
- **Greater Essence of Sorcery on a Wand.** The cached mapping for base 18 references modifier 5079, which lacks a corresponding tier list. Modifier 7095 has tiers but says “more” rather than “increased”. Flag the mismatch for verification. A similar name is insufficient evidence to substitute a modifier or drop the essence from coverage.

## Acceptance examples for implementation

1. **Entropy Braid, level 81 Azure Amulet.** Use the [advanced item copy](../Tests/ItemSnapshotTests.cs) and record the data revision. The local snapshot has ten remaining ordinary prefix families with combined weight 53,200. A regular Exalted roll has weight 1,000 for +140–159 Life, 1,000 for +80–89 Energy Shield and 400 for +47–50 Spirit. These weights are reference examples. Price each outcome independently. A missed Life target may beat a Life hit. Compare legal alternatives including the appropriate desecration paths. No sale value follows from the weights alone.
2. **Full rare.** Six occupied affixes eliminate a simple addition. Verify removal, replacement, reroll and other eligible operations before comparing with selling. Include a test where a replacement wins after all lost value and costs.
3. **Normal base.** Compare longer sequences such as Transmutation → Augmentation → Regal and Alchemy → Exalted where permitted. Do not truncate a viable route at two actions.
4. **Changed destination.** After a surprising roll, compare the new sale offer with continuing or changing the goal. The forecast starts from the new item. Earlier costs remain in the history.
5. **Damage and failure.** Use a case with costly affix loss or destruction. Conserve total outcome probability and charge the consumed materials even when the item is lost. Warn about irreversible outcomes without suppressing a profitable choice.
6. **Missing evidence.** Withhold one material price, one rule and one outcome valuation in separate fixtures. None should become a free input, an impossible action or evidence that selling is globally optimal.
7. **Independent checks.** Compare small cases with exhaustive enumeration and known reference examples. Check larger policies with independently seeded simulations, report uncertainty, and test that a cheaper unglamorous action can outrank a high-value rare outcome. Include at least one winning case for each applicable family with controlled prices.
8. **Version change.** A new currency, changed pool or incompatible rule must surface in the coverage review. Mark affected advice as incomplete until the discrepancy is resolved.
