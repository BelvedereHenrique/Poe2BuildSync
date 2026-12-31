# Crafting in PoE2 Build Sync

Players plan equipment upgrades and revisit the plan as each crafting attempt changes the item.

## Language

**Crafting project**\
A named craft belonging to one character, with a **crafting target**, a history of attempts and an optional **current item**.

**Locked affix**\
An existing modifier the player requires every possible outcome of a recommended action to preserve, including its tier and rolled values.

**Crafting budget**\
An optional spending limit for a **crafting project**, expressed in a currency chosen by the player.

**Simulation**\
A virtual attempt or series of attempts that explores the outcomes of a **crafting route**.

**Completion probability**\
The chance of meeting every **affix target** on the same item before a route's budget or stopping rule ends the attempt.

**Display currency**\
The currency used to compare **market estimates** across routes. The materials consumed by each step retain their own quantities.

**Comparable item**\
A finished item in the same league that satisfies the project's exact **affix targets** and base constraints.

**Tablet reference price**\
An asking-price benchmark for a Tablet base with specific perfect rolls and remaining uses. Singles and pairs use offers, while triples and quadruples use estimates from pairs.

**Tablet score**\
A **Tablet reference price** as a percentage of the highest priced combination with the same number of affixes in one analysis.

**Imputed pair**\
A pair without an observed **Tablet reference price** for which the higher of two observed single prices stands in during estimation.

**Crafting target**\
The properties a player wants together on one finished item.

**Affix target**\
A requirement for a specific modifier at the exact selected tier. A different tier or several other effects adding up to the same value do not satisfy it.

**Market estimate**\
The value of a set of consumables in a chosen currency, based on trades in one league during a stated period.

**Starting base**\
The base type, item level and starting conditions needed to follow a **crafting route**.

**Crafting route**\
A sequence of actions and outcome choices that can lead from a **starting base** or **current item** to a **crafting target**.

**Current item**\
The item being crafted as of the most recent accepted inspection.

**Perfect-roll cost**\
The quantities of each consumable needed along one **crafting route** if every required outcome happens on the first attempt.

**Confirmed spend**\
The consumables the player records as used during a craft, including unsuccessful attempts.

**Miss**\
An outcome that leaves the intended goal of a crafting step unmet. A miss can still leave the **crafting target** reachable on the **current item**.

**Recovery choice**\
A decision after a **miss** to revise an **affix target**, explore a replacement on the **current item**, or start on a separate pair.

## Crafting for profit

**Guided craft**\
A craft the player follows one action at a time. Each accepted result updates the **current item** and informs the next choice between crafting and selling.

**Sell-now value**\
The estimated price a player could receive for the **current item** in its present condition. Listed asking prices are evidence for this estimate.

**Sale target**\
A set of properties used to estimate what a buyer might pay for a finished item. A minimum roll accepts any value at or above the threshold.

**Comparable listing**\
An offer in the same league and market with the properties that drive the value of the **current item** or a possible crafting outcome. A broader match may differ in secondary rolls or tiers and carries less weight than a close match.

**Quick-sale price**\
A lower asking price intended to attract a buyer sooner.

**Market price**\
A conservative estimate of a realistic asking price based on **comparable listings**.

**Optimistic price**\
A higher asking price a player could try if willing to wait for a buyer.

**Market confidence**\
The strength of the evidence for a price estimate, taking into account the recency, similarity, independence and consistency of **comparable listings**.

**Listing age**\
The time since an offer was indexed on the market. An old listing may still be available.

**Observation age**\
The time since Waymark last checked an offer or group of offers. A fresh observation can include a listing that has been available for days.

**Recommended action**\
The next step for the selected route within the player's optional **crafting budget**. **Conservative** maximizes expected gain among evaluated plans within the loss-risk limit, including the option to sell. **Gamble** prioritizes probability-weighted gains on profitable target hits. The displayed average includes losses in either route.

**Forecast cost**\
The probability-weighted cost of the consumables still needed along a **crafting route**, including outcomes where the player stops early or continues after a **miss**.

**Eligible action**\
A crafting operation permitted on the **current item** under the applicable game rules. A currency grade, a choice of modifier or a combination of omens can change the range of possible outcomes.

**Irreversible action**\
An **eligible action** that can permanently remove a valuable property, destroy the item or close off future crafting choices.

**Expected gain**\
The probability-weighted average resale value after crafting, less the **forecast cost** and the **sell-now value**.

**Return on investment (ROI)**\
The expected profit per unit of investment, expressed as a percentage. The route with the highest return can earn less total profit than a more expensive route.

**Alternative base**\
An item available to buy as the starting point for a different **crafting route**. Its purchase price forms part of the investment in that route.

**Loss risk**\
The chance that the resale value after crafting, less the consumables spent, falls below the **sell-now value**. Even a successful roll can cost more than it adds to the price.

**Proposed spend**\
The materials and quantities suggested for the most recent attempt, awaiting the player's confirmation or correction. Only **confirmed spend** counts toward the **crafting budget**.

**Crafting sandbox**\
A virtual copy of the item for trying currencies and comparing results. Its rolls and costs stay separate from the player's actual item and **confirmed spend**.

**Branch**\
An alternative sequence of actions and outcomes from an earlier state of the same item. Returning to that state leaves the other branches available.

**Trial**\
One attempt to follow a chosen strategy from the starting item. An attempt that cannot complete a required step still counts toward the total.
