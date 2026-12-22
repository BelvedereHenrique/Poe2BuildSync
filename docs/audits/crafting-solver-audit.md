# Crafting solver correctness audit

Reviewed 22 December 2026 against the local working tree. Scope includes the generic solver, boot models, weights, forecasts, market comparison and the WPF recommendation path. The original findings below describe the pre-fix behavior.

## Remediation and retest

The [solver regression tests](../../Tests/SolverAuditTests.cs) and independent probes cover the counterexamples. The probes now also compare the selected action and probability with a separate finite-budget recurrence. Across the same 50,625 graphs, all 451,125 reachable decision-state and balance pairs agreed at tolerance 1e-6. This comparison uses prices aligned with the budget grid and balances 0 through 4. Arbitrary fractional costs can still affect ranking accuracy.

| Counterexample | Result after repair |
|---|---|
| Balance 20, seeds 1 and 2 | 490 and 522 completions per 1,000. Zero over budget. Maximum spend 19.8. |
| Three first offers, optional reroll | First look costs 1. A miss offers a separate action costing 1. At 1.5 available the modeled chance is 87.5%. At 2 it is 98.4375%. |
| Sealed non-target group | The next legal roll in the fixture always adds the target. |
| Partial search | The witnessed route remains possible. Risk on the unexpanded branch is unknown. |
| One-shot 0.5% action | Retained without a rival. The one-point threshold only applies when comparing alternatives. |
| 3,990 finishes in 4,000 trials | Displayed as 99.8%. Even a perfect sample is labeled as a sample. |
| Incorrect weight wording | Rejected. Older caches without the catalog fingerprint and source hash require a refresh. |
| No crafting cost or unverified market result | No automatic purchase winner. Check exact pasted item text in Simulate. |

Ledger changes restart the forecast. Missing balances and expired prices pause funded advice. Extra forging actions require explicit permissions. Choices with equal averages are combined only if every reachable decision agrees. Unmatched forecast steps stay previews. These changes do not verify live game probabilities, undocumented mechanics or additional equipment classes.

## Reproduce

From the repository root with .NET 10 on Windows, run

```powershell
dotnet test Tests/Crafting.Tests.csproj -c Release --no-restore
dotnet run --project docs/audits/SolverAudit.csproj -c Release --artifacts-path obj/audit-artifacts
```

The second command reads the Release DLL built by the first. It uses the existing test assembly name for internal access. The [probes](solver-probes.cs.txt) print observations and return a nonzero exit code for disagreements with the graph oracles. The regression suite checks the individual counterexamples. No live market, game access or player database is required.

The existing suite passed 117/117 with one nullable warning in SolverTests.cs at line 190. An independent check enumerated 15⁴ = 50,625 complete graphs with two decision states, two actions per state, one goal and one absorbing failure. For all nonempty successor subsets with uniform probabilities and costs 1 and 2, the probe enumerated all four deterministic stationary policies, inspected cycles and solved the two expected-cost equations directly. **Zero initial-state reachability disagreements and zero expected-cost disagreements** at absolute tolerance 1e-7. This checks a finite family of graphs. It does not certify the game model, large sparse systems or the budget planner.

## Blockers before relying on spending advice

### 1. Cached choices can spend more than the remaining budget — reproduced

[Solver.cs](../../Crafting/Solver.cs), BudgetPlan.Choose and Trials. The cache key uses the state and a rounded budget level. The affordability test depends on the exact balance and only runs on a cache miss. Trials subtract the cached cost without a second check.

In the probe, start with 20, pay 0.1 and branch equally to costs 9.2 or 9.8. Both branches reach the same state with 10.7 or 10.1 left. The only finish costs 10.5. Exactly one branch is affordable. With 20 levels the expected success probability is 50%. Seed 1 produced 1,000 finishes in 1,000 trials, **479 over budget** at 20.4. Seed 2 produced zero finishes. This is a simulation defect. The app does not spend game currency automatically.

Require a fresh affordability decision on each lookup, including cached stops. Cache rankings by level and filter by actual balance, or add an affordability class to the key. Use fixed-point or decimal ledger arithmetic with explicit rounding. At every debit assert spend cannot exceed the remaining balance. Test both query orders, exact boundaries, zero funds and multiple seeds. A trial cutoff must be reported separately from failure.

### 2. A conditional cost is charged as an average in individual trials — reproduced

[OddsModel.cs](../../Crafting/OddsModel.cs), Extras, and [CraftOdds.cs](../../Crafting/CraftOdds.cs), budget and percentile calculations. For two equal-weight prefix groups, a unit-cost Rib and a unit-cost Echoes reroll, the model's first three draws miss with probability 1/8. The reroll edge charges 1.125 for every result. Actual modeled costs are 1 or 2. At 1.5 available, six looks cannot be funded. The reported move models 98.4375% instead of the affordable three-look 87.5%. These are synthetic inputs under the code's independence assumption.

Represent the first reveal and optional reroll as separate decisions, preserving the first offer and spending only on a funded reroll. Test the distribution of spending, follow-up balances and percentiles. The average can be useful for expectation alone.

### 3. Unknown or stale funds can lead to spending guidance — code review

[CraftingView.Plan.cs](../../CraftingView.Plan.cs), StartAnalysis and Follow, [CraftingView.Guided.cs](../../CraftingView.Guided.cs), RecordSpend, and [Exchange.cs](../../Crafting/Exchange.cs), Confirmed. Unconfirmed or unconvertible spending returns null, then the UI substitutes zero spend. Recording or correcting a ledger entry reloads history without invalidating the analysis keyed by project object. A prior calculation can remain visible. Odds also accepts stale prices and drops the spending limit when prices are absent. The guided Ready handler has a separate protective budget check, but Follow can instruct the player to act directly when no matching route exists.

