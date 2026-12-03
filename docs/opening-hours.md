# Opening hours

[Essence](../README.md) › [Documentation](README.md)

The feed says every station is "En opération", so whether one is open has to come from its hours. A second worker in the
ingest (`src/Essence.Ingest/Hours`) fetches them from the brands and OpenStreetMap, matches them to the feed's stations,
and keeps one row per station and source. Every source's hours are put in OpenStreetMap's `opening_hours`, made
canonical by `Essence.Hours` (`Mo-Fr 06:00-21:30; Sa-Su 06:00-20:30`); hours a source writes in a way that can't be read
for sure leave that station out, with a warning in the log, rather than being guessed. The API serves one source's hours
per station (see [Which hours show](#which-hours-show)), and the app shows them.

## Sources

| Source | What it fetches | Matched to |
|---|---|---|
| `costco` | Costco's warehouse locator (`costco.ca/AjaxWarehouseBrowseLookupView`), asked from Montréal and from Québec City, each answering its 50 nearest warehouses: the gas bars' hours (`gasStationHours`) of the Québec warehouses that have one. | The feed's Costco stations within 600 m: the feed's point and the locator's can be 540 m apart, the gas bar being away from the warehouse. Or within 10 km at the same house number and postal code. |
| `curated` | [curated-hours.json](../src/Essence.Ingest/Hours/curated-hours.json), shipped in the image: rules written by hand, each with the day it was checked and where. | A brand's rule: every station of the brand. A station's: its address and postal code, as in the feed. It beats the brand's. |
| `ultramar` | Ultramar's locator on journie.ca (`/ultramar/api/locations/nearest`), one request for all of Canada's ~620 stations: each station's week (`siteRegularHours`, `siteTwentyFourSeven`) and its services', the forecourt's first, and whether it's closed for now. | The feed's Ultramar stations within 150 m (326 of 356 on 2026-11-13), or within 10 km at the same house number and postal code (12 more on 2026-11-15: Ultramar's point 165 m to 8.9 km off for 10 of them, the feed's for one, and which of Havre-Aubert's two, 2.7 km apart, can't be told). |
| `circlek` | Circle K's store locator (`api.circlek.com/us/ngrp-store-locator/v1/stations`), asked about Québec's west and east: Couche-Tard's ~605 Québec stores, each with its store's hours (`openingHours`: `alwaysOpen`, or each day's `open` and `close`). | Only the station whose feed name carries the store's number: "Couche-Tard #140" is the store 6000140, whatever the station's brand and however far (467 of the 473 stations named so on 2026-11-13, 8 of them 336 to 716 m away; the other 6 stores weren't in the locator). Never by distance: the store nearest a station is another station's 74 % of the time. |
| `shell` | Shell's locator (`shellgsllocator.geoapp.me/api/v2/locations`): its lists of Québec's ~400 stations (`within_bounds`, a cluster listed in turn until it gives stations), then the details (`forecourt_opening_hours`, else `opening_hours`; `open_status`) of only those within 150 m of a feed Shell station, and, for the 14 feed Shell stations with none there, those within 10 km at the station's house number and postal code as the list gives them (a few a week). | The feed's Shell stations within 150 m (371 of 391 on 2026-11-13), or within 10 km at the same house number and postal code. |
| `osm` | OpenStreetMap, from an Overpass server: every `amenity=fuel` element in Québec (~2,860), with its tags and point (`out tags center`), never who mapped it. Each is a record, hours or not (~184 have `opening_hours`), so a station knows which element to edit. | The feed's stations of the element's brand (`brand`, else `operator`, else `name`) within 150 m, Costco's within 600 m, or within 10 km at the same house number and postal code (1,765 elements on 2026-11-13, 134 of them with hours). Then, without its hours, an element of another brand or none that's on a station still without one (351 more, see [Matching](#matching)). |
| `crevier` (plugin) | Crevier's stations on Parkland's journie.ca locator (`brand=Crevier`, the same API as Ultramar's), one request: ~80, 79 in Québec, each with its forecourt's week. 69 are read on 2026-11-24; the other 10 have a day "00:00" to "12:00", what the locator gives when it doesn't say. | The feed's Crevier stations within 150 m, or within 10 km at the same house number and postal code. |
| `harnois` (plugin) | Harnois Énergies' locator (`harnoisenergies.com/fr/wp-json/mxo-stationlocator/v1/stores`), one request: ~410 Québec stations (Harnois, Pétro-T and the Esso stations it supplies). It gives no hours, only a "24hrs" service, so the 81 stations with it get `24/7` and the others none. | The feed's stations of the record's brand (Harnois, Pétro-T as Harnois, Esso) within 150 m, or within 10 km at the same house number and postal code. |

The `(plugin)` sources aren't code: each is a spec of a few lines (a name, a label, a URL, a few hints at most) read by
one generic engine that finds the records and their fields, and reads hours in a dozen shapes and as people write
them, in French or English. They run like the others (schedule, retries, cache, re-match, gate, alerts). The specs ship
in [src/Essence.Ingest/Hours/Plugins](../src/Essence.Ingest/Hours/Plugins), and more can be dropped in the server's
`/data/hours-plugins` (`Hours:PluginsPath`) without a new image: see [its README](../src/Essence.Ingest/Hours/Plugins/README.md),
and try a spec with `docker compose exec ingest dotnet Essence.Ingest.dll --try-hours-plugin <spec.json | name>`. A
server's spec that can't be read is logged and not run, and while it's there no source's hours are removed; a spec
whose URL, filters or hints changed runs as the ingest starts, its old download no longer matched again, and that run
is gated as a new source's (the spec of each good run is kept in `hours_sources.good_spec`), so a spec narrowed on
purpose isn't rejected for matching fewer stations.

- **Costco's terms of use ban automated collection.** The owner accepted that risk at two requests a week, one per point.
  A request isn't repeated within a run (`Hours:RetryCount` 0), and a run that fails stops at the request that failed,
  to be tried again later: a week without failures makes two requests, and while the locator fails, each retry (see
  [When](#when)) makes at most two more. Its holiday hours (`upcomingHolidays`) are the warehouse's, and whether the gas bar follows
  them isn't known, so they're ignored for now. The curated rule (the same hours at all 18 Québec warehouses, checked
  2026-11-11 and confirmed for Laval) serves when the locator can't be had: it's a source of its own, so a Costco station
  has both rows, and which one counts is the API's choice.
- **The other brands' terms, and their requests.** Each source runs once a week (see [When](#when)), its requests a few
  seconds apart (`Hours:MinPause` 2 s to `Hours:MaxPause` 3 s, drawn at random), and none is repeated within a run except
  as said here. Petro-Canada's, Esso's and Canadian Tire's locators are behind bot protection, which isn't worked
  around: their stations get OpenStreetMap's hours, or none.
  - `ultramar`: one request a week. journie.ca's robots.txt allows everything. A station is closed for now when its
    forecourt is (`serviceStatus` "temporary closure"), or the station is (`siteStatus`) and has no forecourt. But the
    forecourt's status says little: in November 2026 it was "active" at every Québec station, the 7 whose `siteStatus`
    (and store) said "temporary closure" included, and of the two of those the feed has, one's prices kept moving while
    the other's hadn't moved in a month. So a station closed for now whose forecourt is active is left out, with a
    warning, rather than taken either way: it gets another source's hours (OpenStreetMap's), or none. A station said to
    be open 24 hours whose days say otherwise, or whose days are "00:00" to "12:00" (what the locator gives on days it
    doesn't say, the weekend of a station open 6 to 18 on weekdays), is left out too: which is right can't be told.
  - `circlek`: two requests a week. Circle K's terms say nothing about automated use. Its hours are the store's: an
    Ultramar's or a Shell's hours outrank them where both match one station (see [Which hours show](#which-hours-show)). A store that
    gives no hours, or not every day's, is left out.
  - `shell`: about 22 lists and 375 details a week, one every 2 to 3 s, so a run takes about 17 minutes. A detail that
    fails (an error, no answer in time, a body that isn't a station's) is asked again once, after the pause; failing
    twice, its station is left out with a warning, like a station gone from the locator (404), so one broken record
    can't keep the run failing, and retried, week after week. 3 details failing one after the other fail the run (the
    locator is down, or refusing it): asking on would only hammer it. Shell's terms say nothing about automated use. A
    station's days are ranges (`["Mon", "Thu"]`, `["Sat", "Sun"]`).
  - `osm`: one query a week (`Hours:Osm:Query`, about a minute of the server's time; `Hours:Osm:RequestTimeout` 4 min),
    to the next server in `Hours:Osm:Endpoints` when one is busy (a 504, an error in its answer), too slow, or answers no
    elements at all (a server without its areas, or rebuilding them, answers so: Québec never has no station). Overpass
    answers 406 to a generic User-Agent, so `Hours:UserAgent` is sent. **OpenStreetMap's data is © OpenStreetMap
    contributors, under the [ODbL](https://www.openstreetmap.org/copyright)**: where the app shows these hours, their
    source line says OpenStreetMap ("OpenStreetMap, checked 2025") and links the element. Hours that can't be read for
    sure, even leniently, leave the element's record without them (a warning in the log). When the hours were checked
    is `check_date:opening_hours`, else `check_date`; an element's last edit isn't a check.

## When

Each source runs once every 7 days, at a minute drawn at random in that night's 01:00–05:00 (Québec time,
the window an hour shorter or longer on the nights the clocks change), drawn again each week. After a start, a source
that never succeeded runs a minute after the one before it, and `curated` runs on every start, so a new image's rules
are in at once. A failed or rejected run is tried again after 15 minutes, then 1 hour, then every 6 hours until one
succeeds.

## Matching

A station's own rule comes first, then Couche-Tard's stores by the number in the station's name (whatever
the station's brand; a number two stations carry matches neither), then the records with a point (by distance, then by
address), then a brand's rule for the brand's stations left, and last, for OpenStreetMap only, an element of another
brand on a station (by location).

- **By distance.** A record with a point only ever matches stations of its own brand (folded: "Pétro-Canada" and
  "Petro Canada" are one; Esso and Mobil are one, Couche-Tard and Circle K too, and R.L. and the names OpenStreetMap
  gives its stations, "Petroles RL" and Rezzo), and a Costco record, whatever its source, within 600 m. A match by
  distance is confirmed when the postal codes or the house numbers agree (Drummondville's two points, 540 m apart,
  have other postal codes but the same number). Pairs are taken one to one, the confirmed first, then the closest, and
  a pair that isn't confirmed is left out when the same record is within reach of another station, or the same
  station within reach of another record with other hours: which is which can't be told then.
- **By address.** A record and a station of the same brand both left free then match when the house number **and** the
  postal code agree, up to 10 km apart: one of the two points is off. Ultramar's locator puts 10 stations 165 m to
  8.9 km from where they are (Warwick's the furthest), and the feed draws a few stations a street or a
  village away (Papineauville's Ultramar about 400 m from where the locator and OpenStreetMap put it). A postal code alone is never enough: a rural one covers villages kilometres apart. A record at the
  address of two stations, or a station with two such records, matches neither.
- **By location.** OpenStreetMap is often years out of date: of the elements by stations it didn't match in November
  2026, a third were last edited in 2020 or before, many still under a brand the station no longer has (Saguenay's
  Nutrinor stations are Sonic's there). So a station still without an element gets its nearest one of another brand,
  or none, when it's within 50 m, no other feed station (of any brand, matched or not) is within 150 m of the element,
  and no other free element is within 50 m of the station. The element's hours aren't taken, its brand suggesting
  they're as old: the row (`location`, never confirmed, no rule) only says which element a correction made in the app
  goes to, and the details say so (`osmBrandDiffers`, with the brand read there, `osmBrand`), for the editor to offer
  the station's brand with the hours.
  Nutrinor Chicoutimi on boulevard Saint-Paul stays without one: its element is 62 m away, and 54 m from the
  Petro-Canada next door.

## Checks

A run whose source gives no records, or that matches fewer stations than 80 % of the last good run, is
rejected: nothing is written, and the last good hours keep serving. The stations matched by location only don't
count, on either side: they carry no hours, and elements that lost their brands (a changed query, a broken answer)
would otherwise match by location what they matched by brand, and pass. `curated` is taken as written instead, fewer
rules or none included (a rule taken out of the file takes its rows with it), unless one of its rules is left out (it
can't be read, or it's there twice): then the whole file is rejected until it's fixed, and the rules before it keep
serving.

## The last downloads

Each source's last good download is kept in `/data/hours/<source>/` (`latest.raw`, the one
before as `previous.raw`, and `meta.json` with its version and when it was fetched), cut down to the fields read:
nobody's name or phone number (for OpenStreetMap, neither who mapped an element nor an operator or a name that's no
feed station's brand, which can be a person's). Every hour, when the feed's stations changed, they're matched again
without asking the sources, so a station added or moved gets its hours within the hour (Shell's only from the stations
whose details the last run asked for). Only the download whose rows are serving is matched again: one left older on
disk (keeping the newer one failed) waits for the next run.

## Tables

`station_hours` has one row per station and source: the rule (null when a source has the place but not its
hours, or doesn't give them), the source's id for the place and a link, the brand it writes for the place
(`source_brand`: OpenStreetMap's `brand`, else `operator`, else `name`, only when a feed station has that brand, so
never a name of the place's own), how it was matched (`natural_key`, `store_number`, `distance`, `address`, `brand` or
`location`) and how far, whether that's confirmed, whether the source says it's closed for now, when the source says
it was checked, and when it was fetched. `hours_imports` logs
each source's runs (`matched` leaving out the matches by location only): `succeeded`, `unchanged`, `rematched`
(matched again from the last download because the stations changed: nothing was fetched, so it's no success),
`rejected`, `failed` or `disabled` (see [Turning a source off](#turning-a-source-off)), with the version of the download (its SHA-256), its
counts and the error. The feed's `imports` is left alone: what reads it takes every success there for a version of the
feed.

## Turning a source off

On a start, the rows of a source that has run but is now off (`Hours:<Source>:Enabled`
`false`) or gone from the image are removed, since nothing refreshes them any more, and a `disabled` run is logged:
the source is no longer listed in `/hours/sources` or checked by `/health`. Turned on again, it starts over, as a new
source, and runs soon after the start. `Hours:Enabled` `false` only stops the worker: the rows stay as they are,
and go stale.

## Health

`/hours/sources` says how each source is going, and how many stations it has hours for (an OpenStreetMap
element without them, or matched by location, isn't counted); `/health`'s `hours` check is `Degraded` when a source
that has run has had no success in `Health:HoursStaleAfterDays` (21) days, or none ever. Its hours still show then,
but are stale. `/health/sources` fails a source after 3 failed or rejected runs in a row, for a monitor to alert on
([Alerts](alerts.md)).

## Which hours show

The API keeps each station's chosen hours with its snapshot of the stations (`HoursPrecedence`
in `src/Essence.Ranking`): Costco's own, then `curated`, then Ultramar's and Shell's forecourts' (`ultramar`,
`shell`), then Couche-Tard's stores' (`circlek`: a Couche-Tard that sells Shell's gas shows the pumps' hours), then
the brands' plugins (`crevier`, `harnois`), then OpenStreetMap's (`osm`, confirmed matches first), then open data's
plugins. That's each source's rank (Costco 10, `curated` 20, Ultramar 30, Shell 31, Couche-Tard 40, a brand's plugin
50 unless its spec says, OpenStreetMap 60, open data 80, a source known from nowhere 90), stored with its kind and label
in `hours_sources` by the ingest on each start: the API ranks and names the sources by it, and falls back to the same
ranks for the sources in code when the table has none. A stale source comes after every fresh one, so a stale Costco gives
way to the curated rule; `curated` never goes stale. A row without a rule, or with one that can't be read, doesn't
count. The hours are `trusted` when they're a brand's (plugins included) or Essence's from a fresh source: only those
will ever leave a closed station out of Best near you. OpenStreetMap's, open data's, and a stale source's, are only
shown; the app names the source by its label (`sourceLabel`: "Crevier", "Harnois Énergies") and knows its kind
(`sourceKind`: `brand`, `curated`, `osm` or `open-data`), so open data's hours are named as theirs in the editor. The snapshot is loaded
again when an hours run changed rows (`succeeded`, `rematched`, `disabled` with rows removed), when a success makes a
stale source count again (`unchanged`), and when a source goes stale.

## In the app

The hours are read in the station's own time zone (Eastern, or Atlantic on the Îles-de-la-Madeleine),
never the device's. A station's details say "Open until 9:30 p.m." (amber in its last 30 minutes), "Closed · opens
6:00 a.m.", "Open 24 hours" or "Temporarily closed" on the line under its address, warn when a holiday's hours may
differ, and list the week with where the hours come from, or "Hours unknown". Under them, **Check the hours on Google
Maps** is a plain link to the station there (its brand, else its name, and its address): Google's terms forbid keeping
its hours or using them with a map that isn't Google's, so they never come back into Essence. The map's pill of a station closed now is
grey, and gets room for its price after the open ones; Favorites and the comparison say "Closed", or "Closes 9:30 p.m."
in its last 30 minutes, and the Favorites widget says when a favorite closes within 90 minutes of its refresh, or that
it's closed.

## On arrival

Best near you and Best on the way check each station's hours when the driver would get there: now
plus the drive there (`etaMin`, or `toMin` from a trip's start). A station whose hours are `trusted` and say it's closed
then, or closed for now, is left out before the ranking, so the closest (or the first on the way) that savings are
counted against is one that's open (the stations likely closed don't count among the closest measured by road); hours that aren't trusted, unknown ones, a holiday whose hours the
rule doesn't state, and stations the device corrected (`ignoreHours`) are never left out, and when every station would
be, none is. The pane then says so in one muted line at its end ("Costco left out: closed by the time you'd get there
(closes 9:30 p.m.)"), for at most 2 of them, only those cheaper than the pick. A station that closes within 30 minutes
of the arrival keeps its place, with "· Closes 9:30 p.m." on the hero's address line, "Closes at 9:30 p.m., about 8 min
after you get there." before why it's shown, and a "Closes 9:30 p.m." tag on its rows and tiles; one closed then (only
when nothing could be left out) says "Closed by the time you get there" in amber instead of its saving. Before going to
either, Go and the details' Directions ask first ("Costco closes at 9:30 p.m. You'd get there around 9:22 p.m."), with
Go anyway as the real link. The arrival is worked out again at each render, and the pane renders again when time
moves a shown station to closing soon or closed, so a plan kept in the tab doesn't go stale; the details use Best's ETA when they were opened from it, or the straight line's estimate. The Best near a place
and frequent route widgets say when the pick closes or that it's closed when you get there, as the Favorites widget does.

## Corrections on the device

Under a station's hours, **These hours are wrong** (or **Add the hours**, when they're
unknown) opens an editor: each day closed or open from one time to another (a closing time earlier than the opening is
the next day's; the same time twice, all day), or **Open 24 hours**, starting from the hours shown. Saved, the hours
are kept on the device (`essence.hours`, per server, as favorites are: a station's id is its row in that server's
database), and **the device's hours always win**: the details ("Your hours" as their source), the map's pill,
Favorites and the comparison, Best's arrival texts and the Go links' warning, and the widgets go by them. Best near you
and Best on the way send the corrected stations' ids as `ignoreHours` (the latest 50), so the server never leaves out
one the user says is open, and check the arrival on the device with the user's hours: one they say will be closed
then shows so (in amber, and Go asks first), as a closed station the server couldn't leave out does. Saving or undoing a
correction asks Best again (in the background) and plans an open trip again. **Use the station's hours** forgets it.

## Sending the correction to OpenStreetMap

With the deployment's OpenStreetMap application set (`Osm:ClientId`, see
[OpenStreetMap edits](openstreetmap-edits.md)), the editor and Settings offer to link the user's **own** OpenStreetMap
account: OpenStreetMap's rules want edits from the person who makes them, so there's no shared account. The link is
OAuth 2 with PKCE, from the app itself (a window of its own on the web, a browser tab on Android), and the token stays
on the device (localStorage on the web, Android's secure storage, left out of its backups): the Essence server never
sees it, and there are still no Essence accounts. Once linked, and when the station was matched to an OpenStreetMap
node or way (`osmElement`), **Also update OpenStreetMap** sends the hours on Save: the element as it is now, a changeset
(`created_by=Essence <version>`, the comment "Update opening hours of `<name>`", and `source=survey` only when **I
checked these at the station** is ticked), the element with only `opening_hours` and `check_date:opening_hours` (today,
in the station's zone) changed, every other tag as it was, then the changeset closed, which happens whatever went wrong
once it was open. A version conflict (someone edited it meanwhile) fetches it again and tries once more. The app then
says "Sent to OpenStreetMap" with a link to the changeset, or OpenStreetMap's reason; the correction stays saved on the
device either way. **A brand's hours are never sent on their own:** hours equal to the ones shown from a brand (or
Essence's own) leave the box unticked, and can't be sent until the user says they checked them at the station; equal to
OpenStreetMap's own, sending only says when they were checked, so the box starts unticked. Under the boxes, the editor
says to send only what the user knows first-hand: OpenStreetMap takes neither Google Maps nor Street View as a source,
and the details link to Google Maps. The editor names the
element the hours go to, as OpenStreetMap has it now ("OpenStreetMap: Dépanneur Sonic", its name, else its brand, read
without the token; nothing is said when it can't be read). For an element matched by location only
(`osmBrandDiffers`), it also offers **Also set its brand to `<brand>`**, saying what OpenStreetMap says now: unticked,
and only for what the user knows first-hand, as OpenStreetMap takes neither Google Maps nor Street View as a source.
A station without a brand gets no offer, the feed's "Indépendant" included: OpenStreetMap's `brand` is a chain's.
Ticked, the same edit sets `brand` to the station's, removes `brand:wikidata` and `brand:wikipedia` (they'd describe
the old brand), and sets `name` to it only when the name was the old brand's (accents, case and punctuation aside), so
a name of its own stays. The old brand is the element's `brand`, else, on an element without one, the brand the last
run read on it (`osmBrand`): many older elements are only `name=Sonic`, which becomes the new brand too, while
"Dépanneur Sonic", read as no brand, stays; the note then says "OpenStreetMap names it Sonic". The comment becomes
"Update opening hours and brand of `<name>`", and a version conflict does it all again on the newer version. Nothing
changes when OpenStreetMap already says the station's brand. The brand goes
only with the hours, never on its own: hours the box leaves unticked leave it unticked too. It isn't kept on the
device, only the hours are. A relation isn't edited
(the editor links to OpenStreetMap's own editor instead), and a station without an element gets **Add it on
OpenStreetMap**, a link to the map at that spot: the app never creates one, to avoid duplicates. Other devices get the
fix at the next weekly OpenStreetMap run, where no brand's hours outrank it.
