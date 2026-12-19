# Configuration

[Essence](../README.md) › [Documentation](README.md)

Every setting can be overridden with environment variables (`Section__Key`).

| Setting | Default | |
|---|---|---|
| `Feed:Url` | the Régie URL | |
| `Feed:PublishInterval` | `00:05:00` | |
| `Feed:InitialDelay` / `MinDelay` / `MaxDelay` | 40 s / 20 s / 120 s | Learned delay bounds. |
| `Feed:DelayPercentile` / `DelayHistorySize` | 20 / 50 | |
| `Feed:FastPollInterval` / `FastPollDuration` / `SlowPollInterval` | 10 s / 3 min / 60 s | |
| `Feed:Jitter` | 2 s | |
| `Feed:RequestTimeout` / `RetryCount` | 30 s / 2 | Per attempt, with `Microsoft.Extensions.Http.Resilience`. |
| `Feed:MaxImportAttempts` | 3 | Failed imports of one file before it is skipped. |
| `Backfill:Enabled` | `true` | Backfill missed versions from xlsx. |
| `Backfill:BaseUrl` | `https://regieessencequebec.ca/data/` | Folder of the xlsx files, ending with `/`. |
| `Backfill:MaxAge` | `01:10:00` | Older slots aren't requested (the server keeps the files about an hour). |
| `Archive:Path` / `RetentionDays` | `/data/archive` / 30 | |
| `Health:MaxImportAgeMinutes` | 15 | API `/health` threshold, and the feed's in `/health/sources`. |
| `Health:HoursStaleAfterDays` | 21 | An hours source without a success for longer makes `/health`'s `hours` check `Degraded`, and fails it in `/health/sources` (`stale`). |
| `Health:Load:WindowMinutes` | 5 | The last minutes `/health/load` judges ([Monitoring](monitoring.md)), from 1 to 60. |
| `Health:Load:MinRequests` | 30 | Fewer requests in the window are never judged. |
| `Health:Load:MaxP95Milliseconds` / `MaxServerErrorPercent` / `MaxRejectedPercent` | 1000 / 5 / 5 | `/health/load` fails (`slow`, `server errors`, `rate limited`) when 1 request in 20 took longer, or more requests than this share ended in a 5xx but 503, or got a 429. 0 turns a rule off. |
| `Health:HoursAlertAfterFailures` | 3 | Failed or rejected runs in a row of an hours source that fail it in `/health/sources` ([Alerts](alerts.md)); at least 1. Read by the API, beside the other thresholds. |
| `Hours:Enabled` | `true` | The ingest's hours worker ([Opening hours](opening-hours.md)). Off, the rows stay as they are. |
| `Hours:CachePath` | `/data/hours` | Each source's last good download. |
| `Hours:UserAgent` | `Essence-Ingest/1.0 (station hours)` | Sent to every source; a contact URL can go in the parentheses. |
| `Hours:Every` / `NightStart` / `NightEnd` | 7 days / 01:00 / 05:00 | How often each source runs (at least a day apart), and the night it's drawn in, in Québec time. |
| `Hours:Backoff` | 15 min, 1 h, 6 h | After a failed or rejected run, then after the next one, and so on; the last one repeats. |
| `Hours:MinShareOfLastGood` | 0.8 | A run matching fewer stations than this share of the last good run's is rejected. |
| `Hours:StaleAfter` | 21 days | Past this without a success, a failing source's log says its hours are stale. Keep it with `Health:HoursStaleAfterDays`. |
| `Hours:RematchEvery` | 1 h | How often the last downloads are matched again, when the stations changed. |
| `Hours:RequestTimeout` / `RetryCount` | 30 s / 0 | Per request; retries within a run. |
| `Hours:MinPause` / `MaxPause` | 2 s / 3 s | The pause before each request to a source after its first in a run (Circle K's boxes, Shell's lists and details), drawn at random between the two. |
| `Hours:Curated:Enabled` / `Costco:Enabled` / `Ultramar:Enabled` / `CircleK:Enabled` / `Shell:Enabled` / `Osm:Enabled` | `true` | Each source. Turned off, its rows are removed at the next start. |
| `Hours:Costco:Url` | Costco's locator | With `{lat}` and `{lon}` where each point goes. |
| `Hours:Ultramar:Url` | journie.ca's locator, all of Canada's stations in a page of 1,000 | One request. An answer with more pages is refused: raise its `pageSize`. |
| `Hours:CircleK:Url` | Circle K's locator, up to 2,000 stores a box | With `{north}`, `{west}`, `{south}` and `{east}` where a box's edges go. |
| `Hours:CircleK:Boxes` | Québec's west and east: 62.6, −79.8 to 44.9, −71.5 and 62.6, −71.5 to 44.9, −57.0 | Each `North`, `West`, `South` and `East`, in degrees; one request each. |
| `Hours:Shell:ListUrl` / `DetailUrl` | Shell's locator | Its list of a box, with `{north}`, `{west}`, `{south}` and `{east}`, and a station's details, with `{id}`. |
| `Hours:Shell:Box` | Québec: 62.6, −79.8 to 44.9, −57.0 | The box listed; its neighbours' stations are left out. |
| `Hours:Shell:MaxListRequests` | 100 | Lists a run may make, a cluster listed in turn until it gives stations (about 22); past it, the run fails. |
| `Hours:Osm:Endpoints` | `overpass-api.de`, then `overpass.private.coffee` (`/api/interpreter`) | The Overpass servers, asked in order: the next one when one fails. |
| `Hours:Osm:Query` | Québec's `amenity=fuel`, `out tags center` | Posted as `data`. |
| `Hours:Osm:RequestTimeout` | 4 min | Instead of `Hours:RequestTimeout`: longer than the query's own 180 s. |
| `Routing:BaseUrl` | `http://routing:5000/` | The routing server (OSRM), ending with `/`. 3 s per attempt and one retry. |
| `Routing:StatusUrl` | `http://routing:9090/` | The routing container's status server, ending with `/`. |
| `Positions:Enabled` | `true` | The ingest's daily check of the stations' positions ([Position corrections](position-corrections.md)). Off, the corrections still apply. |
| `Positions:RunAt` / `RunOnStart` | 05:30 / `true` | When each day's check starts, in Québec time, and whether one also runs a minute after each start. |
| `Positions:GeocodingUrl` | (none) | The address search (Photon) the check looks up stations' addresses in, ending with `/`: `http://geocoding:2322/` in `docker-compose.yml` and `deploy/truenas.yaml`. Empty: OpenStreetMap and the locators are compared alone. |
| `Positions:GeocodingTimeout` | 10 s | Per lookup, no retry. |
| `Geocoding:BaseUrl` | `http://geocoding:2322/` | The address search (Photon), ending with `/`. 1.5 s, no retry. |
| `Geocoding:StatusUrl` | `http://geocoding:9090/` | The geocoding container's status server, ending with `/`. |
| `Clock:Now` | (none) | Development only: the API's clock starts at this moment (ISO 8601 with its offset) and moves on with the real one, to see which stations Best near you and Best on the way leave out at another time of day. Ignored in any other environment. |
| `Osm:ClientId` | (none) | The client id of the deployment's OpenStreetMap OAuth 2 application ([OpenStreetMap edits](openstreetmap-edits.md)), served by `/client-config`. Empty: the apps don't offer to send corrections to OpenStreetMap. |
| `Osm:AuthUrl` / `ApiUrl` | `https://www.openstreetmap.org` / `https://api.openstreetmap.org` | Where that application signs in and where edits go: `https://master.apis.dev.openstreetmap.org` for both, to test against OpenStreetMap's development server with an application registered there, and in the web container's `ESSENCE_CSP_CONNECT_SRC` ([Deploy](deployment.md)). |
| `ConnectionStrings:Usage` | (none) | The api's connection as the `essence_usage` role, which writes the usage counts ([Usage](usage.md)). Empty: nothing is counted. |
| `Roles:UsagePassword` | (none) | The migrator's: the `essence_usage` role's password. Empty: no such role is created. |
| `Metrics:Port` | 9464 | The api's port for `/metrics` and `/health/load` ([Monitoring](monitoring.md)), which answer there only. The image listens on it (`ASPNETCORE_HTTP_PORTS` `8080;9464`): change both. 0: off. |
| `RateLimiting:PermitLimit` / `WindowSeconds` | 120 / 60 | Requests per client IP and window, the address search's aside. |
| `RateLimiting:Search:PermitLimit` / `WindowSeconds` | 60 / 60 | `/places/` requests per client IP and window. |

The routing and geocoding containers take environment variables: `REFRESH_DAYS` (30; 0 never refreshes), and
`ROUTING_PBF_URL` (Geofabrik's `quebec-latest.osm.pbf`) or `GEOCODING_DUMP_URL` (Photon's dump of Canada), each with an
`.md5` beside it; a copy of the extract must also send its `Last-Modified`, which tells whether it changed.
