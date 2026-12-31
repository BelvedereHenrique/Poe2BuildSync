# Craft for profit

Waymark compares the item you own with a bounded set of crafting decisions. Sandbox and Advanced share one item on desktop and in the overlay. Older armour projects remain stored separately. It never uses an in-game currency or lists an item.

## Try it locally

1. Open **Crafting → Magic → Rare** to try an essence upgrade or **Improve a rare** for a branching plan. Both examples use illustrative prices and roll weights. Neither contacts trade or spends game currency.
2. The guide suggests a first step or explains why to stop. **Preview step** takes you to the starred card. Switching tabs clears your preview and leaves the recommendation in place. Choose **Orbs**, **Essences** or **Omen pairs**. Compare effects beside the icons before selecting a material. Essences show the tier, stat and range. Omen pairs show what the orb will change and the combined cost. Red marks actions that remove a modifier. **Simulate roll** shows additions in green and strikes through losses. **See before** compares the previous item. **Undo** and roll again to create a branch. The ↗ links restore other branches.
3. **Test plan × 1,000** tries the selected start and follows the optimizer’s next decision after each random outcome. **Test sequence × 1,000** repeats a manual path plus the selected next currency from the original item. Each trial counts once. A blocked follow-up counts as a miss. Sampling and grouping similar rolls can make the trial rate differ from the forecast.
4. Use **Advanced** to change the target, budget, filters, prices or currency costs for the original item. A blank budget has no cap. Change **Edit estimated prices → If successful** from 70 to 20 and recalculate to compare selling with crafting. **Explore roll odds** shows the natural first roll.
5. For your own equipment, choose **Profit** in Inspect, use **Last price check**, scan or paste a Ctrl+Alt+C copy. Import starts a sell-now search and, where supported, a target search. Identical queries can reuse the last five minutes of listings in this session. **Cancel** stops research. **Check market** bypasses the cache. Tick important rolls directly on the original item and press **Check market** to require them for both prices. With no rolls checked, the estimate can include items with much weaker modifiers. The checkboxes affect market comparisons and leave in-game modifiers unlocked.
6. **New item → Resume craft** restores a supported item's saved branches, selected step, target and budget for this character and league. It refreshes asking prices. Manual quotes and comparison filters are session inputs. Virtual spend never enters the armour ledger. Reimporting a real item starts a separate comparison.

