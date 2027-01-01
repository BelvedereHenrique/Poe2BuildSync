# Trading in Waymark

Open **Trading** in the sidebar or the overlay. To use the wheel, assign Trading to one of the eight positions in **Settings → Arrange tools**.

## Market Flip

Open **Trading → Market Flip** or use **F6 → Exchange → Market Flip** in PoE2. **Refresh** checks for the latest available hourly data. You can rank and edit routes without a screenshot. The in-game scanner is optional. You place each order yourself.

1. Pick your starting currency and the maximum whole amount you can spend. Choose two to four trades. Leave **Pass through** on **Any currency** to check every intermediate item with a usable rate.
2. Select a result. Check all the offers in PoE2 before placing the first order. **Give** and **Get** show the planned trades. On amber **Check prices** rows, compare **Spend up to** and **Need** with the amount you can get in the game.
3. Choose **Enter rate** beside a step. Copy **I want** and **I have** from Currency Exchange for one whole lot, then **Apply rate**. Waymark recalculates immediately. **Edit** changes an entered offer. **Edit rates** also adds a missing pair. A change applies to one direction, in multiples of the entered lot. To check a two-trade round trip, enter a real offer for each direction.
4. Press **Enter** in an amount or fee field to apply the rate. **Refresh** keeps your edits and stays on your selected route if it still qualifies. If you cancel a refresh, select **Refresh** to resume. Switching league, profile or restarting clears session rates.

Open **Replay tour** on Market Flip, in **Edit rates**, or in the example for help with that view. In **Edit rates**, a scan takes priority over an older manual rate. Removing the scan restores the manual rate. **Replace scan** saves a manual lot and clears the stock check. Remove both entries to restore the historical rate.

**Try example** temporarily uses just three sample offers. Spend 3 Divine Orbs for 1,140 Exalted Orbs, exchange those for 6 Masterwork Runes, then sell the runes for 4 Divine Orbs. Profit is 1 Divine Orb and ROI is 1 ÷ 3 or 33.33%. The illustrated trades cost an estimated 136,800 + 9,000 + 3,200 = 149,000 gold. Choose **Back to market** to restore your search.

### Validate in game

1. Open Currency Exchange in PoE2. In Waymark, choose **Trading → Market Flip → Validate in game**. You can also press **F6** in PoE2, choose **Exchange**, then **Validate in game**.
2. Select the suggested **I want** and **I have** currencies in PoE2. Hover **Market Ratio** to display the stock table. Press **F6** once while the scanner is open. To change the key, use **Settings → Merchant sidebar**. The scanner uses that same shortcut.
3. Waymark reads one frame locally. A scan updates all routes using that direction, including their costs, whole lots and profit. No game orders are placed. A different pair requires confirmation. You can skip a pair, scan another one, or use **×** to remove a reading.
4. Repeat for the next pair. Waymark prioritizes pairs shared by several displayed routes. If a route stops working it drops out and any remaining checks unique to it disappear. **View routes** brings you back to the results.

**Verified** means every step had sufficient visible stock at the captured rate. The scanner reads the first price level only. For example, if 2 Divine Orbs are available at 17 Tul’s Catalysts each, that price can cover at most 2 Divine Orbs. Other price levels may be more expensive. A matching market ratio without visible stock updates the price only. Scan with the tooltip to verify stock.

The scanner reads the **Market Ratio** at the top separately from the order you typed. If your order offers 97 catalysts for 5 Divines while the market asks 18 catalysts per Divine, the scanner uses 18. When the tooltip hides the gold fee, Waymark uses the fee table if available. A scan expires after three minutes by default. Change **Keep scans for** to shorten or extend this. Removing a scan or letting it expire restores your previous manual price or the historical estimate. Scans are local to the current session, character and league. No screenshots are stored.

Use the English mouse and keyboard exchange screen. If a name or price can’t be read, close the picker and try again. **Enter rate** remains available for manual prices. Scans happen at different times and stock can change. Recheck all offers before buying.

### Reading the ranking

Waymark searches routes that return to the starting currency without revisiting an intermediate item. Each result uses the best affordable lot for that route. ROI is the amount gained divided by the amount actually spent. Leftover intermediate items have no assumed resale value. Narrow the results with **Pass through** to inspect a particular item.

