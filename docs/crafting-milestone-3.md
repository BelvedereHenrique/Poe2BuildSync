# Milestone 3 review · Guided Craft

## Walkthrough without spending currency

Use a temporary project. These examples use synthetic observations. No game interaction or purchases are needed.

1. In F10 → Workbench create a target with 30% movement speed. Open Guided Craft. Without a starting inspection, the tool previews a normal base and its first-try materials. No spend is recorded.
2. Paste the following synthetic rare boots. Confirm the inspection. In Guided Craft compare the ordinary route with starting over. Enable **Side-specific omens** to see a prefix-only alternative. Expand **Compare routes** and **Favorable path** to see quantities and modeled outcomes.

```text
Item Class: Boots
Rarity: Rare
Test Pair
Sekhema Sandals
--------
Item Level: 82
--------
{ Suffix Modifier }
+43(41-45)% to Cold Resistance
```

3. To simulate a miss, append the following **two lines** to the text and accept the new copy. Choose **No spend**. The wrong tier occupies the movement-speed group. A simple addition cannot give the target.

```text
{ Prefix Modifier }
25% increased Movement Speed
```

4. Lock the cold resistance roll. The random removal option must be unavailable. A separate pair is a preview and requires a separate project. Unlock the roll and opt into **Risk random removal** to review one possible recovery. Expand its removals. The desired resistance can also be lost, and success is uncertain.
5. The same project can be reopened after restarting. Pending spend appears in Guided Craft. Choose **Later** to defer, **No spend** for a repeated copy or **Confirm** after reviewing the actual materials. Use **History → Correct** to reverse an entry and replace it. The app never applies any currency or infers payment from modifier changes.

For a real scan verify the data version, standard crafting conditions, exact currency, inventory, current boots, absence of other active effects and material availability before revealing a step. Stop if uncertain. Press **Scan result**, hover the boots and use Ctrl+Shift+D once. Review the copy and confirm. Check the updated state before doing anything else.

## Scope and evidence

Reviewed 2026-12-21. The [pinned RePoE export and hashes](crafting-milestone-1.md) supply item identities, tier ranges, positive tags and currency descriptions. Version 1.0.0.5.3 is an export identifier. No live patch or league is automatically detected. Support is conditional on matching standard mechanics. The secondary checks are [PoE2DB currency descriptions](https://poe2db.tw/us/Currency) and [Exalted Orb interactions](https://poe2db.tw/us/Exalted_Orb). These may share upstream data. No independent probability evidence or live test of the current league is claimed.

| Standard boots action | Entry and modeled result | Limits |
|---|---|---|
| Orb of Transmutation | Normal to magic, one ordinary roll | No existing explicit affixes |
| Orb of Augmentation | One-roll magic to two-roll magic | Opposite side only. Alternative shown when step count matches the direct strategy |
| Regal Orb | Magic to rare, add one ordinary roll | Existing rolls retained |
| Exalted Orb | Rare with an eligible open slot, add one roll | Occupied groups and full sides excluded |
| Omen of Sinistral or Dextral Exaltation with ordinary Exalted Orb | One prefix or one suffix respectively. Consume both materials on trigger | Only one omen and only where both sides are available. No guaranteed tier |
| Orb of Annulment | Rare with at least two resolved modifiers. One random explicit removal | Only one recovery removal on a favorable path. Opt-in resets after inspection. Blocked by any lock |
| Other combinations | No actionable guidance | Upgraded currency, other omens, corruption, fractured or desecrated effects, socket modifiers, ambiguous text and special sources remain outside this subset |

The ordinary-currency planner uses an equipment-independent breadth-first search. It returns a shortest favorable path by action count within the supplied transitions, without the old six-step or 256-state cutoff. For boots, the base and level stay fixed during each search. Rarity and the unordered set of modifier IDs and fracture/desecration flags distinguish states. If the reviewed alternatives find no route on the current rare item, enabling random removal with no locks also searches interleaved ordinary Annuls and Exalts. The witness can lose non-target blockers and add missing target tiers; the actual loss pool still includes eligible desired rolls. This search is finite because each favorable step removes an original non-target or adds a missing target, never reversing either change.

The planner replays each proposed path before display. Off-path rolls require a new observation. This is not an exhaustive search of all mechanics, starting bases or filler strategies. A favorable path is not a probability, guaranteed result or cheapest strategy. Market pricing and simulation remain separate. [The crafting solver](crafting-solver.md) checks every outcome of each route's next action.

SQLite schema 3 adds pending attempts linked to before and after observations, plus signed spend entries. Each subsequent accepted inspection creates one pending attempt. Confirmation checks the character, project, attempt and prior confirmation token in a transaction. Corrections append reversals. The editor supports one currency quantity and an optional single omen per attempt. Prior spend and acquisition costs remain unknown. Deleting a project removes its history.

## Regression checks

```powershell
dotnet build Poe2BuildSync.csproj --no-restore -c Release
dotnet test Tests/Crafting.Tests.csproj --no-restore -c Release
```

The tests cover ordinary and focused branches, blocked removals, stale data, uncertain states, unchanged scans, wrong tiers, recovery, double confirmation, corrections, project isolation and the WPF flow through a successful scan. A synthetic two-unit fixture checks the exact outcome tree against 100,000 seeded trials. Those synthetic odds never enter the boot planner. Set REVIEW_DIR to an existing directory to render the offline WPF previews. Live in-game focus, icon fetching, patch parity and packaging remain manual checks before release.
