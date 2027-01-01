# Waymark 2.0 · PoE2 companion

**PoE2 Build Sync is now Waymark.** Inspect a drop, compare it with your build, explore crafting options and check prices in one Windows app. Your existing builds and profiles stay in place. [What's new in 2.0](docs/release-2.0.0.md) · [2.0.1 release notes](docs/release-2.0.1.md)

Waymark is independent. Grinding Gear Games does not endorse or sponsor it.

## Install

Choose the **Setup.exe** installer or the **Portable.zip** archive from [GitHub Releases](https://github.com/BelvedereHenrique/Poe2BuildSync/releases). Both are for Windows x64. The files retain the Poe2BuildSync name for compatibility. The installed app checks for updates. For a portable copy, extract the ZIP first and run **Poe2BuildSync.exe**.

## Set up the overlay

1. Use Windowed or Windowed Fullscreen in PoE2. Open **Settings → Edit shortcuts** in Waymark.
2. Click the key beside an action and press its replacement. Use F1–F24 or hold Ctrl or Alt with a letter or number. Shift is optional. Esc cancels recording. If two rows turn red, reassign one or swap the two shortcuts.
3. Choose **Save shortcuts**. Changes apply immediately. **Undo edits** goes back to your saved keys. The arrow beside an action restores just its default. Check for conflicts with the game and other apps separately.
4. Press **F9** or click the gold Waymark icon at the start of an in-game toolbar to open the radial menu. Click a tool or press **Esc** to cancel. On desktop choose **Tools**. Under **Settings → Guidance and launcher**, leave **Use list instead of radial menu** off for the wheel. Small windows fall back to a list when the wheel cannot fit.
5. In **Arrange tools**, choose eight favorites clockwise from the top. Every overlay shows those icons first, followed by the remaining standard tools. Enable **Show in-game toolbar labels** to see names beside the icons. Choose **Apply display and launcher** to save. **Replay tour** works even with automatic guides off.

These are the default shortcuts. Use the English client for item text and screen recognition.

| What to do in game | Shortcut | Guide |
|---|---|---|
| Show the current campaign step | F1 | [Campaign](docs/campaign.md) |
| Read a relic or scan the open floor map | F2 or F3 | [Sekhemas](docs/trials.md) |
| Check stash prices or read visible Runic Remnants | F4 or F5 | [Stash & rewards](docs/stash-rewards.md) |
| Open Merchant or work with a hovered listing | F6 or F7 | [Trading](docs/trading.md) |
| Inspect a drop or refresh a pinned item | F8 | [Inspect](docs/inspect.md) |
| Open the tool wheel | F9 | [Overlay setup](#set-up-the-overlay) |
| Plan a virtual upgrade | F10 | [Craft for profit](docs/craft-for-profit.md) |
| Review equipment by character | F11 | [Gear](#gear-dashboard) |
| Check comparable listings | Ctrl+D | [Price Check](#check-prices-and-open-craft-of-exile) |
| Compare a drop with your build | Ctrl+Shift+D | [Compare](#compare-equipment) |
| Send the item to Craft of Exile | Ctrl+Shift+E | [Craft of Exile](#check-prices-and-open-craft-of-exile) |

## Sync a guide

1. In **Settings**, confirm the BuildPlanner folder.
2. In **Build Sync**, enter a name and a Mobalytics guide URL, then select **Add build**.
3. Open or reopen the in-game Build Planner to see the synced variants.

You can resync individual guides or all guides at once. The app can check for guide updates and resync them automatically if enabled. Closing the main window keeps the app running in the system tray. To quit, choose **Exit** from the tray menu.

## Tablet Analysis

Open **Tablet Analysis** to compare perfect-roll asking prices from user-initiated trade searches. Choose a tablet to review singles, pairs, triples and quadruples. Check the evidence to distinguish observed combinations from estimates. See [Tablet Analysis](docs/tablet-analysis.md) for collection, offline comparison and recovery.

## Compare equipment

1. In **Compare**, select a synced build variant.
2. Use **Windowed** or **Windowed Fullscreen** in PoE2.
3. Hover over an item and press **Ctrl+Shift+D**. Press the shortcut on another item to refresh the overlay. Press **Space** while the overlay has focus or click **×** to close it.

Choose **Use last price check** on the Compare page or click **Compare** on an in-game price check. You can also paste English item text copied with **Ctrl+C** into **Compare** and choose **Analyze active variant** or **Analyze all variants**.

## Trading

Open **Trading → Market Flip** to rank whole-unit exchange routes of up to four trades. **Refresh** checks hourly data. You can use the ranking and enter rates without capturing the game screen. Choose **Try example** to practice with three sample offers. [How to check a flip, edit rates and value gold](docs/trading.md#market-flip).

For a practice run, press **F6 → Replay tour** beside **Trade log** in the Merchant sidebar, or choose **Trading → Replay tour** on desktop. Follow a sample sale, purchase and exchange through to Balance without changing your listings or records.

Open **Trading** or press **F6** in PoE2 to show the merchant sidebar. With **Selling** open, hover a listing and tap **F7** to open its price editor or hold it to track the item. **Set** submits a new price in the original currency immediately. For another currency, click **Fill**, then **Switch**. Waymark checks one image of the open dropdown before accepting the orb. Verify the amount and currency, then confirm the listing in PoE2. Use **Buying** to record purchases and **Exchange** to scale and log orders. [Trading walkthrough and examples](docs/trading.md)

## Inspect an item and track a craft

Hover over an item in PoE2 and press **F8**. On desktop, copy the item with **Ctrl+Alt+C**, then open **Inspect → Paste item**. You can also open Inspect from Price Check to reuse the current item. Inspection reads English item text and does not search the market.

**P** means prefix, **S** means suffix and **T** gives the tier. A bar measures the roll within its range. Click the bar to reverse it when a lower number is better. A perfect roll can still belong to a lower tier. For verified armour modifiers, use **All tiers** or **At item level** to compare against the local armour data.

Expand the [crafting potential](docs/inspect.md) line to see open slots, level limits and possible additions where local rules are available. **Profit** opens the same item in Crafting and checks comparable listings.

On uniques, expand the drop label to see which variable modifiers contribute to the roll score. **Base comparison** ranks the unmodified base within its class. **Quality** previews defences or physical DPS and lets you select an Iron Rune when the socket and local modifiers can be verified. [How Inspect calculates these figures](docs/inspect.md#unique-drops-and-rolls)

Choose **Pin item**, perform the craft in game, then press **F8** over the result or paste a fresh copy. Choose **Same item** to review changes, **Start fresh** to replace the baseline or **Keep pinned** to discard the new copy. The pin lasts for this session and clears when you switch profiles.

While pinned, open **Priorities** to mark wanted and unwanted modifiers. [Save named presets](docs/inspect.md#personal-modifier-priorities) for the current character and set optional roll thresholds.

Check **Settings → Edit shortcuts** if F8 was already assigned. To add Inspect to the eight-slot launcher, choose a position under **Arrange tools** and apply the layout. Press **F9** to use the launcher with the default binding.

## Check prices and open Craft of Exile

Hover over an item and press **Ctrl+D**. Choose the item details to match, then select **Search listings** to see asking prices on official PoE2 trade. **Open on official trade** opens the same search. Price checks follow the current trade league by default. Change the league under **Settings → Trade and crafting**.

Select equipment properties, requirements, item states, individual modifiers or pseudo stats such as total life. Enter minimum and maximum values beside a numeric filter. Affixes that reach every variable maximum shown in the copied tier range are highlighted and selected automatically. **Trade filters** controls seller status and price currency.

Press **Ctrl+Shift+E** over an item to send its copied text to Craft of Exile 2 in your browser. You can change both shortcuts, item analysis, Crafting and Gear under **Settings → Edit shortcuts**.

The comparison prefers the equipment shown in the selected Mobalytics variant. It lists the example item's published properties, implicit and explicit modifiers, and requirements, including rows with no equivalent on your item. Numeric differences are shown where the values can be compared directly. Slots without an example item use the exported Build Planner notes. Resync an older registration to load the full Mobalytics item data.

## Crafting

Open **Crafting** with **F10**. Paste an advanced copy, use **Last inspection** or **Last price check**, or hover over your item and press **Ctrl+Shift+D**. Choose **Scan** to hide the overlay before using that shortcut within 45 seconds. Shortcuts are configurable.

The gold suggestion stays visible while you compare crafts. Click a card to preview it, then click again to clear it. The guide lets you simulate rolls, undo and try branches. **Advanced** controls the target, prices, budget and step limit. Estimates compare priced actions including Chaos, Forgemark, Desecrate and the full Vaal outcome mix.

Try **Improve a rare → Compare 3 upgrades** offline. **Conservative** chooses between the highest average gain and selling now. **Gamble** pursues valuable target hits within budget and shows the average result including losses. Click **Preview step** to find the suggested currency. Each simulated roll updates both routes. After a real craft, copy the item, choose **Paste upgrade** and confirm the step cost to recheck the market.

Waymark searches for comparable items and groups possible upgrades into trade searches. The guide shows how many modifiers have prices and counts those outcomes together when estimating profit. Choose a comparison row to focus on one upgrade. **Advanced** can also check lower tiers. See [Craft for profit](docs/craft-for-profit.md) for pricing assumptions and coverage. The old armour planner has been retired. Its saved projects remain on disk, separate from sandbox drafts.

## Gear dashboard

Drag the top bar to move the overlay, drag any corner to resize it, or right-click the top bar to restore the default size and position. Gear, Crafting and item analysis remember their positions separately.

Press **F11** while PoE2 or the overlay has focus to open the gear dashboard. You can also select **Gear** in the overlay or desktop sidebar. Use the back arrow to return to the item comparison, **Settings** to open the desktop settings, or **Space** to close the overlay.

Use **New profile** to add a character, then select that character in the dashboard when you switch in PoE2. Each profile remembers its gear and active variant. Use **Use in item overlay** to make the dashboard's selected variant active for that profile. You can also set it in **Compare**.

In the item overlay, check the character name, choose the equipment slot and select **Save as equipped**. Save each replacement when you change equipment. **Inspector** shows one slot at a time. **All attributes** shows every recommended item for the selected weapon set.

Green indicates a match, yellow a lower comparable roll, red a missing attribute and grey an unsaved slot. Hover over a row to read the original comparison. Requirements are shown for reference.

Existing gear and the active variant carry over into the **Default** profile, which you can rename. **Clear saved gear** in Compare clears the selected character's gear. Item artwork loads from the game's CDN when available.

## Build from source

Requires Windows 10 or 11 and the .NET 10 SDK.

```powershell
dotnet run --project Poe2BuildSync.csproj
```

To rehearse a Windows x64 release locally with the Velopack CLI installed, use the following command. It builds a self-contained app, installer and portable ZIP under `bin\candidates` without accessing a GitHub account or publishing a release.

```powershell
.\release.ps1 -Version 2.0.1 -LocalOnly -ReleaseNotes docs/release-2.0.1.md
```

Settings and build registrations are stored in `%APPDATA%\Poe2BuildSync`. The item icon catalog is cached in `%LOCALAPPDATA%\Poe2BuildSync\IconCache`.

Waymark is independent of Mobalytics. See [Third-party notices](THIRD-PARTY-NOTICES.md) for attribution.
