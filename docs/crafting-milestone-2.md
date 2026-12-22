# Milestone 2 review · existing boots and guide imports

## Walkthrough

1. Open **Crafting** from the desktop sidebar or use F10 in PoE2. **Gear** opens the same dashboard as F11. The active character owns all projects and observations.
2. With no guide selected, click **Scan existing item**. The overlay hides immediately. Hover over boots in PoE2 and press Ctrl+Shift+D once within 45 seconds. F10 cancels. Later shortcut presses return to normal item analysis. Alternatively use **Paste item** and **Review item** with English item text.
3. Review the copied item, check the base and confirm uncertain tiers. Keep unexplained lines unknown. Accept the inspection, add a target and lock an identified modifier. The item level and base now come from the inspection. The project keeps exact targets and lists matches on this item.
4. Scan again. Check the line changes before accepting. A conflicting base, item level or lock requires confirmation. Save as a new project to keep the previous one untouched. Reviewing the copied text allows a correction. A scan alone never records spending or changes equipped gear.
5. In either dashboard view, select boots and **Craft this item**. Alternatively use **Import guide item** in Crafting. Choose **Save guide draft** to freeze the source for later review. This saves the original guide snapshot. Only accepting the review saves the chosen tiers.
6. Reopen the draft with **Review saved guide** after a resync. Resolve overlapping ranges, verify older source labels and explicitly exclude unsupported lines. Confirm the target. Switch profiles and return to check isolation.

## Coverage and sources

The [Milestone 1 manifest](crafting-milestone-1.md) still defines the base and modifier catalog. This milestone adds local observations and the existing Mobalytics equipment response. Guide snapshots store build and variant IDs, slot, set, available revision stamp, item properties, requirements, original descriptions and source kinds where available. Older flattened descriptions remain readable. Sync again for explicit and implicit labels.

| Input | Handling | Limits |
|---|---|---|
| Normal, magic and rare English boots | Base, rarity, item level, properties, requirements, sockets, flags and modifier blocks | Unrecognized or duplicate bases need review. Unique boots are unsupported. |
| Advanced modifier block | Match side, base tags, level, wording, values, roll ranges and available tier label. Preserve one block per hybrid. | Contradictions and special sources stay unresolved. Separate ungrouped lines cannot reliably reconstruct hybrids. |
| Guide or headerless text | Offer candidate tiers and require a decision for ambiguity, legacy rows and unsupported effects | An overlapping range is a choice of targets. The chosen tier does not prove what the author rolled. |
| Item changes | Compare copied rows and check locks against source, header, tier identity and text | A clipboard copy cannot establish physical identity or previous spend. A lock only constrains the planner. |
| Storage | SQLite schema 2 upgrades existing projects and stores snapshots, locks and observation history transactionally | No currency attempts, forecasts or actionable routes in this milestone. |

## Validation

Run from the repository root on Windows with .NET 10 after restoring the test project.

```powershell
dotnet build Poe2BuildSync.csproj --no-restore -c Release
dotnet test Tests/Crafting.Tests.csproj --no-restore -c Release
```

The offline fixtures in `Tests/InspectionTests.cs` are synthetic. WPF coverage includes accepting a copy without a guide, locking a modifier, rejecting a conflicting rescan, switching characters, reopening a draft after a simulated resync and selecting an ambiguous tier. Storage tests simulate an interrupted write and check rollback. Set `REVIEW_DIR` to an existing directory to export preview PNGs.

Live game focus, actual clipboard variants, live Mobalytics sync and current patch compatibility still require validation. Special crafting methods and currency advice remain outside this review.