Historical estimates require the same pair in the two most recent completed hours of [GGG exchange history](https://www.pathofexile.com/developer/docs/reference#currencyexchange) for your league. Waymark compares the two hourly averages in the direction you trade and uses the one that gives you fewer items. A pair that traded only one unit on either side in either hour is excluded. Waymark displays up to 150 results in each group, sorted by your chosen measure.

- **Verified** routes use recent scans with sufficient stock on every step. These appear first.
- **Ranked** routes still earn a profit when Waymark recalculates the entire route at the least favorable of the two averages and the four recorded price limits for every historical step. Your own rates and scans with stock stay fixed. These historical prices can include isolated trades. Check the current offers in game.
- **Check prices** means the route lost its estimated profit at less favorable prices, a price range was missing, or a scan lacked stock information. **If filled** shows the potential return only if you get the required offers. Each warning tests one step assuming you received the planned amount from the preceding trade.

For example, after receiving 972 Exalted Orbs, you need 91 Essences of the Abyss for the next trade. At 15 Exalted Orbs each, they cost 1,365. You can buy only 64. Choose **Enter rate** on that step. Set **I want** to 1 Essence of the Abyss and **I have** to 15 Exalted Orbs. The editor shows **393 Ex short** before you apply the rate. Entering 91 and 1,365 gives the same shortfall here, but limits future trades to multiples of 91 essences.

### Filters and costs

- **5× volume** requires both hours to cover at least five orders of the proposed size. With this disabled both hours must still cover two orders. The volume beside a step uses the quieter hour.
- **Within 20% of poe.ninja** requires the estimated rate to be within 20% of its [poe.ninja](https://poe.ninja/docs/api) reference. Turning it off allows missing references and a wider range. Waymark always skips a pair if one hourly rate exceeds 1.5 times the other, or if either rate and its available reference differ by a factor above 1.5. These thresholds are Waymark estimates. Both services use historical trades.
- **Edit rates** shows why an automatic quote was excluded. Entering your own offer overrides these checks for that direction. Check it in the game before relying on it.

Gold is separate from ROI by default. Waymark estimates fees from [PoE2DB](https://poe2db.tw/us/Currency_Exchange) for each item received. You can override the per-item fee when editing a rate. With **Include gold**, choose **ROI after gold** and enter how much gold one starting unit is worth to you. Waymark subtracts total gold divided by that value from the profit before dividing by the stake. **Per 100k gold** ranks gross profit per 100,000 gold. Both modes skip routes with missing fees.

## Practice a complete trade

Press **F6** in PoE2 and select **Replay tour** beside **Trade log**. On desktop, open **Trading** and choose **Replay tour** in the sidebar. Replay also works after **Skip all tours** and leaves that preference in place.

Follow the gold outline. Use **Next** to advance the example and **Back** to revisit a step. The example uses a sample wand and a rate of 20 Ex per Chaos. A sale for 180 Ex, a purchase for 40 Ex and an exchange of 60 Ex for 3 Chaos leave **+80 Ex** and **+3 Chaos** in the sample balance.

The tour uses practice controls. It never sends input to PoE2, copies a price, fetches rates or records a transaction. **Finish**, **Skip this tour** and **Esc** return to your screen with any draft intact. **Skip all tours** also disables automatic guides. Starting a tour cancels any live price shortcut that was waiting for your next click. To reprice afterwards, close any old PoE2 price editor, return to **Selling** and tap **F7** over the listing again.

## Start beside PoE2

Open your merchant tab and press **F6**. Choose **Selling**, **Buying** or **Exchange**. The first time, check the character and league in the sidebar. If the league lookup fails, enter the league name once. The desktop **Trading → In game** view also lets you try the controls.

**F6** and **F7** are the default keys. If another action already uses either one, check **Settings → Edit shortcuts**. Use **Esc** to close the guide or overlay. Drag the top handle to move the sidebar. Hold **Alt** while PoE2 has focus to temporarily hide it.

### Optional screen setup

1. Select the matching tab and click **Screen setup → Learn title**.
2. Point at a stationary, distinctive part of that panel's heading in PoE2. Press **F6**. Avoid changing names, quantities and highlights.
3. Press **F6** again to check recognition. Repeat for the other panels. For the Exchange you can teach a second position with inventory open.
4. Choose **Forget this size** to remove all learned headings for that game window size.

Once configured, **F6** reads one image of the visible PoE2 client. Waymark saves a small greyscale sample of each learned heading and its position locally. Other windows covering PoE2 may interfere. If no single match is found, check the selected tab before using **F7**. The app does not monitor the screen in the background.

## Selling

- Hover an item you already listed. **Hold F7 for half a second and release** to start tracking. Waymark copies the item once. It uses its English text and price note. If the price is missing, enter it manually. Identical items can have separate histories.
- Open **F6 → Selling** beside your own merchant tab. From the list, hold the pointer still over the in-game item and **tap F7**. Waymark reads the price note, opens the PoE2 price editor with a right-click and shows lower prices. Check that the editor is open for the expected item and currency.
- **Set 4 Chaos** on a 5 Chaos listing replaces the amount and sends Enter immediately. Choose it only if you intend to change the listing. Tracked items show **Submitted** in history. This records the request, since Waymark cannot verify acceptance by the server. Check the actual price in PoE2.
- **Fill** enters the number for a different currency. For example, on a Divine Orb listing, **Fill 180 Ex** enters 180. Keep the amount field selected and the currency dropdown closed. Click **Switch to Exalted Orb** in Waymark to move the highlight with Tab and the arrow keys.
- **Switch** checks one image of the PoE2 window in memory. It uses the highlight, icon column and label widths in the English menu to check the requested row and a neighbouring row. If the check succeeds, Waymark sends one Enter to accept the orb. The image is discarded. If the check fails, choose the orb manually.
- **Verify both the amount and the orb in PoE2.** The highlight alone does not change the currency. Check the closed dropdown before you click **List Item**. Waymark cannot verify the final selection. If anything looks wrong, cancel the edit.
- After you confirm in PoE2, use **Record … in history** on a tracked listing or hover the newly priced item and use **Save price**. Right-click a live suggestion to copy its amount without submitting.
- An open editor allows one price choice and one optional currency switch within 30 seconds. Interacting with the game, hiding the sidebar or leaving the card cancels the remaining steps. Close any old game editor and return to the Selling list before trying again.
- **Preview only** appears when opening saved listings, entering prices manually, using bulk lots or when the live item cannot be targeted. Click a price to copy its amount, or right-click in the overlay to paste into an already selected field. Confirm these changes yourself.
- The first reduction is adjustable, then targets advance in five percentage point steps. The buttons show the actual reduction after rounding. A floor applies to the whole lot in the original currency. **Rates** checks completed exchange volumes. You can also type a rate.
- With the merchant tab open, click an item name in the in-game sidebar. Waymark copies the name and replaces the current merchant search to highlight matching items. Identical names can match together. The desktop view only copies the name. Select the price for history and options.
- **Sold** asks for the actual proceeds. **Stop** removes the listing from the active list without recording income. Hold the left mouse button on a name for Sold or the right button for Stop. You can review both in **My listings → Include inactive**.

The total clock starts when you track an item, unless you supplied a listing time. The second clock starts over when the price changes. Click a sort heading to reverse its direction. Price sorting groups items by currency.

## Buying

Choose **Buying** and tap **F7** over a merchant offer. Check what you paid and use **Confirm purchase** after buying. This subtracts the amount from the selected currency's balance. Waymark never buys items or infers that a trade completed.

## Currency Exchange

1. Choose what you pay and receive. Type the amounts or select an in-game number and tap **F7** for payment or hold **F7** for receipt.
2. Scroll over either amount for single units or over the ratio to change both amounts by a whole lot. Click **Copy** for one amount or right-click it to paste into a selected field. Place your order in PoE2.
3. Optionally select **Attach screenshot**, point at the order in game and press **F6**. Review the crop before recording it. Anything visible inside the crop, including other windows, will be saved locally with the order. Changing the amounts clears this preview.
4. Use **Record pending order** once. Choose **Filled** after both sides settle. Cancel an unfilled order. For a partial fill, cancel the pending record and record the actual amounts separately.

## Check the log

**Trade log** shows sales, purchases and currency orders for this profile, league and realm. **Balance** includes confirmed transactions and manual movements. Avoid entering the same transaction twice. An order updates both currencies together. **Reverse entry** removes its effect from the charts and preserves its history. A reversed sale remains closed.

## My listings

Choose **Track listing**. Paste an English item copied from PoE2, use the last inspection, or type a listing name. Confirm the price, currency and quantity for the entire lot. For example, a price note of `~price 20/10 exalted` means 20 Ex for ten items. A missing, conflicting or unsupported note leaves the amount empty. Set the negotiable flag as needed. History belongs to the active Waymark profile, PC realm and league. If the current league lookup is unavailable, enter the league name exactly to open the corresponding local history.

When the copy resembles an active listing, open the matching ID or choose **Track separately**. Similar items can have different prices. A match never merges records on its own. If an item changes after crafting, select its existing record yourself to continue that history or track it separately.

**Tracked for** measures elapsed time since the record was created. To see **Listed for**, enter a known listing time when you start. **At this price** starts when you first record the amount and resets on a confirmed change. An unchanged confirmation records a recheck. **Stop tracking** freezes both clocks without inferring a sale. Include inactive records to see them again. **Relist** creates a fresh record linked to the old one.

## Quick reprice on desktop

1. Select the first reduction and a floor in the current currency. Each target is measured from the original asking price for the lot. The next targets increase by five percentage points up to 50%. Waymark rounds to whole units and puts the actual discount closest to your first cut at the top. At 5 Chaos with a 10% first cut, 4 Chaos (20% off) appears before 3 Chaos (40% off). A warning marks a difference greater than five percentage points between a target and the actual reduction.
2. Select an alternative currency. **Refresh rates** uses the game's last completed exchange hour and shows the league, time and traded volumes. An indirect path uses both legs from the same hour. Figures are estimates. Stale, missing, conflicting or thin data cannot provide an actionable rate. You can enter the number of alternative units per original unit. A manual rate lasts for this listing preview and currency pair only.
3. Choose a price. **Copy amount** copies just the number. Set the appropriate currency, price and lot in PoE2 yourself. Choose **Record change…** to review and record the actual price you set. Previewing and copying leave both clocks untouched.

Try a test listing at **2 Div**, set the first cut to **10%**, choose **Ex** and type the hypothetical rate **100**. The alternative is 180 Ex. The only lower whole Divine price is 1 Div, a 50% reduction. If you have not actually changed the item, cancel the confirmation.

## Balance

Choose the currency and period, then **+ Movement**. Enter a received or spent amount and a local date and time. The chart starts at zero at the beginning of the displayed period. It represents your recorded movements only. It cannot infer your account holdings, stock, sales or profit.

Choose a candle to see the recorded movements. Open equals the previous close. High and low include the opening value. A day without movements carries its opening value through to the close. Weekly periods start on Monday. The first movement sets the time zone used by the profile and league. Repeated or skipped local times at a daylight-saving transition require a different, unambiguous entry time.

Pending entries only count after confirmation. Cancel a pending movement or reverse a confirmed one to exclude it while retaining the record. Save a replacement separately. To check the math in an empty period, record 10 Ex received, 4 spent and 2 received. The net should be +8 Ex. A pending spend of 12 leaves it at +8 until confirmed, when it becomes −4.

Choose **Day by hour** to review one local day in hourly intervals. The arrows move one day at a time. Two occurrences of the same hour when the clock moves back share a bar.

## Local data

Waymark stores events and optional order crops in `%LOCALAPPDATA%\Poe2BuildSync\WaymarkTools.db`. The item record includes the chosen label, base, price details and a fingerprint for matching. Raw clipboard text is discarded. Screen checks are stored separately under `TradePanels`. Changing an asking price has no effect on Balance. Each currency is recorded in its original units so refreshing a rate cannot rewrite a historical candle.

The design follows the [merchant workflow](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/modules/exchange.ahk#L760-L1024) and [balance calculation](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/modules/exchange.ahk#L1470-L1603) in the pinned Exile UI reference. The keyboard navigation uses the approach described in [PoEMarcut's release notes](https://github.com/cdrg/poemarcut/releases/tag/v0.5.7). [GGG’s developer guidelines](https://www.pathofexile.com/developer/docs) limit each manual input macro to one game action. They do not specifically address this key sequence.
