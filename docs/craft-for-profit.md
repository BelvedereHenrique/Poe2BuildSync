# Craft for profit

Waymark compares the item you own with a bounded set of crafting decisions. Sandbox and Advanced share one item on desktop and in the overlay. Older armour projects remain stored separately. It never uses an in-game currency or lists an item.

## Try it locally

1. Open **Crafting → Magic → Rare** to try an essence upgrade or **Improve a rare** for a branching plan. Both examples use illustrative prices and roll weights. Neither contacts trade or spends game currency.
2. Choose **Orbs**, **Essences** or **Omen pairs**. Compare effects beside the icons before selecting a material. Essences show the tier, stat and range. Omen pairs show what the orb will change and the combined cost. Red marks actions that remove a modifier. **Simulate roll** shows additions in green and strikes through losses. **See before** compares the previous item. **Undo** and roll again to create a branch. The ↗ links restore other branches.
3. **Test plan × 1,000** tries the selected start and follows the exact solver's next decision for each random outcome. **Test sequence × 1,000** repeats a manual path plus the selected next currency from the original item. Each trial counts once. A blocked follow-up counts as a miss. A sample can differ from exact odds.
4. Use **Advanced** to change the target, budget, filters, prices or currency costs for the original item. A blank budget has no cap. Change **On hit** from 70 to 20 and recalculate to compare selling with crafting. **Explore roll odds** shows the natural first roll.
5. For your own equipment, choose **Profit** in Inspect, use **Last price check**, scan or paste a Ctrl+Alt+C copy. Import starts a sell-now search and, where supported, a target search. Identical queries can reuse the last five minutes of listings in this session. **Cancel** stops research. **Check market** bypasses the cache.
6. **New item → Resume craft** restores a supported item's saved branches, selected step, target and budget for this character and league. It refreshes asking prices. Manual quotes and comparison filters are session inputs. Virtual spend never enters the armour ledger. Reimporting a real item starts a separate comparison.

## Try the special crafts

The mint check and stripe mark the active card. The bar above the action button names the materials and shows the combined cost. **Remove omen** keeps the underlying currency. For example, remove Sinistral Necromancy to keep the same bone without forcing a prefix.

Start with **Improve a rare** or upgrade a magic item with a Regal Orb or essence. Select a card, then press the action button. Use **Undo** or the history links to compare branches.

