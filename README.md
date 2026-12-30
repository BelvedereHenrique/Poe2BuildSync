# PoE2 Build Sync

PoE2 Build Sync is a Windows companion app for Path of Exile 2. It syncs Mobalytics guides to the in-game Build Planner and compares copied equipment with the recommendations for a selected build variant.

## Install

Download the Windows installer from [GitHub Releases](https://github.com/BelvedereHenrique/Poe2BuildSync/releases). The installed app checks for application updates.

## Sync a guide

1. In **Settings**, confirm the BuildPlanner folder.
2. In **Builds**, enter a name and a Mobalytics guide URL, then select **Add Build**.
3. Open or reopen the in-game Build Planner to see the synced variants.

You can resync individual guides or all guides at once. The app can check for guide updates and resync them automatically if enabled. Closing the main window keeps the app running in the system tray. To quit, choose **Exit** from the tray menu.

## Tablet Analysis

Open **Crafting → Tablet Analysis** to compare perfect-roll asking prices from user-initiated trade searches. Choose a Tablet on the square dashboard to inspect observed singles and pairs or estimated triples and quadruples. See [Tablet Analysis](docs/tablet-analysis.md) for collection, offline comparison and recovery.

## Compare equipment

1. In **Analyze**, select a synced build variant.
2. Use **Windowed** or **Windowed Fullscreen** in PoE2.
3. Hover over an item and press **Ctrl+Shift+D**. Press the shortcut on another item to refresh the overlay. Press **Space** while the overlay has focus or click **×** to close it.

For manual analysis, copy the item with **Ctrl+C** in PoE2, paste it into **Analyze**, and choose **Analyze active variant** or **Analyze all variants**. The parser supports English item descriptions.

## Trading

For a practice run, press **F6 → Replay tour** beside **Trade log** in the Merchant sidebar, or choose **Trading → Replay tour** on desktop. Follow a sample sale, purchase and exchange through to Balance without changing your listings or records.

Open **Trading** or press **F6** in PoE2 to show the merchant sidebar. With **Selling** open, hover a listing and tap **F7** to open its price editor or hold it to track the item. **Set** submits a new price in the original currency immediately. For another currency, click **Fill**, then **Switch**. Waymark checks one image of the open dropdown before accepting the orb. Verify the amount and currency, then confirm the listing in PoE2. Use **Buying** to record purchases and **Exchange** to scale and log orders. [Trading walkthrough and examples](docs/trading.md)

## Inspect an item and track a craft

Hover over an item in PoE2 and press **F8**. On desktop, copy the item with **Ctrl+Alt+C**, then open **Inspect → Paste item**. You can also open Inspect from Price Check to reuse the current item. Inspection reads English item text and does not search the market.

**P** means prefix, **S** means suffix and **T** gives the tier. A bar measures the roll within its range. Click the bar to reverse it when a lower number is better. A perfect roll can still belong to a lower tier. For verified armour modifiers, use **All tiers** or **At item level** to compare against the local armour data.

Expand the [crafting potential](docs/inspect.md) line to see open slots, level limits and possible additions where local rules are available. **Review in Crafting** opens a preview for supported armour.

On uniques, expand the drop label to see which variable modifiers contribute to the roll score. **Base comparison** ranks the unmodified base within its class. **Quality** previews defences or physical DPS and lets you select an Iron Rune when the socket and local modifiers can be verified. [How Inspect calculates these figures](docs/inspect.md#unique-drops-and-rolls)

Choose **Pin item**, perform the craft in game, then press **F8** over the result or paste a fresh copy. Choose **Same item** to review changes, **Start fresh** to replace the baseline or **Keep pinned** to discard the new copy. The pin lasts for this session and clears when you switch profiles.

While pinned, open **Priorities** to mark wanted and unwanted modifiers. [Save named presets](docs/inspect.md#personal-modifier-priorities) for the current character and set optional roll thresholds.

Check **Settings → Shortcuts** if F8 was already assigned. To add Inspect to the eight-slot launcher, choose a position under **Arrange tools** and apply the layout. Press **F9** to use the launcher with the default binding.

## Check prices and open Craft of Exile

Hover over an item and press **Ctrl+D**. Choose the item details to match, then select **Search listings** to see asking prices on official PoE2 trade. **Open on official trade** opens the same search. Price checks follow the current trade league by default. Change the league under **Settings → Price check**.

Select equipment properties, requirements, item states, individual modifiers or pseudo stats such as total life. Enter minimum and maximum values beside a numeric filter. Affixes that reach every variable maximum shown in the copied tier range are highlighted and selected automatically. **Trade filters** controls seller status and price currency.

Press **Ctrl+Shift+E** over an item to send its copied text to Craft of Exile 2 in your browser. You can change both shortcuts, item analysis, Crafting and Gear under **Settings → Shortcuts**.

The comparison prefers the equipment shown in the selected Mobalytics variant. It lists the example item's published properties, implicit and explicit modifiers, and requirements, including rows with no equivalent on your item. Numeric differences are shown where the values can be compared directly. Slots without an example item use the exported Build Planner notes. Resync an older registration to load the full Mobalytics item data.

## Plan an armour craft

Press **F10** to open or close Crafting. Under **Plan from scratch**, select **Boots**, **Body Armour**, **Helmet** or **Gloves** to start a plan immediately.

With Crafting open, hover over armour in PoE2 and press **Ctrl+Shift+D** to review it. To move the overlay out of the way first, click **Scan my armour** and use the shortcut within 45 seconds. You can also paste English item text or import equipment from a synced build. Scans and imports detect the slot automatically.

Choose exact affix tiers, mark rolls to keep and compare routes. After each action, scan again and confirm spending. Use **Rules** to review coverage for that slot. Odds use community estimates. Check the game version and the proposed action before spending currency.

Open **Crafting methods** to include more options. Compatible magic-to-rare essences appear automatically. Enable **Risk losing modifiers** for rare essence replacements, alloys and Forgemarks. To target a different tier of an existing roll, clear **Only compatible affixes** in the target picker. Higher-grade hides also need **Greater and Perfect orbs and Forgemarks**. A reforged roll is permanent, even on a miss.

Enable **Desecration with Abyss bones** for Well of Souls routes. Keep **Include reviewed omens** on when both prefixes and suffixes are open. A desired reveal may be absent. Scan the result before continuing.

See [crafting coverage](docs/crafting-solver.md#armour-model) for supported methods and exclusions.

## Gear dashboard

Drag the top bar to move the overlay, drag any corner to resize it, or right-click the top bar to restore the default size and position. Gear, Crafting and item analysis remember their positions separately.

Press **F11** while PoE2 or the overlay has focus to open the gear dashboard. You can also select **Home** on the right of the item overlay or **Analyze → Open gear dashboard** in the desktop app. Use the back arrow to return to the item comparison, **Settings** to open the desktop settings, or **Space** to close the overlay.

Use **New profile** to add a character, then select that character in the dashboard when you switch in PoE2. Each profile remembers its gear and active variant. Use **Use in item overlay** to make the dashboard's selected variant active for that profile. You can also set it in **Analyze**.

In the item overlay, check the character name, choose the equipment slot and select **Save as equipped**. Save each replacement when you change equipment. **Inspector** shows one slot at a time. **All attributes** shows every recommended item for the selected weapon set.

Green indicates a match, yellow a lower comparable roll, red a missing attribute and grey an unsaved slot. Hover over a row to read the original comparison. Requirements are shown for reference.

Existing gear and the active variant carry over into the **Default** profile, which you can rename. Equipment is stored locally under `%LOCALAPPDATA%\Poe2BuildSync`. **Clear saved gear** in Analyze clears the selected character's gear. Item artwork loads from the game's CDN when available.

## Build from source

Requires Windows 10 or 11 and the .NET 10 SDK.

```powershell
dotnet run --project Poe2BuildSync.csproj
```

Settings and build registrations are stored in `%APPDATA%\Poe2BuildSync`. The item icon catalog is cached in `%LOCALAPPDATA%\Poe2BuildSync\IconCache`.

PoE2 Build Sync is an independent project. It is not affiliated with or endorsed by Grinding Gear Games or Mobalytics. See [Third-party notices](THIRD-PARTY-NOTICES.md) for attribution.
