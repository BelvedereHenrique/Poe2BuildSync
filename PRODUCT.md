# Waymark · PoE2 companion

<!-- impeccable:product-schema 1 -->

## Users

Path of Exile 2 players switch between characters, build guides and a windowed game. A player often needs to read prices or inspect an item while the inventory is open on the same display.

## Product Purpose

Help the player decide whether to equip, sell, keep or craft an item. Keep the original item and the selected character available while the player checks the evidence and chooses a next step.

## Positioning

Waymark brings a character's build, equipment, market comparisons and crafting projects together. Price Check is the most frequently used workflow. A player can inspect a drop, compare it with equipped gear, and use the same item to start a market search or a supported craft.

## Operating Context

Waymark runs on Windows with WPF and .NET 10. The desktop workspace supports longer planning sessions. In-game tools open over windowed or borderless PoE2 through configurable shortcuts. Narrow tools leave the inventory visible. The Sekhemas planner deliberately uses a larger view of the floor.

Use WPF controls and the existing desktop and overlay hosts for app work. HTML prototypes are design references. Check the actual WPF rendering at the player's display scale.

## Capabilities and Constraints

- Sync Mobalytics builds, choose a variant, review equipped gear and compare or inspect items. Keep character-specific projects, observations and spend with their owner.
- Search listings by item properties and selected affixes. Distinguish asking prices, exchange rates, estimates and recorded transactions. Retain the last results while filters change.
- Plan armour crafts from a base, an item or a target. Group tiers by modifier and keep simulated outcomes separate from the item. Use the crafting milestone documents for supported mechanics and tests. The selected guide supplies goals, never odds.
- Analyze tablet combinations and expose coverage, pending work and the age of the evidence. Respect request pacing, cooldowns and pause controls.
- Track merchant listings, compare currencies and review recorded movements. Check fixed stash slot prices and compare visible Remnant rewards. Let players correct recognition errors.
- In Sekhemas, track relic effects and plan routes for each floor. Room tags describe revealed information. Require review before a scan replaces a saved floor.

## Brand Commitments

Use **Waymark** with the subtitle **PoE2 companion**. Use familiar in-game terms and name the action the player can take. The older PoE2 Build Sync name still appears in internal namespaces, executable names and stored data.

## Evidence on Hand

- [Inspect](docs/inspect.md) includes sample item text and expected results.
- [Crafting mechanics](docs/crafting-mechanics.md) and [Tablet Analysis](docs/tablet-analysis.md) describe assumptions, evidence and limits.
- [Trading](docs/trading.md), [Stash and rewards](docs/stash-rewards.md) and [Sekhemas](docs/trials.md) describe the in-game workflows.
- The WPF workflow tests in `Tests/GuidanceTests.cs` exercise the interface with fixtures. Synthetic scans establish expected behavior on those fixtures. Verify recognition on real game screens separately.

## Product Principles

- Preserve the original input, character and league when moving between tools.
- Keep game interactions under player control. Use explicit requests for item copies and captures. Keep crafting decisions with the player and require confirmation for currency records.
- Show constraints and uncertainty where a decision happens. Separate natural roll eligibility, modeled routes, first-try totals and confirmed spend.
- Make the next action clear. Offer a guided walkthrough with Next, Back, skip and replay controls for major workflows.
- Test app changes locally before release. Check both the narrow overlay and the desktop workspace.

## Accessibility & Inclusion

Respect interface scale, per-monitor placement, keyboard navigation, remapped shortcuts, stronger contrast and reduced motion. Pair color cues with labels, symbols or values. Preserve the player's choice to skip automatic tours.