When you open **Inspect → Profit**, Waymark opens the sandbox automatically for supported items. A [crafted modifier](https://poe2db.tw/us/Crafted_Modifiers) with a known side and a single matching group occupies its prefix or suffix slot. A fractured roll stays locked. If the sandbox cannot model the item, **Price comparison only** explains why. Use **Resume** beside the last saved item's name to reopen that sandbox, or **New item → Resume craft** to choose a different one. In Advanced, press **Back to guide** to return to the currency cards.

## Choose a route

Open **Crafting → Compare risk** for an offline example with a 50 Ex sell price and 2 Ex budget. The two tabs show the recommended first step for each route. Switch freely without fetching new listings or changing the mint preview. **Preview step** selects the suggested currency. Choosing a specific target pins it for both routes. Turn automatic selection back on in **Advanced** to compare targets.

- **Conservative** picks the highest average gain among the evaluated plans within your loss-risk limit. Selling wins a tie. The loss percentage measures the chance of finishing below the current item’s value after spending. Change **Advanced → Max chance of losing money** and press **Recalculate**. The default is 50%. Choose 100% to rank solely on average gain. The limit filters the forecast for each starting action. It cannot guarantee that a given roll will be safe.
- **Gamble** prioritizes profitable target hits. For each outcome that reaches the target, take the gain above selling after paying for the whole path, count negative gains as zero for ranking only, then weight by probability. A 10% chance at a gain of 100 Ex contributes 10 Ex to the score. A 50% chance at a gain of 15 Ex contributes 7.5 Ex. The average and loss risk still include every miss and every cost.

The gamble calculation includes earlier purchases along each possible continuation when checking whether a hit pays for itself. Ties favour the greater probability-weighted value of target hits and then average gain. If no hit can make a profit, Waymark can still show the best attainable affix for the budget with an explicit warning. If there is no priced path to the target, check your material costs, paid steps and budget.

**Simulated rolls** trigger a new comparison from the exact virtual item with the remaining steps and budget. Undo and branch changes do the same. Existing prices are reused. The estimated exit after an unpriced miss uses **On miss**. A priced hit uses the highest applicable target value, with the lost-modifier assumption if required. Separate prices never stack. A pending reveal or reforge can still finish for free. Starting item prices and advanced settings remain available.

**In-game upgrades** require a fresh copy. Copy with Ctrl+Alt+C, then use **Paste upgrade**, or bring the upgraded item back through Inspect. Check the change and correct **Spent (Ex)** before choosing **Update and recheck**. Waymark starts from the new item with a fresh market check, carries the route and remaining budget forward, and keeps the previous draft. An already acquired or blocked target gives way to new opportunities. **Separate item** starts independently. A matching base and level alone cannot establish item identity.

## Try the special crafts

The mint check and stripe mark the active card. Click the card again to clear it. Only a simulated roll, a change to the item or a recalculation changes the recommended step. The bar above the action button names the materials and shows the combined cost. **Remove omen** keeps the underlying currency. For example, remove Sinistral Necromancy to keep the same bone without forcing a prefix.

Start with **Improve a rare** or upgrade a magic item with a Regal Orb or essence. Select a card, then press the action button. Use **Undo** or the history links to compare branches.

- **Forgemark** pairs a material with the modifier it replaces. Mark as many eligible rolls as you want before pressing **Reforge all marked**. The bench generates new same-side rolls and locks them against removal. A fracture prevents further marking. See [Forgemarks](https://poe2db.tw/us/Forgemarks) and [the Reforging Bench](https://poe2crafting.com/guides/poe2-reforging-bench-forgemarks).
- **Desecrate** offers a Jawbone, Rib or Collarbone by equipment type. Choose a bone alone or a Necromancy pair. A full item loses an eligible random modifier first. Pick one of up to three examples at the Well of Souls. Abyssal Echoes can replace the choices once. After revealing, Light with Annulment removes the desecrated roll. See [Desecrated modifiers](https://poe2db.tw/us/Desecrated_Modifiers).
- **Corrupt** lets you try a random Vaal Orb or preview a specific result. The estimate and the 1,000 trials always use the full distribution for the chosen orb and omen. Forcing a socket in the preview does not guarantee one. Corruption ends the branch. **Undo** takes you back.

A simulation can run with a missing currency cost. Enter that price in **Advanced → Currency costs in Ex** to include the path in the ranking. The bench and accepting a Well offer cost no extra currency. Full rares, fractured rares and revealed desecrated rares with identifiable groups can start a comparison. Already corrupted, ambiguous or unrevealed copies, including existing unrevealed marks, cannot start a new simulation. Saved virtual branches can resume with pending marks and Well choices.

### Outcome tables

The [Craft of Exile PoE2 emulator](https://beta.craftofexile.com/?game=poe2) supplies the model for the [1.0.1.1 special outcome tables](https://beta.craftofexile.com/packages/files/package_poe2.js?v=1798637750). The simulator and optimizer use the same tables.

- The Well requests one, two or three exclusive offers with probabilities 84.64%, 14.72% and 0.64%. Remaining spaces use natural rolls. The calculation weights families without replacement and checks the requested tier. The simulator shows the actual sampled options. When the target is missing, the model uses a representative alternative and compares the cost of Echoes.
- A Vaal Orb draws one of four equipment entries with equal weight. The entries are unchanged, reroll, enchantment and socket. Omen of Corruption removes the explicit unchanged entry. An inapplicable outcome can still leave the stats unchanged. The reroll draws a count from one to three and respects fractures.
- **Advanced → Special outcomes and search depth** accepts a resale value for each corruption result. Enter the expected sale price of the whole item, in Ex. Leaving an entry blank uses the ordinary hit or miss estimate. A hit that sacrificed a checked comparison modifier uses **Lost modifier**, defaulting to **On miss**. These prices are assumptions. Craft of Exile supplies roll information only.

## Compare targets

Open **Improve a rare → Compare 3 upgrades** to try the controls offline. The teaching example uses three independent price scenarios. On a real item the guide estimates one crafting policy across the priced outcomes. **Compare upgrades** shows how each upgrade performs on its own. Choosing a row focuses both routes on that modifier. **Advanced → Let Waymark choose** restores automatic comparison. After a single-target search, press **Check market** to gather other prices.

### Automatic market check

1. Waymark starts with the current item. On rares it keeps the existing perfect rolls and skill-level filters and fills up to two checked slots with T1 or T2 numeric rolls. You can change those checkboxes. Every comparison uses the same base, level range and required rolls. Fewer than three distinct usable sellers leaves the current price unknown.
2. On rares, matching tiers with three independent sellers in the original sample can supply additional prices. Waymark then searches for the strongest available tier of every remaining supported modifier, including on normal and magic bases that can become rare. Each query accepts any one of its candidate rolls. The search spreads the candidates over three groups when possible, using more groups for large pools to keep each group at twelve modifiers or fewer. It uses shared trade pacing and supports cancellation. Each candidate must independently pass the seller and roll checks. A listing returned for one modifier cannot price a different roll below its threshold.
3. **Advanced → Market search options → Also check lower tiers** tries the next tier down for unpriced modifiers where possible, using up to two additional groups. Each group sees at most ten listings. A common cheap modifier can crowd out other results. The guide reports how many distinct modifiers received usable prices. Unpriced ones have unknown upside.
4. Supported targets have a single positive integer range, a matching trade filter and an available modifier group. Some modifiers affect multiple defences with one number. Hybrids with separate numeric ranges, decimal rolls and reduced or less modifiers lack independent target prices. They still affect the roll pool.
5. The automatic calculation credits the highest applicable whole-item quote when several upgrades land. It never adds their prices together. At the Well it accounts for competing offers and values taking one. A roll with no matching quote uses the editable miss estimate, initially zero. Losing required rolls uses the lost-roll estimate or the miss estimate. This can undervalue items with useful unpriced modifiers. Check **Advanced** before spending.
6. Each route compares crafting costs with selling now. Manual targets use a dedicated search, and editing sale prices replaces the automatic comparison with a single scenario. The guide estimates profit within the available quotes, supported mechanics and step limit.

## What is priced

The comparison uses the same base type, level range, selected modifiers and relevant states on all searches. Each finished search adds a numeric threshold and requires a rare. Uniques use the exact name. Pricing uses the existing trade resolver and shared pacing. Each query fetches at most ten listings. Waymark drops bulk and anonymous offers, mismatched base types, levels and rarities, and offers without a current conversion. Finished items need a verifiable target roll. A stronger-item filter excludes unrelated top-tier rolls and comparable single-number stats at least 50% higher than the original. This heuristic can miss differences in value.

Waymark keeps each seller’s lowest ask, then takes the requested number of cheapest sellers. Fewer than three distinct usable sellers leaves the value blank. **Sell now** uses the median. **On hit** uses the lower middle ask, so two middle offers of 20 and 22 Ex give a 20 Ex forecast. Quick and optimistic prices use the lower and upper quartile observations rounded outward. Median listing age uses available timestamps. Asking prices and age do not establish sale prices or time to sell.

Prices are in Exalted Orbs. Other currencies use the most recent completed exchange hour for the selected league. Currency and omen costs are added together. Missing or zero material values exclude that method. Checking the market replaces manual prices. Recalculation with manual prices is available without a trade request. The filters are sent to trade only when requested. Loading the roll data uses the same public [Craft of Exile PoE2 dataset](https://www.craftofexile.com/json/poe2/main/poec_data.json). The file stays in memory for up to twelve hours and is excluded from distribution.

## How to read the decision

The small T number next to a modifier is its tier. T1 is gold, T2 green and T3 blue. A dash means the copy did not specify a tier. Generated rolls keep their tier across the entire family, even when the item level excludes the strongest tier. The offline examples use a shortened roll pool and original symbols. Real items request the available game artwork.

Let S be the opportunity cost of selling now, H the finished rare value, M the value after a miss and C the actual spend along a branch. Net relative to selling immediately is H − S − C on a hit or M − S − C on a miss. Selling immediately has net zero. The spend cap applies to each path, including any follow-up and omen.

Waymark compares each priced first action with stopping. After each possible result it evaluates the best affordable continuation, including stopping, and averages the outcomes by their probability. A multi-roll currency is atomic. The estimate is for the plan, so its target chance can exceed the chance on the first roll alone. **Average gain** subtracts both the opportunity cost of selling now and the materials used on each path. **Loss risk** counts paths ending below the sell-now value after costs. The Conservative risk limit only affects recommendations. All legal actions remain available to explore.

The default horizon is three paid steps. Choose one to six in Advanced. Reforging marked rolls and taking a Well offer are included for free even at the last step. The search compares the same depth across all starts. If an extra layer exceeds the state limit, the last fully compared layer is used and the status shows the depth reached. A gold star marks the suggested start. Rolling a virtual item updates the hint for that branch.

Example with one prefix open, a 25% chance of success, 1 Ex spend, a 10 Ex current sale, 70 Ex on success and 2 Ex on failure gives +59 Ex on a hit and −9 Ex on a miss. The average advantage is 8 Ex, with a 75% loss chance.

## Coverage and limits

- Normal, magic and rare standard six-affix equipment can use the downloaded modifier data when the base and copied groups resolve unambiguously. This includes weapons, jewellery and armour. Unique, locked and unsupported items can still be priced when a market identity is available. Special pools, jewels, tablets and classes with other slot rules need dedicated mechanics.
- The optimizer uses the sandbox’s legal actions for the current state. These include graded orbs, supported single-grant essences, targeted and double-roll omens, Alchemy omens, Annulment, Chaos, [Whittling](https://poe2db.tw/us/Omen_of_Whittling) with known modifier levels, [fracturing](https://poe2db.tw/us/Fracturing_Orb), forgemarking, desecration and Vaal. Removal reopens modifier groups. The roll explorer shows the natural first roll only.
- The target is one new positive numeric modifier with a whole-tier minimum. Existing groups block the target picker. The optimizer tracks checked original modifiers, side, target locks, rarity, spending, fractures, marks and the Well. It groups unrelated new modifiers by side on larger pools. Their differing weights and levels can affect later rolls. Seeded trials draw from the full eligible pool.
- The estimates depend on community data and entered prices. Unchecked stats, extra affixes, sale delays, liquidity and fees are not separately priced. A real sale is uncertain. Mechanics outside the current sandbox and unpriced actions cannot win the comparison.

## Guided crafting design review

The player wants a simpler, more visual guide that helps them craft an item for resale. The test for clarity is whether someone holding an unfamiliar item can tell what to do next, what it could cost them and when to stop. The [crafting glossary](../GLOSSARY.md#crafting-for-profit) distinguishes the value of selling now, expected gain and loss risk.

The first search uses a starting priority. The calculator can switch to a better opportunity in the sampled listings. It still values each target separately before a roll. For example, missing Life and rolling Energy Shield uses the miss assumption in the initial Life forecast. Once the actual roll is known the next evaluation can recognize a separately priced Energy Shield target.

### Agreed direction for the next version

| Decision | Player experience |
| --- | --- |
| Entry | Crafting opens the guide with **Scan item**, **Start from scratch** and **Resume craft**. Keep the calculator in **Advanced**. Hovering an item and pressing the configured Inspect key (default F8), then choosing **Profit**, starts with the inspected item. |
| Market research | Begin automatically after a player brings an item into the guide. Show preliminary results, refine them as evidence arrives and allow cancellation. Recommend a sale target or let the player choose desired modifiers. |
| Budget | Start without a spending cap. Offer an optional limit. Forecast cost and expected gain even when the budget is unlimited. A missing cost remains unknown. |
| Risk | Offer Conservative for average gain and Gamble for valuable hits. Show the real expected gain and loss risk for both. |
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

Rank Conservative within budget by expected profit and Gamble by profitable target upside. Show the highest return on investment separately when it differs. For example, spending 500 Ex to earn 80 Ex in expected profit leads on total profit, while spending 5 Ex to earn 20 Ex leads on ROI. Show the investment required for each. Compare an optional alternative base separately and include its purchase price.

Reconsider selling after every accepted step. Previous spending belongs in the craft history. It cannot justify spending more on a negative forecast. If selling now has greater expected value than continuing, Conservative recommends selling and Gamble still shows the attainable upside and downside.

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