Require one shared readiness check for every actionable recommendation, including purchase, restart and special methods. Unknown funds must stay unknown. Invalidate results on ledger, rules, league, price, weight, item or budget changes and reject stale background completions. Preserve unpriced exploration as a clearly labeled preview. Include initial base acquisition when required or state explicitly that the estimate assumes ownership.

### 4. A purchase can win without a verified comparison — reproduced and traced

[Market.cs](../../Crafting/Market.cs), BuyWins, query construction and ParseListings. A price of 10 with budget 20 and unknown crafting cost returns true. DrawPlan prioritizes this before the loading and error branches. Search uses minimum stat values and boots category. Listings retain no modifier identities for checking exact tiers, locked values or source. A higher tier can pass a minimum filter yet fail the selected exact target.

Show candidate listings separately. Require a verified exact match and comparable, current costs before naming a winner. Test an unknown estimate, higher tier, hybrid stat, different base and stale conversion. Preserve an explicit user choice if broader trade matches are desired.

## Model and verdict integrity

| Finding | Evidence and consequence | Required check |
|---|---|---|
| Sealed modifiers lose their group | In the two-prefix probe, sealing the undesired group leaves only the target legal. The next Exalt gives 50% in the model instead of 100%. Layout.Seal discards identity even with class merging disabled. | Keep occupied groups and all action-relevant flags. Compare exact and compressed successor probabilities, costs and actions, including multiple seals, granted modifiers and type filters. |
| Partial exploration can report a false dead branch | A root leads either to the goal or to an unexpanded state whose only move finishes. Limit 1 produces Possible and Risky. The [UI explanation](../../Crafting/BootSolver.cs) asserts an unreachable outcome. Full exploration guarantees completion within two steps. | Separate proven reachability from unknown risk. Do not infer a dead branch from a lower bound. Test every truncation point. |
| An affordable long shot can disappear | A one-shot 0.5% action costs exactly the available unit. The budget policy chooses it, with 24 successes in 4,000 trials. CraftOdds only inserts it above a one-percentage-point improvement even when there is no rival. The empty-list message claims no affordable path. | Apply a comparison threshold only to existing rivals. Distinguish no proof, no observed successes, no eligible actions and proven infeasibility. |
| Statistical confidence is overstated | CraftStrategy.Percent displays 3,990/4,000 as 100%. DrawPlan can say no budget-specific plan beats the leader despite discretization, trial noise and the threshold. Twin strategies are merged by first action and near-equal means, which does not establish identical later decisions or safety. Budget strategies hardcode Restarts to false. | Reserve certainty for proven outcomes. Report sample size, uncertainty, trial caps and model scope. Compare full policies or retain separate labels. Derive warnings from reachable branches. |
| Incorrect weight attachment | [Weights.cs](../../Crafting/Weights.cs) checks wording only when multiple candidates exist. A synthetic life description with the speed group's side and level was accepted for MovementVelocity5 with weight 777. The SQLite entry has no catalog fingerprint. | Require unambiguous semantic matching even for single candidates. Bind cache entries to catalog, source revision and patch. Quarantine mismatches, missing type tags and stale entries. |
| Method permissions differ across models | CraftOdds builds extra Forgemark actions for low-level items independently of AllowRemoval. Extras can replace unprotected non-target modifiers. The ordinary planner restricts removal under locks more broadly than BootSolver. | Centralize permissions and test every method against disabled removal, batch, tier, omen and reveal controls. Never advise a destructive action without explicit opt-in. |

## Coverage and evidence

[Craft of Exile's weighting notes](https://www.craftofexile.com/weightings) describe community-derived weights and patch sensitivity. The audit found no independent validation of exact live probabilities. A missing distribution is not an impossible outcome. Uniform removal, fracture selection, Whittling ties, independent reveal draws and the random fallback choice remain assumptions. The probes check the program against its own rules, not live server behavior.

[RoutePlanner.Prepare](../../Crafting/RoutePlanner.cs) chooses one eligible base ordered by drop level. Fresh analysis reuses that setup. A verdict cannot cover all bases or item levels. Weight-free analysis omits Whittling and reveals. The odds model handles some additional actions, restricts Whittling to the scanned state and can drop desecration then fracturing above 150,000 states. The generic exploration limit is 200,000 and checked between expansions, so a single expansion can exceed it. Expose actual included methods, omissions, base, level and completeness beside each verdict. A narrower search cannot establish a global optimum.

Keep the [documented exclusions](../crafting-solver.md#not-modeled) explicit, including Bloodvials, exclusive Abyss pools, corruption targets, recombination and incomplete special interactions. A mechanism irrelevant to exact affix tiers may matter for a different objective. No game patch, external live weight file, trade listing or real player inventory was certified in this audit.

## Expansion gate

1. Turn each counterexample into a passing regression after repair. Add a small exact finite-budget reference solver and compare all actions and balances on bounded fixtures.
2. Require weighted and unweighted transition tests against an independent uncompressed item representation. Compare all legal outcomes, occupied groups, locks, costs and distributions. Exercise every permission combination and fallback.
3. Exercise the WPF path from scan through confirmation, correction, refresh, purchase and restart with expired prices and delayed tasks. No actionable advice may bypass the same preflight.
4. Only then add another equipment catalog. Validate each new class independently against patch-specific fixtures and recorded examples before enabling spending advice. A successful video sequence establishes a possible path under its conditions, not its probability or optimality.
