# Tablet Analysis

Open **Crafting → Tablet Analysis**. Each square represents one non-unique Tablet base. The dashboard uses the Price Check league and the desktop PC market. Select the league in **Settings** if automatic selection is unavailable. Character changes do not mix leagues or change a running job.

Hover over a square to see up to four of the highest prices across singles, pairs, triples and quadruples. The ≈ symbol marks an estimate. Click the square to open the full report.

## Request timing

On the dashboard, expand **Request timing** and set a minimum and maximum in seconds (2.5–600). The default is 3–6 seconds. Use equal numbers for a fixed delay. **Apply** saves this preference for all Tablet analyses. It takes effect after the next request and leaves any current countdown in place.

## Full scan

Choose **Finish early** during a running or paused full scan to stop trade requests and publish the findings so far. The app checks outstanding combinations against verified listings already collected, including partially fetched pages. It estimates triples and quadruples locally where enough pairs are available. The **Finished early** tag survives recalculation and sharing. Use **Pause** instead if you want to resume that scan later.

While every reported rate window has room, the scan keeps its normal randomized delay. When a window fills, the app waits for enough observed requests to expire. It tracks each policy and rule separately. If earlier request times are unknown, the wait can last a full window.

[Section 7 of GGG’s terms](https://www.pathofexile.com/legal/terms-of-use-and-privacy-policy) requires prior written approval for automated access. Rate limits alone do not confer permission. If you have that approval, check **Enable full scan** on the dashboard and choose **Start full scan** on the desired square. The checkbox starts unchecked. A saved full scan keeps its mode when resumed.

The worklist includes every eligible single followed by every legal pair. For example, Overseer has 32 singles and 491 pairs in the supplied catalog. The scan does not need saved listings. It requests trade filters if necessary, then performs one search per combination and fetches returned IDs in pages of ten. Each completed page updates the sample and provisional prices. The request count includes metadata, searches, listing pages and retries. The last two ranking groups are computed locally.

The shared trade queue admits one request at a time. Full scans release the queue between requests. The client uses server rate windows, penalty headers and Retry-After. A 429 saves the same cursor and a retry deadline, then waits automatically. Repeated penalties double the spacing up to 120 seconds. Longer server deadlines always win. Single searches and full scans apply the configured delay after each Tablet HTTP request, including filter downloads, pagination and retries. Successful requests gradually reduce additional backoff. The longest applicable delay wins. Pausing or canceling interrupts waits. A restart needs **Resume**, which honors any remaining deadline. Authentication and permission errors require intervention. Unsupported filters appear as failed searches. Other transient errors use bounded retries.

## Coverage and diagnostics

**Not found in sample** means that the verified listings available for local checks did not cover this combination. Use **Search trade** on that row for a dedicated lookup. With the required approval, you can also enable **Full scan** in a completed report and select **Start full scan**. The report distinguishes zero trade matches from listings rejected during verification.

The app writes local diagnostics to `%LOCALAPPDATA%\Poe2BuildSync\Logs\tablet-analysis.jsonl`. Each line contains a UTC timestamp, run ID, tablet, event and details. Match the run ID across entries to inspect filter alternatives, missing filters, returned and verified counts, missing currency rates, cooldowns, retries and final coverage. The log rotates at 4 MiB and retains one previous file. Logs exclude seller names, listing IDs, trade URLs and raw responses.

## Single search and report controls

1. Choose **Quick sample** to request up to ten priced listings for the selected base and full remaining uses. To stay within trade query complexity limits, the sample uses up to 18 explicit filters, prioritizing modifiers specific to that tablet. The app verifies perfect rolls on the returned listings. The report shows the request count, rate-limit wait, market matches and locally verified offers. No saved Price Check samples are required.
2. Once the report finishes, use **Search trade** on any single or pair to request that combination directly. A pair requires both modifiers. Each action requests up to ten listings. The app checks the returned items against all legal singles and pairs locally and infers larger sets. Local checks do not represent separate trade queries.
3. Switch between **Singles**, **Pairs**, **Triples** and **Quadruples**. Expand **Evidence** to inspect the sample or component pairs. Comma-separated filter terms must all occur in the affix descriptions. Filtering leaves scores relative to the whole group.
4. Use **Pause** and **Resume** to keep the checkpoint. Leaving the report does not stop work. After an interruption, open the same base and choose **Resume**. **Cancel** retains the partial report. **Analyze again** creates a fresh run. **Retry failed searches** keeps successful searches and recomputes estimates. If a save fails, resolve the reported problem and reopen the dashboard.
5. Select **Refresh sample** to replace the sample with a fresh broad trade search. Targeted searches retain other collected evidence. **Last completed** remains available during refresh. Reports never expire. Saved offers can span different dates and may no longer be on sale. Historical evidence may include listings that have sold.
6. **Recalculate** uses the saved offers, current sample size and latest cached same-league exchange rates. To override one rate in the report's snapshot, enter a correction such as `Divine Orb=100` under **Run details and exchange rates** before recalculating. The calculation currency is Exalted Orbs. Without an exchange snapshot, Ex offers still work.
7. For an offline comparison, copy a non-unique English Tablet in the game and use **Evaluate clipboard**. The report lists recognized subsets separately. A perfect-roll reference is a comparison target. No discount is assumed for weaker rolls or fewer uses.

## Notifications and sharing

Windows displays a tray notification after a finished report is saved if more than 60 seconds elapsed from start to finish, including pauses and rate-limit waits. A report that finishes with failed searches includes the failure count. Canceling, importing and opening saved reports do not trigger a notification.

Choose **Export analysis** in a finished report and send the resulting `.tablet.json` file to another user. The file includes the league and base, original run times, rates, observations, sample prices, modifier lines and evidence counts. It excludes seller identifiers, trade listing IDs and worker checkpoints. Reports finished with errors retain the failed rows.

On the receiving computer, choose **Import analysis** on the Tablet dashboard. Select a saved file and the report opens immediately. Use the dashboard selector and **Open import** to reopen it later. Imported analyses are read-only and separate from your own results, including when both reports cover the same league and base. Opening them never contacts trade. Identical files are stored once. The receiver needs a compatible catalog and pricing version. Files over 32 MB are rejected. Only open files from people you trust. File validation checks structure and sample prices but cannot prove that the underlying offers were genuine.

## Interpretation

- Asking prices include other modifiers on the item. The sample median uses positive convertible prices, one cheapest offer per identifiable seller, without a minimum price. Missing rates, ambiguous quantities, empty searches and failures do not count as zero. A listing may contribute once to each matching search.
- The highest price in each group scores 100. Evidence quality and canonical affix IDs break ties. Small samples, dispersion above 3× and incomplete coverage lower quality. The manual sample always has partial coverage, so its evidence is Low. The score is not a probability.
- Pair factor compares the pair price with the higher single. The triple and quadruple estimates take a geometric mean of pair values. Missing pairs can use the higher single when both singles are priced. At least half the pairs must be observed and every affix must appear in an observed pair. Rare interactions may be missed. No extra premium is added. Incidental offers are counted separately. Validation partitions eligible incidental listings by ID before fitting and reports median absolute error and pairwise ordering agreement when comparisons exist.

## Integration and limits

[GGG developer documentation](https://www.pathofexile.com/developer/docs) lists Currency Exchange and limits public stash access to PoE1. It provides no documented PoE2 bulk listing search or authorization for unattended trade-site queries. Price Check uses the existing manual TradeMarket.CheckItem path, search gate, cooldown and rate-limit handling. Its numerical minimum filters can admit other rolls. Tablet Analysis checks explicit text against exact targets locally, with all lines required for hybrids and both targets required for a pair. Single-search mode performs one trade query per explicit action. Full scan uses the same trade client sequentially under the approval condition above. Pagination, backoff and provider failure handling were exercised with fixtures. Live responses, global cheapest-offer coverage and permission for a bulk feed remain unverified.

[PoE2DB's Tablet table](https://poe2db.tw/us/Tablet) corroborates eight bases and ten remaining uses. The supplied RePoE-6e752dda snapshot defines the groups, tags and target lines in Crafting/Tablets.json. Plans use the level 100 pool with at most two prefixes and two suffixes. The reference table has 90 modifier entries against 86 local entries. Four descriptions without a confirmed local mapping are listed under Unresolved. No eligibility or best roll was assumed for them. Ambiguous overlapping text is excluded. Negative internal values can display as positive reductions. The app uses its Exiled Exchange 2 index to identify each image. It caches the 108-pixel artwork from PoE2DB locally, falling back to the smaller GGG inventory icon if the larger file or a Windows WebP decoder is unavailable. A named fallback appears when unavailable.

## Storage and verification

The existing SQLite database is at `%LOCALAPPDATA%\Poe2BuildSync\crafting.db` (schema 8). Icon files are in the adjacent IconCache directory. Staged offers use a context-specific seller pseudonym and runs re-key it independently. No account names, whisper text, credentials or cookies are saved. A file lock guards worker ownership. SQLite enforces one active and one published run per context. Every committed snapshot includes the plan, rates, observations, search links and progress. Changed result rows and maxima commit alongside it. Publication replaces the prior pointer in the same transaction. Ranking uses unrounded prices and the stored evidence.

Run `dotnet build Poe2BuildSync.csproj` and `dotnet test Tests/Crafting.Tests.csproj`. TabletTests uses isolated SQLite files and simulated responses. TabletRender runs inside the existing WPF test and writes renders to the test output directory. It accepts optional local WebP or PNG fixtures named after the bases and makes no network requests. Physical touch input, a screen reader and in-game high-DPI behavior require separate device checks.

The requested grill-me-with-docs skill was absent. The local grill-with-docs, grilling and domain-modeling instructions informed the review. The implementation brief settled the fallback to local samples. Impeccable guided the square dashboard, visual hierarchy, keyboard states and rendered review.
