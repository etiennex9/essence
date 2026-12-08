# Position corrections

[Essence](../README.md) › [Documentation](README.md)

A few of the Régie's points are wrong: the station is drawn a few hundred metres away (the right street at another
house number, or the town's centre), and once in another town, 21.7 km off. An audit in November 2026 confirmed 13 of
the 2,473 stations, 163 m to 21.7 km off, with no shift common to them: each is a geocoding mistake of its own. The
marker, the directions, Best near you's and Best on the way's distances and the hours' matching would all follow the
wrong point. So a station whose point is known to be off gets a reviewed correction in
[curated-positions.json](../src/Essence.Data/curated-positions.json), shipped in `Essence.Data` so that the API and the
ingest read the same ones (`PositionCorrections`). The database keeps the Régie's point as it is. The file started with
all 13. The daily check below finds 3 of them (Saint-Fulgence, boulevard Newman in Montréal, chemin Ridge in
Saint-Bernard-de-Lacolle). The 10 others were added by hand from the audit: each rests on two positions more than 150 m
from the Régie's point, within 75 m of each other but for one, and not always on two the check counts; their `note`
says which:

- 5 have an OpenStreetMap element without a house number (Sainte-Jeanne-d'Arc, Roxton Pond, Papineauville) or with
  another address (Saint-Camille-de-Lellis, Mansfield-et-Pontefract), next to Photon's house, building or shop at the
  station's address.
- 2 rest on an address Photon interpolates (a street's range), which the check never counts: Baie-Trinité and chemin
  du Clocher in Saint-Jean-sur-Richelieu, whose element has no address either.
- New Richmond's element has the station's address, but the other position is a bus stop named after the station,
  none of the check's kinds (Photon has no house at no. 132).
- Costco Drummondville's postal code in the feed (J2C 8N1) isn't Costco's (J2C 0P6). Costco's locator and the
  warehouse at no. 105 (Photon) agree within 50 m, and the gas bar on OpenStreetMap is 78 m from Costco's point: the
  correction is the gas bar's own point, where the pumps are, not a mean.
- 2900 rue Lenoir ouest in Laval: OpenStreetMap's Ultramar and Ultramar's locator (at 4150 A boulevard Chomedey) are
  105 m apart, on the corner lot of the two streets, past the check's 75 m; accepted in review, at OpenStreetMap's
  point.

In December 2026 the Régie fixed Sainte-Jeanne-d'Arc and Baie-Trinité (its points are now within 35 m of the
corrected ones): both corrections expired and were taken out. Two of the daily check's candidates were added after
review: the Filgo on rue des Prairies in Trois-Rivières, 192 m off, and the Filgo in Témiscouata-sur-le-Lac, 166 m
off, whose address is 274 boulevard Phil-Latulippe, not the feed's 274-B rue Michaud.

- **Where it applies.** The API's snapshot of the stations puts a corrected station at the corrected point, and every
  answer gives that point: `/stations`, `/stations/{id}` (the details, and the Google Maps directions built from them),
  `/stations/nearby` (the map: which stations are within the radius, and how far, is worked out from it),
  `/stations/best` and `/trips/best` (distances, roads and arrival times, so the hours on arrival too) and
  `/prices/current`, and so the favorites and the widgets; a station's hours are read in the time zone of the corrected
  point. The ingest matches the hours sources against the corrected point too, from the first re-match after a start
  (and Shell's details are asked near it from its next weekly run).
- **Expiry.** A correction applies only while the Régie's point is within 50 m of the one it was reviewed against
  (`feedLatitude`, `feedLongitude`) and more than 50 m from the corrected one. Once the Régie moves its point (it fixed
  it, or changed it), the correction expires by itself, the Régie's point is used again, and it's logged (once by the
  API, at each daily check by the ingest) to be taken out of the file. A station whose address or postal code changes
  has another natural key: the correction no longer finds it (`station gone`).
- **No 304 hides them.** A new image can bring new corrections with no new import: the API counts the corrections that
  apply as data, like the hours, so after a start, and once they change, a client with the feed's version from before
  gets the full answer rather than a 304, until the next import.
- **Finding the stations to review.** Once a day at 05:30, Québec time (after the hours sources' night), and a minute
  after each start, the ingest compares each station's point with independent kinds of position, all within 30 km of it
  and at its address, the house number **and** the postal code (a postal code alone covers villages kilometres apart):
  - `osm`: an OpenStreetMap fuel element of the station's brand, or of none, with its `addr:housenumber` and
    `addr:postcode`, from the last Overpass download;
  - `locator`: a brand's locator record: the store whose number the station's name carries ("Couche-Tard #1268" is
    Circle K's 6001268, wherever it is), or a store of its brand at its address;
  - `photon`: for the few stations with one of those more than 150 m away, the address search's answers for the
    station's address (`Positions:GeocodingUrl`, the deployment's own Photon): a place of OpenStreetMap's at its house
    number, with its postal code or in its town (an address, a building, the station's shop or restaurant), never an
    interpolated number (a street's range) nor a fuel element, which is `osm` already.

  A station is a candidate when two positions of different kinds agree within 75 m, both more than 150 m from the
  Régie's point, and nothing is at that point: no position of the station, and no OpenStreetMap element or locator
  record of its brand, within 75 m. The point proposed is the mean of the positions that agree. Single sources are
  wrong too often to count (Ultramar's locator in 10 of the 12 stations it put far off, Circle K's in 9 of 10, Photon in
  28 of 46), and nothing moves a station until a person approves it. Nothing is fetched but Photon's answers, a few
  dozen a day: the other positions come from the hours sources' last downloads (`/data/hours`). Without Photon
  (`Positions:GeocodingUrl` empty, or the container not running), `osm` and `locator` are compared alone. The
  candidates replace the last run's in `position_candidates`; stations whose correction applies are left out.
- **Reviewing.** `GET /api/stations/positions` lists the `corrections`, each with its station, the Régie's point now
  (`feed`), the corrected one, how far apart and its `state` (`applied`, `expired` or `station gone`), and the
  `candidates`, farthest first, each with its `evidence` (the kind, the element or the store, its point and distance from
  the Régie's) and the `entry` to paste into the file. Check the evidence on OpenStreetMap (the element's page) and on
  the brand's locator. **Never take a position from Google Maps or Street View**: their terms forbid it.
- **Adding an entry.** Paste the candidate's `entry` into `corrections` in `src/Essence.Data/curated-positions.json`,
  with `reviewed` the day you checked it:

  ```json
  {
    "naturalKey": "1918 boul. tadoussac, saint-fulgence|G0V1S0",
    "latitude": 48.443208,
    "longitude": -70.709135,
    "feedLatitude": 48.458942,
    "feedLongitude": -71.003062,
    "reviewed": "2026-11-14",
    "note": "OpenStreetMap way/549635443 and the address node/1266988689 (Photon) agree within 39 m, 21748 m from the Régie's point."
  }
  ```

  `naturalKey` is the station's `natural_key`, `latitude` and `longitude` where it is, `feedLatitude` and
  `feedLongitude` the Régie's point it was reviewed against, and `note` the evidence, by element and store ids, never a
  person's name. A station that the check can't find but that two independent positions place elsewhere (its
  OpenStreetMap element has no address, say) is added the same way, with that evidence in the note. A test reads the
  file: an entry that can't be read (a field missing, a point outside Québec, a corrected point within 50 m of the
  Régie's, a second entry for a station) fails it, and in a running app it's left out with a warning (`warnings` in
  `/stations/positions`). The new image applies the entry at its start.
- **Sending the list to the Régie.** The fix belongs at the source. The applied `corrections` of
  `/stations/positions` give each station's name, address, the Régie's point and where the station is, with the
  evidence: what the Régie needs to fix them, sent through its site (regieessencequebec.ca). Once it moves a point, the
  correction expires by itself and can be taken out of the file.