- **Forgemark** pairs a material with the modifier it replaces. Mark as many eligible rolls as you want before pressing **Reforge all marked**. The bench generates new same-side rolls and locks them against removal. A fracture prevents further marking. See [Forgemarks](https://poe2db.tw/us/Forgemarks) and [the Reforging Bench](https://poe2crafting.com/guides/poe2-reforging-bench-forgemarks).
- **Desecrate** offers a Jawbone, Rib or Collarbone by equipment type. Choose a bone alone or a Necromancy pair. A full item loses an eligible random modifier first. Pick one of up to three examples at the Well of Souls. Abyssal Echoes can replace the choices once. After revealing, Light with Annulment removes the desecrated roll. See [Desecrated modifiers](https://poe2db.tw/us/Desecrated_Modifiers).
- **Corrupt** shows separate Vaal Orb scenarios. Explore a tag alone, a modifier reroll, an enchantment or an extra socket where applicable. Omen of Corruption excludes the unchanged outcome. You cannot choose the result in PoE2. The virtual item is locked after each preview. Use **Undo** to return to the same card on the last editable step. See [Corrupted items](https://poe2db.tw/us/Corrupted_Items) and [Vaal Orbs and corruption](https://mobalytics.gg/poe-2/guides/vaal-corrupting).

These are interactive previews. The Well samples distinct compatible families and Vaal cards represent possible outcomes. Actual probabilities are unknown. Neither the profit ranking nor repeated trials include these branches. Material costs count toward virtual spend. If a cost is missing, **Advanced → Currency costs in Ex** accepts a manual price. Bench and reveal steps cost no additional material.

Advanced copies of supported rares with identifiable fractured or revealed desecrated affixes keep those restrictions. The market check prices only the starting item in this case. Already corrupted, ambiguous or unrevealed copies, including existing unrevealed marks, cannot start a new simulation. Saved virtual branches can resume with pending marks and Well choices.

## What is priced

The comparison uses the same base type, level range, selected modifiers and relevant states on both searches. The finished search adds a numeric threshold and requires a rare. Uniques use the exact name. Pricing uses the existing trade resolver and shared pacing. Each query fetches at most ten listings. Waymark drops bulk and anonymous offers, mismatched base types, levels and rarities, and offers without a current conversion. It takes one lowest asking price per seller, then the median of up to the requested number of cheapest sellers. Fewer than three distinct usable sellers leaves the value blank. A trade count is not the sample size.

Prices are in Exalted Orbs. Other currencies use the most recent completed exchange hour for the selected league. Currency and omen costs are added together. Missing or zero material values exclude that method. Checking the market replaces manual prices. Recalculation with manual prices is available without a trade request. The filters are sent to trade only when requested. Loading the roll data uses the same public [Craft of Exile PoE2 dataset](https://www.craftofexile.com/json/poe2/main/poec_data.json). The file stays in memory for up to twelve hours and is excluded from distribution.

## How to read the decision

The small T number next to a modifier is its tier. T1 is gold, T2 green and T3 blue. A dash means the copy did not specify a tier. Generated rolls keep their tier across the entire family, even when the item level excludes the strongest tier. The offline examples use a shortened roll pool and original symbols. Real items request the available game artwork.

Let S be the opportunity cost of selling now, H the finished rare value, M the value after a miss and C the actual spend along a branch. Net relative to selling immediately is H − S − C on a hit or M − S − C on a miss. Selling immediately has net zero. The spend cap applies to each path, including any follow-up and omen.

The solver enumerates weighted transitions and uses finite-horizon dynamic programming. For each choice it computes the probability-weighted value of the best continuation in each resulting state. The state includes blocked modifier groups, prefix and suffix counts, rarity, remaining budget and whether the target tier was reached. It merges equivalent roll orders and memoizes continuation values. A multi-roll currency is atomic. The next decision comes after all its draws. The value of stopping after a roll includes money already spent. The initial comparison always includes selling immediately.

The objective is expected net gain. Risk changes the warning colour only. A positive expected gain can coexist with a very high chance of loss. For a fixed policy with hit probability p, the break-even sale price is (S + E[C] − (1 − p) M) / p. Changing H can also change the preferred policy.

Example with one prefix open, a 25% chance of success, 1 Ex spend, a 10 Ex current sale, 70 Ex on success and 2 Ex on failure gives +59 Ex on a hit and −9 Ex on a miss. The average advantage is 8 Ex, with a 75% loss chance.

## Coverage and limits

- Normal, magic and rare standard six-affix equipment can use the downloaded modifier data when the base and copied groups resolve unambiguously. This includes weapons, jewellery and armour. Unique, locked and unsupported items can still be priced when a market identity is available. Special pools, jewels, tablets and classes with other slot rules need dedicated mechanics.
- Full standard rares can enter the sandbox. The simulation includes random Annulment and Chaos, selected grades and omens, then reopens eligible groups after each removal. These actions have no automated resale forecast. Complex values with unknown increments display ranges. A simulated outcome is never used as evidence for a sale.
- Profit currently optimizes one additional positive single-number modifier with a whole-tier minimum. Existing stats are retained. The model covers at most two currency actions and four individual draws. It includes Transmutation, Augmentation, Regal, Exalted, grade variants, basic Alchemy, supported side and double-add omens, and eligible graded essences with an unambiguous single grant. It omits unverified draws and paths that cannot hit. The roll explorer shows the natural first roll, with multi-stat families contributing weight.
- This is an exact enumeration of a limited model, subject to the supplied weights, eligibility rules and two resale assumptions. Community data can differ from the live patch. Trade thresholds can include aggregate stats and other valuable rolls. Unselected stats, extra affixes, sale delays, liquidity and fees are not separately valued. The output is a scenario comparison, not a guaranteed sale or a global optimum across all crafting mechanics.

## Guided crafting design review

The player wants a simpler, more visual guide that helps them craft an item for resale. The test for clarity is whether someone holding an unfamiliar item can tell what to do next, what it could cost them and when to stop. The [crafting glossary](../GLOSSARY.md#crafting-for-profit) distinguishes the value of selling now, expected gain and loss risk.

The current calculator preselects a modifier by a fixed priority before looking at trade. It prices one chosen threshold. Importing the result of a craft starts a fresh comparison and resets the target, cap and prices. These are the two main gaps between a calculator and a guide that follows a real item.

### Agreed direction for the next version

| Decision | Player experience |
| --- | --- |
| Entry | Crafting opens the guide with **Scan item**, **Start from scratch** and **Resume craft**. Keep the calculator in **Advanced**. Hovering an item and pressing the configured Inspect key (default F8), then choosing **Profit**, starts with the inspected item. |
| Market research | Begin automatically after a player brings an item into the guide. Show preliminary results, refine them as evidence arrives and allow cancellation. Recommend a sale target or let the player choose desired modifiers. |
| Budget | Start without a spending cap. Offer an optional limit. Forecast cost and expected gain even when the budget is unlimited. A missing cost remains unknown. |
| Risk | Rank by expected gain. A high loss risk changes the warning colour only. Keep the same actions available, in the same order. No risk presets. |
| Guidance | Follow the same item in the overlay. Show the next action, its purpose and available alternatives. Keep the current goal and remaining budget through rescans. Let the player perform each game action. |
| Spending | After a rescan, show the detected change and prefill the expected materials. Confirm in one action, allow correction and undo, then update the cost and next recommendation. A scan alone cannot prove what was spent. |
| Controls | Provide a visible button for each essential step. Reuse configurable shortcuts where practical. The player can complete the flow without learning a new key. |
| Visual hierarchy | Leave space for the item and currency artwork. Use a short action label, one simple explanation, prominent figures and selectable alternatives. Keep detailed calculations and filters under **Advanced**. Avoid a cramped strip of statistics. |

Show the loss percentage beside the colour. Use green below 25%, yellow from 25% to under 50%, orange from 50% through 75% and red above 75%. Use a neutral marker with **Unknown** if the data cannot support a percentage. A neutral marker never means zero risk.

### Agreed market research behaviour

1. **Find valuable combinations.** Compare the item as it stands with reachable outcomes. Research individual modifiers and combinations. Use listings with similar surrounding rolls to estimate how much a change adds. Account for other valuable modifiers on the listed item.
2. **Widen a sparse search gradually.** Start close to the item. Relax secondary requirements and compare neighbouring tiers while preserving the valuable combination. Show which requirements changed in the details. Profit comparisons can use these broader matches.
3. **Estimate three asking prices.** Offer quick-sale, market and optimistic prices. Use a conservative market price to forecast profit. Listing age is one signal of how hard an item may be to sell. It cannot establish when a sale will happen. Count independent sellers and distinguish available offers from confirmed sales.
4. **Value different outcomes separately.** A Life target can miss and produce valuable Energy Shield. Price that result on its own merits. After an accepted rescan, compare selling the resulting item with continuing toward the original or another destination. Preserve confirmed costs.
5. **Separate market confidence and loss risk.** The strength of pricing evidence is distinct from the chance of losing money on a craft. Strong evidence can support a high-risk forecast. The illustrative confidence percentage used in the interview is not a calibrated probability.
6. **Refine the recommendation.** Start with a clearly labelled preliminary estimate. Continue the research in the background, respect shared trade limits, support cancellation and flag a materially better opportunity without interrupting an action in progress.

For example, the single 9 Divine listing found for Entropy Braid also had more than twice the Accuracy, more Mana and an additional Energy Shield prefix. It is evidence for a stronger item. Using its full price for the player's amulet would inflate the forecast.

### Agreed freshness policy

| Evidence | Reuse rule |
| --- | --- |
| Equipment listings | Reuse a matching search for up to five minutes. Show its observation age. Offer a manual refresh that respects trade limits. |
| Currency and material prices | Use the latest available completed exchange hour for that league. |
| Modifier weights | Refresh after twelve hours. Check the ruleset when the game patch changes. |
| Confirmed personal sales | Retain as personal history. A historical sale alone cannot supply a current quote. |

### Agreed optimisation rules

**Consider every applicable crafting mechanic for every item class and rarity.** An open slot must never reduce the search to Exalted Orbs. A full item must never end the search merely because an addition is impossible. Include destructive methods, compatible combinations, sequences, choices after reveals and ways to recover from failed rolls. Explain irreversible consequences before spending. Unknown mechanics remain visible coverage gaps. See the [coverage review](crafting-profit-coverage.md).

Rank the routes within budget by expected profit. Show the highest return on investment separately when it differs. For example, spending 500 Ex to earn 80 Ex in expected profit leads on total profit, while spending 5 Ex to earn 20 Ex leads on ROI. Show the investment required for each. Compare an optional alternative base separately and include its purchase price.

Reconsider selling after every accepted step. Previous spending belongs in the craft history. It cannot justify spending more on a negative forecast. If selling now has greater expected value than continuing, recommend selling and keep the other choices accessible.

Use Craft of Exile as a primary source of inputs and comparison cases. Use exact calculations where tractable, adaptive search for larger decisions and simulations to check uncertain results. Separate uncertainty in the weights, the search and the market prices. A large number of simulated rolls cannot correct a missing mechanic.

### Agreed behaviour for uncertainty and continuity

- Keep promising paths with incomplete prices or probabilities among the alternatives. Explain what is missing. Never present an invented rate, zero risk or a guaranteed return.
- Save each ongoing craft automatically. Resume should restore the item, plan and confirmed spend, refresh market estimates and flag material changes. An ambiguous rescan needs confirmation before changing the tracked item.
- After each confirmed real step, recompute the recommendation. When the best destination changes, explain why in one line and keep the previous direction available.
- Give the player a visual sandbox with a virtual item, individual currency actions, before and after comparisons, undo, branching, and complete strategy trials. Keep simulated spend and results separate from the real craft.

The local prototype implements persistent virtual branches, fixed-sequence trials and adaptive trials within the current forecast horizon. Automatic linking of real rescans with spending across all item classes remains open.

## Further implementation

1. Turn the [coverage review](crafting-profit-coverage.md) into a tested matrix by class, rarity, item state, currency and compatible omens. Keep a reason for every unsupported operation. Compare independent test vectors with the [PoE2 crafting reference](https://beta.craftofexile.com/?game=poe2) and actual item copies.
2. Extend the native calculator to a reversible simulation bench. Include a history of actions and outcomes, item edits, seeded trials and saved alternatives. Reuse verified armour transitions for removals, replacement, fractures, forgemarks and Well of Souls choices before extending them to other classes.
3. Generate market targets from observed comparable affix combinations. Price distinct terminal outcomes with conservative estimates, minimum seller coverage and uncertainty bands. Separate market uncertainty from roll randomness. Preserve explicit limits on market traffic.
4. Extend the policy to multi-target and deeper paths with state equivalence, budget-aware dominance pruning and admissible value bounds. Use exact smaller cases as an oracle for sampled search on larger cases. Show a search bound or simulation uncertainty whenever exhaustive evaluation is impractical. Compare predicted values with voluntarily recorded sales.
