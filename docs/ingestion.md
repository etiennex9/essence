# How ingestion works

[Essence](../README.md) › [Documentation](README.md)

- **Schedule.** Files are generated at :00:01, :05:01, … UTC and reach the CDN 40–90 s later. The worker expects the next file
  at the last `generated_at` + 5 min and opens a polling window after a learned delay (20th percentile of the last 50 delays,
  clamped to 20–120 s, 40 s at first). In the window it polls every 10 s; after 3 min without a new file it polls every 60 s until
  the next window. After an import it sleeps until the next window. Every poll time gets ±2 s of jitter.
- **Fetch.** Conditional GET with the ETag of the newest imported file. A response is discarded if its `generated_at` is not newer
  than the last import (the CDN flip-flops between edges) or if its SHA-256 matches the last import.
- **Backfill.** Each version is also published as `https://regieessencequebec.ca/data/stations-{generated_at:yyyyMMddHHmmss}.xlsx`
  (the feed's `excel_url`), and those files stay online for about an hour. When a new version arrives more than one slot after
  the last import (after a restart, an outage or a hung request), the worker first imports the missed slots from their xlsx,
  oldest first, then the new version. There is no directory listing, so it guesses each name: the slot time with seconds `01`,
  then `00`, then `02`. Slots older than `Backfill:MaxAge` (70 min) aren't requested; the log says how many were lost.
  Backfilled imports have `source = 'xlsx'` and no delay, so they don't affect the learned delay.
- **Archive.** Each new file is saved as received (gzipped JSON, or xlsx) to
  `/data/archive/yyyy/MM/dd/stations-{generated_at}.geojson.gz` (or `.xlsx`) before it is imported. Files older than 30 days are deleted once a day.
- **Import.** One transaction, guarded by a PostgreSQL advisory lock: the current stations and prices are loaded, diffed in memory,
  and only the changes are written. The effective time of every change is the file's `generated_at`.
  A failed import is rolled back, recorded as a `failed` row in `imports` and retried on the next poll; after 3 failures the file
  is skipped (it stays in the archive).

## Data rules

- Stations have no ID in the feed. Their identity is `natural_key`: the address (trimmed, whitespace collapsed, lowercase,
  accents removed) and the postal code (uppercase, no spaces). A changed address therefore shows up as a new station.
- Edited station fields overwrite the row and are logged in `station_changes`. A station missing from the file is deactivated
  and its prices closed; if it comes back it is reactivated (logged as `is_active`).
- Prices are cents per litre (`numeric(5,1)`), null when unavailable. `price_history` gets a row only when a price or its
  availability changes; `current_prices` mirrors the open rows.
- Coordinates of 0,0 become null; the others are kept as the feed gives them, even the few known to be off, which the API
  and the hours' matching correct instead ([Position corrections](position-corrections.md)). An empty or "Aucun" brand becomes null. An unparsable price skips that one price (its current
  value is kept) and counts as a warning in the import.
- The xlsx has the same data in another shape, with two gaps. It has no status column, so a backfill keeps the stored status
  (a brand-new station gets "En opération", the only status ever seen). And "N/D" means either "unavailable" or "not sold":
  it marks the fuel unavailable if the station currently has a price for it, and is ignored otherwise. With these rules the xlsx
  and the JSON of the same version produce no changes against each other.
