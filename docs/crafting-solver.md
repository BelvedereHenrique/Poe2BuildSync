# Crafting solver

The route planner finds favorable sequences. The solver answers a different question: **what happens after every possible outcome?** It explores each distinct item state that the enabled methods can produce. It also explores every possible result of each action, not just the desired one.

## Verdicts without weights

The pinned PoE2 data lists which modifiers can appear, not how often. The solver therefore only makes claims that hold for **every** positive weighting of the same possible outcomes.

| Verdict | Meaning |
|---|---|
| Guaranteed within N actions | A strategy finishes in at most N actions, whatever the rolls. |
| Every miss stays recoverable | With unlimited currency and no restart, a strategy finishes with probability 1. No outcome strands the item. |
| Possible | At least one sequence finishes. A partial search may leave recovery unknown. |
| Unreachable | Exhaustive search found no sequence of enabled methods. This holds only within the modeled methods listed below. |
| Unknown | The search stopped before finishing. Verdicts are lower bounds and never claim impossibility. |

The solver also checks every next action from the current item.

- **Guaranteed** if every outcome is guaranteed to finish.
- **Safe** if every outcome stays recoverable.
- **Risky** if a complete search proves some outcomes can strand the item. On an incomplete graph, unresolved risk stays **Unknown**.
- **Dead end** if no outcome can reach the goal.

The suggested next action keeps every outcome recoverable and makes progress toward the goal. Repeatedly following progressing safe actions finishes with probability 1. Without verified weights it is not a cheapest or most likely route.

The Routes page shows the verdict, the suggested next action and a safety note on each route card. When the goal is merely possible or unreachable, the solver also checks whether a separate base or enabling one method category would improve the verdict. Locks always apply. A removal action is excluded if even one of its possible losses is a locked modifier. Analysis runs in the background and is discarded when the project or rules change.

## Algorithms

`Crafting/Solver.cs` is independent of equipment class. A model supplies goal states and, for each state, actions with their possible outcomes. Optional chances and costs may also be supplied.

- **Exploration.** Breadth-first enumeration of canonical states with a state limit. Unexpanded states make the result incomplete.
- **Possible.** Backward reachability through any outcome.
- **Guaranteed.** Attractor computation. An action qualifies once all its outcomes are guaranteed. The number of layers gives the worst-case action count.
- **Recoverable.** Almost-sure reachability by greatest fixpoint. Repeatedly discard actions that can leave the region, then keep states that can still reach a goal.
- **Expected cost.** Policy iteration for stochastic shortest paths. Only actions with complete chances summing to one and positive costs are included. The existing budget-limited `Policy` remains the finite-horizon solver.

## Armour model

Boots, body armour, helmets and gloves share the same crafting engine. Each project stores its slot. Projects saved before this field existed default to boots. Each slot has a separate RePoE catalog, trade category and weight cache. Tiers are ranked within the slot and modifier family. The six single and dual defence families are supported. Three-attribute, ascendancy, Runemastered and unique-only bases are excluded. Legacy Cruel bases are accepted only for existing items. Runeforged armour from the six supported defence families can be scanned and saved with its own base identity. Guided routes and forecasts for these variants remain unverified.

The planner and odds model both use the selected catalog's methods. All four slots include ordinary orbs, compatible omens and reviewed magic-to-rare essence grants. For example, [Essence of the Body](https://poe2db.tw/us/Essence_of_the_Body) and [Greater Essence of the Body](https://poe2db.tw/us/Greater_Essence_of_the_Body) grant different life tiers on helmets and body armour than on gloves and boots. Body armour excludes the Mind and Opulence upgrades.

### Special crafting methods

