# Milestone 4 · Strategy Lab review

Open **F10 → Crafting → Strategy Lab**. The tab shares the selected character, project, exact targets, locks and enabled mechanics with Guided Craft. The overlay never applies an action to the game.

## Review without spending currency

1. Paste this synthetic magic pair into a new boots project.

```text
Item Class: Boots
Rarity: Magic
Swift Sekhema Sandals
--------
Item Level: 82
--------
{ Prefix Modifier (Tier: 2) }
30% increased Movement Speed
```

2. Select the +100–119 maximum life tier. Open Strategy Lab. The modeled Greater Essence of the Body upgrade has a fixed tier. A Regal has competing outcomes with unknown weights.
3. Choose the Regal route, select an unwanted tier and click **Try roll**. Inspect the changed item and new strategies. Use **Undo** or **Reset**. No real scan, lock, project inventory or spend is changed by a virtual roll. For a multi-roll action, choose successive outcomes before the action is counted. Virtual history is limited to 32 actions and resets on leaving the lab, applying settings or changing project.
4. Click **Get hourly prices**, select your league, set an optional project budget and click **Apply settings**. Compare raw materials and first-try totals. Display currency changes leave the budget denomination untouched. A separate base needs a manual acquisition cost. Enter zero only if you already own that separate base.
5. On the fixed upgrade with current prices, move the virtual allowance slider above and below the modeled cost. Run 10,000 seeded trials. A deterministic outcome produces a step curve. The interval describes simulation sampling only. The model cannot establish live patch compatibility.
6. In **Craft vs Buy**, paste advanced English text from a rare listing in the selected league and enter the asking price in budget units. For a synthetic example change the item above to Rare, replace the name line with Sekhema Sandals and append the following lines.

```text
{ Prefix Modifier (Tier: 3) }
+108(100-119) to maximum Life
```

7. Remove the life line and its header. A partial candidate must lose its comparison. Check the listing manually before buying. The app cannot verify listing age, current availability or league from clipboard text.
8. With a zero budget, open a real route in Guided Craft. Checking conditions must withhold the instruction if the next action costs more or cannot be priced. Do not spend anything to test.

## Data and limits

- [GGG's public exchange API](https://www.pathofexile.com/developer/docs/reference#currency-exchange) provides historical hourly aggregates. Refresh is on demand. The client requests the previous UTC hour on realm poe2 and checks the returned cursor. It waits at the tip and honors rate-limit delays. No game credentials, clipboard contents or project details are sent. The public application identifier defaults to Poe2BuildSync and can be set via POE2BUILDSYNC_CLIENT_ID. Check the registered identifier and [developer guidelines](https://www.pathofexile.com/developer/docs) before distributing.
- The SQLite v4 migration stores hourly pair volumes by league and keeps roughly one day of digests. Rates use traded units of the destination per source. Direct quotes take precedence, followed by one bridge through Divine, Exalted or Chaos. Pairs below two units on either side are excluded as a conservative local filter. Estimates do not include spread, fees or executable listing depth. Missing inputs remain visible. Stale prices cannot support budget approvals.
- Confirmed totals retain the rates at confirmation in available denominations. Older unpriced history stays unknown unless already in the budget unit. Correcting a spend uses the original hour if available. A pending spend prevents budget authorization. Buy comparisons exclude sunk spend and require a matching complete item and priced strategy. A quote is session-only.
- The exact solver memoizes state, remaining budget and horizon. One decision per state evaluates a fixed policy. Multiple decisions compare completion probability, then loss and cost. The bounded solver accepts normalized distributions. The seeded evaluator reports Wilson completion intervals, expected spend with a normal-approximation margin, median, P90, destruction, exhaustion and loss. Costs round up to millionths of the original budget unit per action.
- The pinned export contains eligibility indicators only. [Craft of Exile documents the missing PoE2 weight data](https://www.craftofexile.com/weightings). The production adapter currently admits only routes where every modeled outcome satisfies the step goal and the continuation is fixed. Ordinary random routes allow manual branches and raw cost comparison. No numerical random-roll probabilities, retry optimization or global cheapest claims are made. The stochastic solver is exercised with synthetic fixtures only. Broader mechanics and verified weight sources remain open.
- The automated review uses synthetic observations and price fixtures. The two-unit reference tree yields 37.5% completion, 37.5% destruction, 25% exhaustion and 1.5 units expected spend. The seeded 100,000-trial test checks independent tolerances. The optional POE2_EXCHANGE_CAPTURE environment variable points to an unmodified official hourly JSON digest for a separate parser check. Set REVIEW_DIR to an existing directory to capture the WPF review screens.

Run `dotnet test Tests/Crafting.Tests.csproj -c Release` and `dotnet build Poe2BuildSync.csproj -c Release`. No release or publication is part of this checkpoint.
