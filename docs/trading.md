# Trading in Waymark

Open **Trading** in the sidebar or the overlay. To use the wheel, assign Trading to one of the eight positions in **Settings → Arrange tools**. Select **Guide this page** on desktop to replay the current walkthrough. The guide never submits a price or adds an entry.

## My listings

Choose **Track listing**. Paste an English item copied from PoE2, use the last inspection, or type a listing name. Confirm the price, currency and quantity for the entire lot. For example, a price note of `~price 20/10 exalted` means 20 Ex for ten items. A missing, conflicting or unsupported note leaves the amount empty. Set the negotiable flag as needed. History belongs to the active Waymark profile, PC realm and league. If the current league lookup is unavailable, enter the league name exactly to open the corresponding local history.

When the copy resembles an active listing, open the matching ID or choose **Track separately**. Similar items can have different prices. A match never merges records on its own. If an item changes after crafting, select its existing record yourself to continue that history or track it separately.

**Tracked for** measures elapsed time since the record was created. To see **Listed for**, enter a known listing time when you start. **At this price** starts when you first record the amount and resets on a confirmed change. An unchanged confirmation records a recheck. **Stop tracking** freezes both clocks without inferring a sale. Include inactive records to see them again. **Relist** creates a fresh record linked to the old one.

## Quick reprice

1. Select the first reduction and a floor in the current currency. Each target is measured from the original asking price for the lot. The next targets increase by five percentage points up to 50%. Suggestions round to whole units. A warning marks a difference greater than five percentage points between the target and actual reduction.
2. Select an alternative currency. **Refresh rates** uses the game's last completed exchange hour and shows the league, time and traded volumes. An indirect path uses both legs from the same hour. Figures are estimates. Stale, missing, conflicting or thin data cannot provide an actionable rate. You can enter the number of alternative units per original unit. A manual rate lasts for this listing preview and currency pair only.
3. Choose a price. **Copy amount** copies just the number. Set the appropriate currency, price and lot in PoE2 yourself. Choose **Record change…** to review and record the actual price you set. Previewing and copying leave both clocks untouched.

Try a test listing at **2 Div**, set the first cut to **10%**, choose **Ex** and type the hypothetical rate **100**. The alternative is 180 Ex. The only lower whole Divine price is 1 Div, a 50% reduction. If you have not actually changed the item, cancel the confirmation.

## Balance

Choose the currency and period, then **+ Movement**. Enter a received or spent amount and a local date and time. The chart starts at zero at the beginning of the displayed period. It represents your recorded movements only. It cannot infer your account holdings, stock, sales or profit.

Choose a candle to see the recorded movements. Open equals the previous close. High and low include the opening value. A day without movements carries its opening value through to the close. Weekly periods start on Monday. The first movement sets the time zone used by the profile and league. Repeated or skipped local times at a daylight-saving transition require a different, unambiguous entry time.

Pending entries only count after confirmation. Cancel a pending movement or reverse a confirmed one to exclude it while retaining the record. Save a replacement separately. To check the math in an empty period, record 10 Ex received, 4 spent and 2 received. The net should be +8 Ex. A pending spend of 12 leaves it at +8 until confirmed, when it becomes −4.

## Local data

Waymark stores events in `%LOCALAPPDATA%\Poe2BuildSync\WaymarkTools.db`. The item record includes the chosen label, base, price details and a fingerprint for matching. It does not store raw clipboard text. Listings and balance entries are independent. Changing a listing never adds an exchange movement. Cross-currency suggestions and the single-currency balance are separate so a new exchange rate cannot rewrite a historical candle.

The design follows the [merchant workflow](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/modules/exchange.ahk#L760-L1024) and [balance calculation](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/modules/exchange.ahk#L1470-L1603) in the pinned Exile UI reference. Waymark uses its own implementation, local event history and manual in-game confirmation.