The catalog maps each [essence and alloy](https://poe2db.tw/us/Essence) to a specific modifier ID for its equipment slot. A rare replacement requires removal consent, no locks and a legal grant on the selected base at its item level. A [Crystallisation omen](https://poe2db.tw/us/Omen) restricts the side that loses a modifier. Review the full loss pool before spending.

| Slot | Rare essence and alloy grants | Exclusive Abyss suffixes |
| --- | ---: | ---: |
| Body armour | 7 | 13 |
| Helmet | 6 | 17 |
| Gloves | 11 | 13 |

These counts describe the three additional catalogs. Individual bases can have fewer choices. For example, [Essence of Hysteria](https://poe2db.tw/us/Essence_of_Hysteria) grants physical thorns on body armour, minion skill levels on helmets and critical damage bonus on gloves. Gloves also have [Greater Essence of Battle](https://poe2db.tw/us/Greater_Essence_of_Battle) as an upgrade from magic.

For an [exclusive Abyss target](https://poe2db.tw/us/Desecrated_Modifiers), the planner reserves one suffix and checks the base, item level, occupied groups and prior desecration. The final step is conditional. Choose the exact modifier only if it appears at the Well of Souls. A Necromancy omen is required when both sides are open. Rescan after choosing. An unrevealed modifier pauses advice. The planner also checks ordinary prefixes and suffixes as possible final reveals.

Known fixed rune bonuses stay separate from explicit tiers. Unknown explicit modifiers and unverified socket effects pause advice. Downloaded rule revisions still apply only to boots. Other slots use the bundled snapshot.

Run `node Crafting/BuildCatalog.mjs` with the pinned export files in `obj/` to regenerate the catalogs. To verify the [Craft of Exile snapshot](https://www.craftofexile.com/json/poe2/main/poec_data.json), set `ARMOUR_WEIGHTS` to the absolute path of a local copy before running the tests. The integration check requires a unique positive weight for every natural tier on all 24 slot and defence combinations. This checks coverage, not the accuracy of the estimates.

`Crafting/BootSolver.cs` reuses the planner's `Outcomes` and `ReplacementPools` transition rules, so analysis and route replay cannot disagree about legality. The weight-free model covers the selected slot's registered actions except Omen of Whittling and Rib reveals. Forgemarks and Rib choices use separate guided checks and forecast transitions. Multi-roll actions are enumerated draw by draw. An action is treated as unavailable if any intermediate draw has no legal outcome or a replacement has an unmodeled branch.

Exact rare boots have roughly 500 million modifier layouts. The state key replaces each modifier with a class:

- Targets and locked modifiers keep their identity.
- Other modifiers in a group touched by a target, a grant, a hybrid modifier or both sides keep only their side and group.
- All remaining modifiers keep only their side.

This merge is exact. Every modeled action treats those modifiers by side and group occupancy only, and each merged group always has an eligible roll under every currency floor. Rare items never return to magic, so groups granted only by magic essences merge once the item is rare. The pool keeps targets, grants and each family's highest level. `SolverTests.MergedStatesHaveIdenticalSuccessorsUnderEveryEnabledAction` checks the merge on random magic and rare layouts. Merged layouts must produce identical successor keys under every action.

A typical one to three target goal finishes in well under a second. Six targets with every method enabled explore about 12,000 states in several seconds.

## Odds and strategies

`Crafting/OddsModel.cs`, `Crafting/CraftOdds.cs` and `Crafting/Weights.cs` add probabilities and prices on top of the same graph solver.

- **Weights.** The game files do not contain roll weights. **Update prices and odds** downloads Craft of Exile's community estimates, matches them by group, side, item level and normalized wording, and caches them in SQLite. A unique candidate must still match the wording. The cache includes the source hash and a fingerprint of the active catalog and rule revision. The UI requires a matching entry no more than seven days old. They are never bundled. An affix without exactly one match gets no weight.
- **Model.** An added modifier is drawn from every legal modifier in proportion to its weight. A removed modifier is drawn uniformly. Draws within one action happen in sequence. These are assumptions. Legality mirrors the planner, and `OddsTests.LegalOutcomesAgreeWithThePlannerOnRandomItems` checks that.
- **Optimizer.** `CraftGraph.Optimize` runs Howard policy iteration. Each policy's expected cost is solved as a linear system. The result is an adaptive strategy with a best action for every item state, not a fixed route.
- **Strategies.** *Cheapest* minimizes expected spend at current exchange prices. *Safest* never risks a target already on the item and never abandons it. *Fastest* minimizes the expected number of actions and only appears without a budget. Each carries expected cost and actions, the median and 90th percentile from seeded trials, and what to do after each outcome of the next action.
- **Budget.** With a budget, `CraftGraph.Plan` estimates rankings at discretized balances. Each decision filters that ranking by the actual decimal balance. Trials check each debit again. No funded advice is shown while prior spending is unknown or prices are stale. An adaptive strategy needs a measured advantage of more than one percentage point to displace an existing strategy. With no rival it is retained even when few trials finish. Trial percentages describe the sampled policies only. The report states the sample size and approximate sampling error. Capped trials are reported separately. Strategies share a card only when they take the same action at every reachable state.
- **Too little budget.** The report carries the spend at which the best fixed strategy finishes half the time and nine times in ten.
- **Exclusions.** Materials without a current price, methods that cost more than the budget per use, and actions without a known distribution take no part. The Details section lists them.
- **Forgemarks.** [Forgemark grades and restrictions](https://raiddex.com/en/path-of-exile-2/guides/forgemarks) come from community guides. Scarlet Hide stops at item level 64. Incurable Hide and Undying Hide require the tiered option, with modifier floors of 35 and 50 respectively. The model retains families entirely below the floor as an uncertainty, consistent with the orb model. Marking requires removal consent and no locks or fractures. Guidance for the last natural target identifies a single expendable roll on scanned rare armour. The [Reforging Bench](https://poe2crafting.com/guides/poe2-reforging-bench-forgemarks) replaces it on the same side and fractures the result, even on a miss. Forecasts can consider two marks with batch actions enabled. A forecast without an exact matching guided step stays estimate-only.
- **Fracturing Orb.** One of the fracturable modifiers on a rare item with at least four is locked, each with equal chance. Desecrated modifiers cannot be fractured. The orb is only offered while a target is on the item, because locking something unwanted never helps.
- **Desecration.** Gnawed Rib works up to item level 64. Ancient Rib uses a modifier floor of 40. Preserved Rib has neither restriction. Each adds a desecrated modifier and the Well of Souls offers three options from that side's legal pool. The model treats them as three independent weighted draws, with an optional second set of three after a miss. Omen of Abyssal Echoes is a separate action with its own price and affordability check. Taking another action accepts the modeled fallback and ends the reroll option. The player takes a target if one is offered. Otherwise the model assumes one random option, which understates the value of choosing. Exclusive abyssal modifiers take at least one option from item level 65 and their weights are unpublished, so the numerical forecast omits suffix reveals at those levels. Conditional guidance remains available. With both sides open, a Necromancy omen fixes the side. One desecrated modifier per item. Omen of Light removes exactly that one.
- **Homogenising omens.** The Exalted or Regal Orb adds a modifier that shares a type with one already on the item. Types come from the same Craft of Exile file as the weights. The model skips these omens if any held modifier lacks type information.
- **Omen of Whittling.** The lowest-level modifier is removed. Modifier levels are only known for the scanned item, so the omen is offered there and nowhere deeper in the plan. The scanned item is its own state for that reason.
- **Sealed slots.** Fractured and desecrated rolls keep their modifier class, group occupancy and type information. A blocked group stays blocked on subsequent draws.
- **Fallback.** Desecration and fracturing multiply the item states. If the full method set exceeds 150,000 states, the report is computed without desecration, then without fracturing, then without Forgemarks. The report lists any exclusions. If every attempt exceeds the limit, no numerical strategy is returned.
- **Corruption.** A Vaal Orb does nothing, rerolls values, adds an enchantment or adds a socket, then locks the item. None of those adds a target tier, so no strategy can use it, and its outcome odds are unpublished.

## Market check

`Crafting/Market.cs` searches the official trade site for the selected item class with every target at its tier's lowest roll or better, from online sellers, cheapest first. It runs only when the player presses **Check the market**: one search and one fetch of the three cheapest listings. The site documents no API for tools, so this uses the same endpoints as other community tools, sends an identifiable User-Agent and waits out the rate-limit windows the site returns. These are candidate prices only. Minimum-value matching does not prove exact tiers, base or locked rolls. Use the pasted advanced item text in Simulate for exact verification. A route comparison there requires current pricing and a known crafting cost. A budget also requires confirmed remaining funds. Results are kept for the session only.

## Not modeled

- Numerical odds for exclusive Abyss choices, Bloodvial outcomes and random notables from Essence of Delirium. The available data cannot establish those distributions.
- Vaal Orb outcome odds and corruption enchantments as targets. The odds are unpublished.
- Side-restricted Alchemy and the attribute choice of Essence of the Infinite on hybrid bases have no known distribution, so they have no odds.
- Recombination, Hinekora's Lock, Omen of Putrefaction, Essence of the Abyss and upgrading Forgemarks. Their rules are known only in outline.
- Quality, sockets, runes, Divine Orbs and sanctification change values, not which tiers are on the item, so they cannot affect an exact-tier goal.
- Other equipment classes have no catalog yet.

## Extending

New equipment classes need a model that implements `ICraftModel` with exact transition rules and a canonical state key. The solver core needs no changes. Supply `Branch.Chance` and `Move.Cost` only from verified sources. Test the new model's state merge with the same successor-equivalence check before trusting its verdicts.

Run `dotnet test Tests/Crafting.Tests.csproj`. The [correctness audit](audits/crafting-solver-audit.md) includes an independent small-graph check.
