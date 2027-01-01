# Stash & rewards

Open **Stash & rewards** in Waymark to explore the layouts, compare stacks, or replay the guide. Both tools also work directly from PoE2 in windowed or borderless mode. The shortcuts below are defaults. If a key was already in use, check Settings for the assigned key.

## Stash prices

1. Open a supported stash tab with the entire game window visible. Move the pointer off any tooltip.
2. Tap **F4** to show prices, or hold it for a quick look. Labels let clicks pass through to the game.
3. Currency can match automatically. If you see outlines, select your tab from the dropdown. For **Augments**, also pick Runes I, Runes II, Soul Cores or Idols. For **Gems**, skip alignment and use the level table below. On fixed tabs, check the first and last slots and a few in the middle. Use **Align** to adjust the position, scale or folder offset, then **Confirm layout**. Waymark remembers a small set of brightness samples for this tab and window size. If the items or UI change, it may ask again. **Align → Reset** forgets that match.
4. Choose **Ex**, **Chaos** or **Div**. Use **Find a slot** in the sidebar for the item name and price. Labels show the price of one item in each fixed slot, including empty slots. No stack counts or stash totals are inferred.
5. Tap **F4** again to hide. If you change tabs, hide the old overlay and open it again. Waymark takes one snapshot per invocation. It does not follow tab changes.

The templates cover Currency, Delirium, Essences, Ritual, Runes I and II, Soul Cores, Idols, Fragments, Abyss, Expedition and Breach. Only the fixed slots are mapped. Confirm alignment before relying on a new template.

## Gems

1. In **Stash & rewards → Stash prices**, choose **Gems**. In game, tap **F4** and choose **Gems**. The table shows exchange prices per uncut gem for each family and level. A dash means no usable price. Blank levels do not exist in Waymark’s catalog.
2. To mark an individual gem, hover it in the left stash panel and press your Price Check shortcut (default **Ctrl+D**). Wait for the check before moving on. On desktop, **Ctrl+Alt+C** in PoE2 followed by **Paste gem** adds a result to the list only.
3. Uncut gems use the level in the copied name or level field. Cut skills use matching trade listings at the copied level. Waymark also matches positive quality as a minimum, a numeric support socket count when provided and corruption. The lowest convertible asking price among the sampled single gems is an estimate. Use **Trade** to inspect listings.
4. The table covers all uncut levels, including gems you do not own. Labels only mark gems you checked. **Clear** before scrolling, sorting or moving gems. Switching layouts or closing with **F4** discards the labels. Close the stash overlay to use the full Price Check in the same area.

## Runic Remnants

1. Open the English rewards list. Press **F5** with the whole book visible. For controller layout, choose **Controller** first in the desktop tab.
2. Compare the total for each readable stack. A green diamond marks the highest known total and any ties. Read the priced count before acting. An unknown reward could be worth more. Waymark never chooses a reward for you.
3. Choose **Review** to see a crop of the original line. Fix the count and full item name including its level. Check the preview and select **Apply correction**. For a recurring OCR mistake, select **Remember for this layout** first. This reuses only the exact changed name or leading stack token in the same English input mode. **Undo last correction** reverses the latest edit. **Corrections** lets you disable or delete saved fixes.
4. Scroll and press **F5** again to replace the current page. Use **Esc** to close the guide or panel. Moving focus to another application or resizing the game also closes the overlay.

For an offline input alternative, use **Open screenshot…** on the relevant desktop tab or **Enter rewards** with one stack per line, such as **3x Orb of Annulment**. For a first look without a capture, choose **Try an example**. Example quantities are illustrative.

## Prices and privacy

The tools share a local cache of the most recently completed GGG Currency Exchange hour. They use the league configured for price checks, or an identifiable current challenge league when the setting is automatic. **Refresh** checks for a newer hour. Rates come from traded volumes and may differ from offers currently available. Missing or unsupported rates display a dash. Stale data is marked and cannot produce a highlighted winner. Checking a cut gem without an exchange price sends its comparison filters to the same trade search used by Price Check. Check that gem again to refresh trade listings.

Capture and English text recognition run locally. Files under **%LOCALAPPDATA%\Poe2BuildSync\Loot** contain the price cache, preferences, confirmed layout fingerprints, saved text corrections and a bounded activity log. No game images are written or uploaded by the app. A new scan replaces the prior result. For a recognition issue, the log records frame dimensions and read counts without the item text.

## Local verification

Run the Crafting.Tests project with the LootTests and WelcomeTourAndWorkbenchOnWpfThread filters. The optional WAYMARK_STASH_FILE and WAYMARK_REWARD_FILE variables point to the reference 2560×1440 Currency and six-row English screenshots. WAYMARK_LOOT_REVIEW enables local diagnostics and an optional exchange.json replay. WAYMARK_GUIDE_RENDER writes opt-in UI test snapshots and can include a preview of the supplied stash. Keep these local fixtures outside source control.

Loot/BuildSlots.mjs rebuilds the layout pack from pinned inputs. See [third-party notices](../THIRD-PARTY-NOTICES.md) for attribution. Recheck the input hashes and bump the alignment revision when changing coordinates.
