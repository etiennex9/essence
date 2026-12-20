# Essence.Web

A single page: a fullscreen map that zooms to the device's location and shows nearby stations with the current price of the
selected fuel. Clicking a station opens its details: current prices and their recent history. The fuel pump says which
station is worth going to near you, or on the way to a destination.

It's a standalone Blazor WebAssembly app. The page itself lives in the `Essence.UI` Razor class library, which the Android app
hosts too (see [Android](#android) below). The browser calls `Essence.Api` directly.

## How it's built

| Piece | Where |
|---|---|
| Map | [MapLibre GL JS](https://maplibre.org/) 6.11.2 (BSD-3), vendored in `Essence.UI/wwwroot/lib/maplibre-gl/`. Tiles and styles from [OpenFreeMap](https://openfreemap.org/) (OpenStreetMap data, no API key). |
| Map ↔ C# | `Essence.UI/wwwroot/js/essenceMap.js` owns the map and the marker DOM; `Services/MapInterop.cs` drives it and receives moves, clicks and Escape. It keeps what a pane covers as the map's padding (`essencePane.js` measures it), so the map's center, and what it centers or fits, are in the part left uncovered. |
| Page | `Pages/MapPage.razor`: fuel selector, toolbar, status, data loading, `?station=` and `?view=` navigation. It locates the user on load, or shows Montréal. |
| Loading | `Services/StationViewport.cs`: on each move, `/stations/nearby` around the center of the part of the map the pane leaves uncovered (radius to the corners, max 50 km and 100 stations; nothing below zoom 9), merged into a cache per fuel. |
| Markers | Callout pills (brand badge and price). Prices are tinted by tertile among the stations in view, the cheapest draws on top, and below zoom 12 a station whose price would overlap a cheaper one's shrinks to a brand-colored dot (`PillPlacement`); from 12 every station shows its price. A station closed now has a grey pill and a muted logo, and makes room for the open ones; the map draws its markers again when one in view opens or closes. Styles are in `wwwroot/css/essence.css`. |
| Details | `Components/StationDetails.razor` in `Pane.razor` (side panel from 768 px, bottom sheet below, at three sizes: its default one, expanded, or slim, shrunk to its header to see the map) and `PriceHistoryChart.razor` (stepped lines in plain SVG, and smooth averages). The chart draws the selected fuel; chips add the others, kept on the device (`Services/HistoryFuels.cs`, through `IPreferenceStore`). The *24 h average* chip (*7-day average* over 90 days, `Components/AverageChip.razor`) draws the trailing, time-weighted average of the selected fuel (of the first line when the station doesn't sell it) over its dimmed prices (`Services/HistoryAverage.cs`); off by default, kept on the device (`Services/ChartAverages.cs`). A mouse or a finger dragged along it picks a moment, snapped to the nearest price change or bend of an average (`wwwroot/js/essenceChart.js` says where the pointer is); a finger's stays once it lifts, until a tap elsewhere. |
| Hours | A station's hours come with it from the API (`hours`, on `/stations/nearby` and `/stations/{id}`). `Services/StationHoursView.cs` reads them against the app's `TimeProvider`, always in the station's time zone: open, closing soon (within 30 minutes), closed, open 24 hours or closed for now, the week in groups of days, and where they come from. The details say it on the line under the address (never in the header, whose height the slim sheet uses), warn on holidays, and list the week (`Components/StationHours.razor`); they show again when it changes. Favorites and the comparison keep the hours of when the station's details last loaded, for their rows. |
| Corrected hours | *These hours are wrong* (or *Add the hours*) under the week opens `Components/HoursEditor.razor`, a native modal `<dialog>`: each day closed or from one time to another, or open 24 hours (`Services/HoursDraft.cs` builds the rule). The correction is kept on the device (`Services/StationHoursOverrides.cs`, `localStorage` here) and wins everywhere: `StationHoursView.HoursOf` puts it in place of the server's hours, with "Your hours" as their source, and Best near you and the trip send the corrected stations as `ignoreHours`. With the server's OpenStreetMap application (`/client-config`), the editor and Settings link the user's own OpenStreetMap account (`Services/OsmAccount.cs`: OAuth 2 with PKCE, the token in `localStorage` under `essence.osm`, never on the server) in a window of its own (`wwwroot/js/essenceOsm.js`), which comes back to `wwwroot/osm-auth.html` and hands the code back through a `BroadcastChannel` (OpenStreetMap's `Cross-Origin-Opener-Policy` leaves that window no opener). Then *Also update OpenStreetMap* sends the hours (`Services/OsmEditor.cs`). To try it, register an application on OpenStreetMap's development server with `http://127.0.0.1:5173/osm-auth.html` among its redirect URIs (OpenStreetMap takes plain http for 127.0.0.1, not `localhost`), and open the app at <http://127.0.0.1:5173>, with that origin allowed by the API's CORS ([OpenStreetMap edits](../../docs/openstreetmap-edits.md)). |
| Favorites | The star in a station's details saves it on the device (`Services/FavoriteStations.cs`, through `IPreferenceStore`: `localStorage` here). The toolbar's star opens `Components/FavoritesPanel.razor`: the favorites, cheapest first for the selected fuel, each with a toggle to compare it, and *Compare all*. |
| Comparison | *Compare* in a station's details, or beside a favorite, adds it to the comparison (`Services/ComparedStations.cs`, also saved on the device, up to 8 stations: one per palette color, kept when others leave). The toolbar's chart button, with the count, opens `Components/ComparisonPanel.razor`: one line per station for the selected fuel, each removable; *Clear the comparison* empties it. By default each line is the station's average (24 h, or 7 days over 90 days; a station too new for one is drawn by its prices), and the rows put first the stations with a price now and an average over the period, cheapest on average, which each row shows (`HistoryAverage.Means`: over the time they all had a price, for those priced three quarters of the period), then the others by their price now; its chip turns that off, back to the prices and the cheapest now first, kept by `Services/ChartAverages.cs`. |
| Best near you | The toolbar's fuel pump locates the user again and opens `Components/BestPanel.razor`: the station worth going to once the gas burned there and back is counted, the closest, best value and cheapest, a few others that save, and what it was worked out for. The ranking is the API's (`/stations/best`); `Services/BestNearYou.cs` keeps the latest answer for the location, fuel and car, and refreshes it on its own timer when the next prices should be in. On the map, the pick and the closest are flagged and the stations not listed fade (`setEmphasis` in `essenceMap.js`); ranked stations outside the viewport's fetch are drawn too, and the map fits the user, the pick and the closest beside the pane. On phones, a chip under the toolbar shows the pick while no pane is open. Without a location, or with an approximate one, it can rank from the map's centre. |
| Best on the way | A destination turns Best near you into trip mode (`?view=trip`, same `BestPanel.razor`): the route on the map (dashed past where the range runs out, with the corridor stations were looked for in), where to stop, the pick with *Go via · Google Maps* (the station as a waypoint), and every station on the way. The ranking is the API's (`/trips/best`); `Services/TripState.cs` keeps the open trip and its plan in `sessionStorage` (`ISessionStore`), read on every load, so a tab Android discards while Google Maps navigates comes back to it. A trip is planned once, from where the user is; *Refresh* plans it again from there. On trips of 100 km or more, the range chip asks once for what the dashboard says is left, kept per car with its time. |
| Places | "Going somewhere?" in Best near you: Home, Work and other places saved on the device (`Services/SavedPlaces.cs`, `IPreferenceStore`, each with its address), one tap from a trip. The box opens the address search (`Components/PlacesPanel.razor`, `?view=places`, pushed over Best near you): from 3 characters, 300 ms after the last keystroke, the API's `/places/search` (`Services/PlaceSearch.cs`, which cancels the search on its way and keeps answers by what was typed); a place found starts a trip there, or sets Home, Work or another place. A press and hold on the map (a right-click on desktops) drops a pin, whose card (`Components/DroppedPin.razor`) shows its address (`/places/reverse`, `Services/PlaceAddresses.cs`) and offers Best on the way there or saving it, or says it's outside Québec; *Use the map centre as destination* does the same from the keyboard. Without the address search, pins show their coordinates and the rest works. On phones, the chip under the toolbar also offers *To Work*. |
| My cars | The car chip in Best near you's header opens `Components/MyCarsPanel.razor`: the cars set up on this device, each with its fuel, usual fill, consumption, spare km and longest detour (`Services/CarProfiles.cs`, in `IPreferenceStore`: no accounts). Until one is set up, a typical car (40 L at 8.5 L/100 km) on the map's fuel is used. Picking a car switches the map to its fuel, and the map's fuel updates the car being driven. |
| History requests | Each listed or compared station costs one `/stations/{id}/prices` request (all fuels, so switching fuel is free), kept 2 minutes by `Services/HistoryCache.cs`. It reaches one averaging window (a day, or a week over 90 days) before the period, so the averages start at the chart's left edge. |
| Text | `Resources/Strings.resx` (English) and `Strings.fr.resx`. The language follows the browser. Fuel names stay as the Régie publishes them. |
| Settings | The gear in the bottom-left corner opens `Components/SettingsPanel.razor` (`?view=settings&tab=…`), a pane like the lists, in three tabs: *Features* (My cars, the cards and memberships, the saved places and, in the Android app, the price alerts, each opened over it so Back returns to it), *App* (the Android app's server and widgets, and the OpenStreetMap account) and *About*, the version and the changelog, a month at a time as it scrolls (`Services/ReleaseNotes.cs`, `wwwroot/js/essenceSettings.js`). A newer build of the Android app shows above the tabs, and turns the gear into an *Update* pill. The files are under `release/`, written at build time ([Versions](../../docs/versions.md)). |
| Updates | `Services/UpdateCheck.cs` reads `release/release.json` again, every 10 minutes and when the page is shown, and compares its commit with the one the tab started with. Another release shows `Components/UpdatePrompt.razor`, an offer to reload, while the page is in use; the page reloads by itself once it's been out of sight for a minute, or as it's brought back from that. `essenceMap.js` saves the view, the user's dot, the fuel and the history flags in `sessionStorage`, so the reload reopens as the page was. |

Opening a station adds `?station=<id>` to the URL, so Back closes the pane and the link can be shared; a link opened cold
centers the map on that station. The favorites add `?view=favorites`, the comparison `?view=compare` and Best near you
`?view=best`; a station opened from them stacks on top, so Back returns to the list. My cars, `?view=cars`, stacks on top of
Best near you or of a trip the same way, and so does a trip, `?view=trip`, on top of Best near you. The URL holds no
coordinates: a `?view=trip` link opened in another tab shows Best near you.

On phones, a tap on the map shrinks the sheet to its header instead of closing it, and the trip or the station stays;
Escape and × close it, and so does dragging a slim sheet down. What the page centers or fits (a station, a trip, the user)
is centered again in the part left uncovered when the pane changes size, until the map is moved by hand or the page shows
something else.

## Run it

With the back end running (`docker compose up -d postgres migrate ingest api` from the repository root, and for trips the
routing and geocoding services: [Run it](../../docs/run-it.md)):

```bash
dotnet watch --project src/Essence.Web
```

It opens on <http://localhost:5173>, which is the API's default `CORS_ORIGIN`. The API address comes from
`wwwroot/appsettings.json` (`Api:BaseUrl`, `http://localhost:8080/` by default).

To see stations' hours at another moment, open it with `?now=` and a date and time with its offset, e.g.
<http://localhost:5173/?now=2026-11-11T21:15:00-05:00>: the app's `TimeProvider` (`SimulatedTime.cs`) starts there and
moves on with the real clock. It's there in a Debug build in the Development environment only, as with `dotnet watch`.
Which stations Best near you leaves out for being closed is the API's to say: start it with the same moment in
`Clock__Now` (see [Develop](../../docs/development.md)).

Geolocation only works in a secure context: `https://` or `http://localhost`. To try it on an Android phone over USB, forward
both ports and open `http://localhost:5173` in the phone's Chrome:

```bash
adb reverse tcp:5173 tcp:5173
```

```bash
adb reverse tcp:8080 tcp:8080
```

When location isn't available or allowed, the map shows Montréal.

## Docker

`docker compose up --build` serves the published app with nginx on <http://localhost:8081> (`WEB_PORT`). nginx also forwards
`/api/` to the Compose service `api` (port 8080), adding `X-Forwarded-For`, `-Proto` and `-Prefix` headers, so the browser
reaches the app and the API at one origin. Behind a reverse proxy on a private network, it takes the client's address from
the proxy's `X-Forwarded-For`.

The image is the same for every environment: at container start, `nginx/40-essence-config.sh` writes `appsettings.json` and
the app's Content-Security-Policy from these variables. The other security headers are in `nginx/headers.conf`
([Deploy](../../docs/deployment.md)).

| Variable | Default | |
|---|---|---|
| `ESSENCE_API_BASE_URL` | `/api/` | The API as the **browser** reaches it: a path on this origin, or a URL whose origin is in the API's `Cors:AllowedOrigins`. A URL's origin goes into the policy's `connect-src`. |
| `ESSENCE_MAP_STYLE_URL` | OpenFreeMap `positron` | MapLibre style for the light theme. Its origin goes into `connect-src`; a style whose tiles, sprites or glyphs are on other servers needs them in `ESSENCE_CSP_CONNECT_SRC`. |
| `ESSENCE_MAP_DARK_STYLE_URL` | OpenFreeMap `dark` | MapLibre style when the device prefers dark, the same way. |
| `ESSENCE_CSP` | `report` | `report` sends the policy as `Content-Security-Policy-Report-Only` (browsers only report, in their console, what it would block); `enforce` as `Content-Security-Policy`. Anything else stops the container. |
| `ESSENCE_CSP_CONNECT_SRC` | none | More `connect-src` sources, separated by spaces: OpenStreetMap's development server, or a map style's other servers. |

## Brand logos

Stations show a brand-colored monogram (E, PC, S…). To use a real logo, add `src/Essence.UI/wwwroot/brands/{slug}.svg` and
add the slug to `LogoSlugs` in `Services/BrandCatalog.cs` (listed so missing files are never requested). The slug is the
brand lowercased, without accents, with dashes: `Petro-Canada` → `petro-canada`, `Nutrinor Énergies` → `nutrinor-energies`.
Brand logos are trademarks; make sure you're allowed to use them. Colors for the biggest brands are in the same file.

## Android

The Android app, [src/Essence.Mobile](../Essence.Mobile/README.md), hosts the same `Essence.UI` in a MAUI `BlazorWebView`. Its
README says how to run it on a phone and how it's released.
