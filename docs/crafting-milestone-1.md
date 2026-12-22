# Crafting Workbench review

## Walkthrough

1. Run the Windows app. Press F10 with PoE2 or the overlay in focus, or click the crafting hammer on the overlay rail. No build is required.
2. Name a project, save it and search for movement speed. Choose the ordinary 30% prefix and item level 65. Expect 72 standard base matches. At 64 the ordinary pool is blocked.
3. Return to 65 and add the 25% prefix. Expect a group conflict. Remove the 25% target.
4. Search for Spell Skills and add +2 to all Spell Skills. Expect Unknown. The ordinary pool lacks this affix and special sources remain unverified. Base matches apply to ordinary targets only.
5. Remove the spell target, switch projects, then select the original again. Exit and restart the app. F10 should restore the selected project for that character. Switching characters should show separate projects.

Projects autosave in `%LOCALAPPDATA%\Poe2BuildSync\crafting.db` using schema 1. Each save updates the project and last selection in one transaction. A stale revision cannot overwrite a newer save. Keep the database when upgrading.

## Coverage and safety

This review uses an offline snapshot. Live patch and league compatibility remain unverified. Eligibility indicates that the selected ordinary affixes share a pool in this snapshot. No result authorizes spending currency or certifies a route.

| Rare boots scope | Eligibility evidence | Outcomes and probabilities | Regression fixtures |
|---|---|---|---|
| 90 standard bases | Defence tags and listed drop level as a conservative starting-base filter | No acquisition forecast | Duplicate names, defence mismatch, drop threshold |
| 143 prefix and 107 suffix tiers | First matching spawn tag with positive weight, required level, shared groups, three slots per side | No action model or odds | Speed boundaries, shared group, capacity, combined targets |
| 15 corruption entries | Searchable, Unknown | Unverified | Corrupted speed |
| +2 to all Spell Skills | No ordinary boot match for `spell_skill_gem_level_+`, special sources Unknown | Unverified | Exact spell target |
| Other special sources, currencies, combined effects, special bases | Outside coverage | Unverified | No positive route claims |

T1 denotes the highest required level within each exported family and side. Tier numbers are derived. Exact targets retain the modifier ID. A base drop threshold is a search constraint and cannot prove an unusual existing item impossible. The catalog excludes Demigod, runeforged and Runemastered bases. Only the listed special queries are available. Imports, rescan, routes and simulation belong to later milestones.

## Source manifest

The [RePoE export](https://github.com/repoe-fork/poe2/tree/2e0642bd1010e1c8ecfa8a24980883f9e8399da6/data) is pinned at `2e0642bd1010e1c8ecfa8a24980883f9e8399da6`, export label `1.0.0.5.3`. Cross-checks include [movement speed](https://poe2db.tw/us/Movement_speed) and [boots](https://poe2db.tw/us/Boots). Confirm redistribution rights and validate current game descriptions and fresh clipboard examples before packaging.

| File | SHA-256 of original bytes |
|---|---|
| base_items.json | `6067105319edb820c092e4f99ce33c7fc1abd5d5599385e8143a3a49e7846d63` |
| mods.json | `99447183d6159b39ff4c994247d710e48f9a4f461a4fa86ff9754e954bc9bda6` |
| Crafting/Boots.json (LF) | `ab9024a3761aa1e806c9df24d408e619f91221fe00f6e434acc8a03602542549` |

To reproduce the catalog, place both upstream files in `obj/` and run `node Crafting/BuildCatalog.mjs` from the repository root. The generator checks input hashes, tag equivalence and tier ordering before writing. The app and regression tests use the embedded output offline.

## Verification

Run on Windows with .NET 10. Only the first command needs package access.

```powershell
dotnet restore Tests/Crafting.Tests.csproj
dotnet build Poe2BuildSync.csproj --no-restore
dotnet test Tests/Crafting.Tests.csproj --no-restore
```

The review build passed with zero warnings and all 11 cases passed. A separate two-process smoke check saved to a temporary SQLite file, then reopened the Workbench and verified the selected tier, item level and verdict. The WPF test can export a preview by setting `CRAFT_PREVIEW` to an absolute PNG path.

Still to verify in game are foreground and Windows menu behavior, Alt+F10, held keys, F11, item analysis, Back, Settings, Space while typing, display scaling and smaller screens. The keyboard state tests cover shortcut decisions independently of Windows focus and the game.
