# Milestone 5 · boots coverage and rule updates

**Review status** · The registered standard-boots actions pass the offline gate. Full game coverage remains open. This build has no independent live-patch match. No automated game inputs or purchases are part of the review.

## Reproduce the workflow

1. Open F10 → Crafting. Create a test project using the following synthetic advanced text.

```text
Item Class: Boots
Rarity: Rare
Test Pair
Sekhema Sandals
--------
Item Level: 82
--------
{ Prefix Modifier }
+109(100-119) to maximum Life
{ Prefix Modifier }
25% increased Movement Speed
{ Suffix Modifier }
+31(31-35)% to Cold Resistance
{ Suffix Modifier }
+31(31-35)% to Fire Resistance
```

2. Clear **Only compatible affixes**, select the 30% movement speed prefix and enable removal and omens under **Guided Craft → Route options**. Verify that a simple addition cannot bypass 25% speed. In **Strategy Lab → Preview a fracture**, pick the existing speed roll. The permanent 25% prefix now blocks replacing it on this pair. Undo restores the original alternatives and ledger.
3. For a different test, remove the speed target and choose **Corrupted Blood cannot be inflicted on you** from the unfiltered special sources. Under Route options enable **Final desecrated suffix** and omens. Both sides are open. Check the conditional Preserved Rib and Dextral Necromancy path. Disabling omens must suppress it.
4. In the lab choose a hypothetical suffix. A miss cannot authorize another Rib on the same desecrated item. Reset the lab. To test a successful rescan, paste the original text again with these two lines appended, then confirm **No spend**. No currency is needed.

```text
{ Desecrated Suffix Modifier }
Corrupted Blood cannot be inflicted on you
```

5. Open **Rules** in the footer. The offline baseline is always embedded. A verified update is previewed before activation. After a rules change, inspect the changes and revalidate each project. Verify that the exact target and the observed item still match before following any instruction.

## Coverage by scenario

[The generated action matrix](boot-actions.md) records a reachable favorable fixture for each of the 75 methods. The engine is bounded. A single reachable fixture establishes neither exhaustive coverage nor a probability. All tests are offline unless an exchange capture is supplied.

| Scenario | Implemented behavior | Boundary |
| --- | --- | --- |
| Standard boot eligibility | 90 bases × 250 natural tiers, thresholds and drop levels, tags, groups, capacity, exact tier and lock checks | Specialty bases and other equipment excluded |
| Upgrades and additions | Normal, Magic and Rare transitions, Greater and Perfect floors, promotion, constrained side and conditional multi-draw pools | No assumed random weights or complete multi-omen ordering |
| Removal and replacement | Conditional Chaos pools, side restrictions, Whittling, single and double annulment, Omen of Light, essence and alloy branches | Permanent rolls excluded. Manual locks still block all removals. Unknown Whittling interactions suppressed |
| Fracture | Recognized advanced headers protect existing rolls. Strategy Lab forks one of four or more eligible modifiers. Desecrated rolls are excluded | Hypothetical only. No expenditure instruction, inferred selection weights or repeat fracture |
| Desecration | 15 exclusive suffix records. A final eligible suffix can use a Preserved Rib when prefixes are full, or Dextral Necromancy when both sides are open. One revealed ordinary or exclusive suffix can be tracked. Omen of Light filters removal to that roll | Opt in. Requires all other targets met. Full, fractured, already desecrated or unresolved items excluded. Actual reveal choices, Echoes reroll weights, Ancient/Gnawed branches, Mark and Putrefaction remain unverified |
| Sockets and quality | 114 augment references, including unknown descriptions. The recognized 5% movement rune with a socket and advanced header stays separate from a 25% prefix. A change to sockets or quality pauses a planned rescan | Other socket combinations, quality transformations and magnitude changes need verification |
| Corruption and league systems | Flag checks, corruption pool references, sacrifice and infuser risk notes, Forgemark restrictions | No destructive, sanctification, recombination, corruption, Runemastered or Forgemark route |
| Inventory | 1,253 release-flagged export IDs across 885 stackable currency records, 318 soul cores and 50 omens. Search includes unmapped and legacy names | These include placeholders and content unrelated to boots. They are not 1,253 legal actions |
| Prices and probabilities | [Strategy Lab](crafting-milestone-4.md) retains the fixed-outcome gate. Reveal choices never enter the numeric solver | Random tier weights and retry-policy ranking remain open |

## Rule data and trust

The offline source manifest is [crafting-sources.json](crafting-sources.json). See [catalog generation](crafting-mechanics.md) and [the publisher script](../Crafting/SignRules.ps1). Schema 1 ships only full sets of restrictions on the embedded baseline. It can raise an affix minimum within tier ordering or disable a material including all methods consuming that material. The engine rejects new behavior, unknown references, unsupported patches and partial league scope. Changes to base tags, new currencies or new mechanics require a compatible application build.

The updater checks the latest GitHub release for an optional `boots.rules.json` or opens a local file. No such asset was published for this review. A bundle contains the original UTF-8 manifest bytes in base64, their SHA-256 hash in hexadecimal and an ECDSA P-256 signature in base64. Verification uses the embedded public key. Version, source metadata, scope, restrictions and eligibility fixtures are checked before activating. The previous revision and the active revision are kept in SQLite schema 5. A transaction switches them together. Replayed updates are rejected. Rollback toggles between the previous and current revisions. A failed verification blocks the ready instruction. Updates do not rewrite scans or spend.

The non-exportable Windows signing key is named `Poe2BuildSync.BootRules.v1`. Only its public key is part of the app. Losing access to the publisher account or key requires shipping a new trust anchor. The signing script takes `-Manifest` and `-Output`. Use a reviewed UTF-8 file without BOM. The synthetic manifest in `Tests/RuleTests.cs` uses temporary test keys. Never publish test restrictions.

## Verification

Run the following from the repository root with .NET 10 on Windows.

```powershell
$env:REVIEW_DIR = (Resolve-Path obj).Path
dotnet test Tests/Crafting.Tests.csproj -c Release
dotnet build Poe2BuildSync.csproj -c Release
```

The regression suite checks corrupted and incompatible rules, wrong publisher, replay, activation, restart, rollback, project isolation, stale revisions, virtual actions, locked modifiers, permanent losses, terminal states, budget checks and the WPF panel. It generates `obj/boot-actions.md` and review screenshots. The optional market capture is described in the Milestone 4 review.

The local win-x64 review build is 1.3.1-review.1. The previous full v1.3.0 package was checked against its published SHA-256 digest and used to build and apply a Velopack delta. All 485 reconstructed entries matched the new full package by path and content hash. The portable ZIP and full package contain matching app, native SQLite, managed SQLite and notice files. The Windows binaries are unsigned. This review did not install over a player's app, operate a live game, verify all monitor configurations or publish any release.
