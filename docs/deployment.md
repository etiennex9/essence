# Deploy

[Essence](../README.md) › [Documentation](README.md)

On every push to `main` that changes more than Markdown files and `docs/`,
[the publish workflow](../.github/workflows/publish.yml) runs the tests, then builds the images whose inputs changed since its
last successful push run and pushes them to the GitHub Container Registry:
`ghcr.io/etiennex9/essence-{migrator,ingest,api,web,routing,geocoding}`, tagged `sha-<commit>`. Once all of them are pushed, `latest` moves to
them together, so a new migrator doesn't run next to an old api. If an image fails to build, `latest` stays. If the move
itself fails partway, use **Re-run failed jobs** on that run, but only while it's the latest run on `main`: a later run
builds its images again and moves `latest` past them, and re-running the older one after that would move `latest` back.
On `main`, a run waits for the one in progress instead of canceling it; a push made while a manual run waits replaces the
manual run, so start that again afterwards. An image's inputs are read from
its Dockerfile: the projects it copies (its own and those it references) and the shared build files such as
`Directory.Packages.props` ([select-images.sh](../.github/scripts/select-images.sh)). A manual run, or a change to the publish
workflow, its script or `.dockerignore`, builds all six. The web image is also built along with any other, and when a
changelog entry changed: it carries the release's version and changelog ([Versions](versions.md)). Pull requests build the
images they affect, without pushing. The Android app has a workflow of its own, which runs after this one
([Android app releases](versions.md#android-app-releases)). The api image is built knowing its repository
(`ESSENCE_REPOSITORY`), whose Android releases it then reads from GitHub every 5 minutes for the installed apps
([Updates through the server](../src/Essence.Mobile/README.md#updates-through-the-server)); `AndroidUpdates__Repository`
overrides it (empty turns it off), and `AndroidUpdates__HoldMinutes` (10) is how long a release is out before the apps are
offered it.

[deploy/truenas.yaml](../deploy/truenas.yaml) runs those images on TrueNAS (Apps → Discover Apps → ⋮ → Install via YAML).
Only the web container publishes a port for users; a reverse proxy in front of it serves the whole app, API included, at one
HTTPS address. The api publishes its metrics' port (30182) for Prometheus and Uptime Kuma at home, which the proxy must not
serve ([Monitoring](monitoring.md)).
Leave asset caching off on that proxy: the web app's files under `_content/` and `_framework/blazor.webassembly.js` aren't
fingerprinted, and a new release reaches open tabs only if they're revalidated ([Versions](versions.md)). The web container
doesn't log `/api/stations/best`,
`/api/stations/nearby`, `/api/stations/trends`, `/api/trips/` and `/api/places/`, whose query strings say where users are, where they're going
and what they typed, and logs only critical errors under `/api/` (an upstream error names the request); the routing and
geocoding servers log no requests, and the api logs their failures without the request. A proxy in front logs
query strings too unless told not to.

The web container sends the security headers itself ([headers.conf](../src/Essence.Web/nginx/headers.conf)), so the proxy
shouldn't add them again: `X-Content-Type-Options`, `X-Frame-Options`, a `Content-Security-Policy` that keeps the app out of
other sites' frames, and `Strict-Transport-Security` (a year) when the proxy says the request came over HTTPS
(`X-Forwarded-Proto: https`). It also sends the app's own Content-Security-Policy, written at start by
[40-essence-config.sh](../src/Essence.Web/nginx/40-essence-config.sh): `ESSENCE_CSP` is `report` (the default for now:
browsers only report, in their console, what it would block) or `enforce`. Its `connect-src` follows `ESSENCE_API_BASE_URL`
and the map style URLs (`ESSENCE_MAP_STYLE_URL`, `ESSENCE_MAP_DARK_STYLE_URL`), plus OpenStreetMap; `ESSENCE_CSP_CONNECT_SRC`
adds sources, separated by spaces, for another OpenStreetMap (the api's `Osm__AuthUrl` and `Osm__ApiUrl`) or a map style's
other servers. The container compresses what it serves (Brotli under `_framework/` but for `blazor.webassembly.js`, gzip
elsewhere and for the api's JSON): the proxy shouldn't compress again.

## Rolling out each push automatically

TrueNAS checks for new images once a day and waits for a click on **Update**. Instead, a cron job on the NAS can run
[truenas-autodeploy.py](../deploy/truenas-autodeploy.py) every 5 minutes: when a tag the app uses points to a newer image than
the app runs (`latest` on GHCR, or `postgres:18` on Docker Hub), it waits until the whole release is published, snapshots
the database's dataset, then pulls and
redeploys the app (what **Update** does), waits for it to report running, and checks that no container keeps restarting.
Nothing reaches the NAS from outside and no API key is involved. Written for TrueNAS 25.10, for
the app installed as `essence` from [deploy/truenas.yaml](../deploy/truenas.yaml); replace `POOL` with your pool's name.
Start once the Publish run for the commit that added the script has succeeded, promote job included (**Actions →
Publish**): its api is the first with `/alive`, which step 4 needs.

1. **Datasets → Add Dataset** on your pool: name `scripts`, preset **Generic**. Don't share it: root runs what's in it.
2. In **System → Shell**, run `sudo -i` unless the prompt already ends in `#` (otherwise it ends in `$` or `%`), entering
   your password if asked, then:
   ```sh
   curl -fsSL -o /mnt/POOL/scripts/truenas-autodeploy.py https://raw.githubusercontent.com/etiennex9/essence/main/deploy/truenas-autodeploy.py
   chown -R root:root /mnt/POOL/scripts && chmod 700 /mnt/POOL/scripts
   python3 /mnt/POOL/scripts/truenas-autodeploy.py essence --snapshot POOL/apps/essence/postgres --check
   ```
   `--check` changes nothing. It prints the app's state, that it will snapshot the dataset, and either
   `nothing to redeploy` or the images it would roll out; an error means a wrong app or dataset name.
3. Roll out the current images once by hand, which also tells you the script works end to end:
   ```sh
   python3 /mnt/POOL/scripts/truenas-autodeploy.py essence --snapshot POOL/apps/essence/postgres
   ```
   It prints what it does, and nothing if the app already runs the latest images. A rollout takes a few minutes: it waits
   2 minutes for the release to settle and 2 more after the app runs, to catch a container that keeps restarting.
4. If the app was installed from a `deploy/truenas.yaml` whose `web` service has no `healthcheck`, add that block now
   (**Apps → essence → Edit**, keeping your passwords and paths, then **Save**), so that the app reports running only once
   the api answers. Only once the app runs an api with `/alive` (step 3 rolled out `essence-api`, or printed nothing
   after that Publish run): an older api would keep `web` unhealthy, and the app on **Deploying**.
5. So that failures reach you: in **Credentials → Users**, set the **Email** of `root`, which the cron job mails. Then
   **System → General Settings → Email → Settings**: set up a mail server, **Send Test Mail** (it goes to `root` and any
   other local administrator with an email), then **Save**. The test uses the form as filled in; cron mails use only saved
   settings.
6. **System → Advanced Settings → Cron Jobs → Add**:
   - **Description**: `Autodeploy essence`
   - **Command**: `python3 /mnt/POOL/scripts/truenas-autodeploy.py essence --snapshot POOL/apps/essence/postgres`
   - **Run As User**: `root`
   - **Schedule**: **Custom**; in the dialog, **Minutes** `*/5`, **Hours** and **Days of Month** `*`, every day of the
     week and month checked, **Done**
   - **Hide Standard Output**: checked to be mailed only failures, cleared to also get a mail for each rollout
   - **Hide Standard Error**: cleared
   - **Enabled**: checked

From then on, each push that publishes an image is running within about 10 minutes of the publish run's end (the next
5-minute run, 2 minutes for the release to settle, then the pull, restart and health checks), and the database's dataset
gets an `@autodeploy-<time>` snapshot first (the last 10 are kept).

- **A failed rollout** is mailed and not retried: the next publish is. If the pull failed, the app still runs the old
  images; to retry, `rm /mnt/POOL/scripts/.autodeploy-essence.json`. If migrate failed, or the app wasn't running 10
  minutes later, or a container restarted in the 2 minutes after, the app already has the new images: fix the cause and
  **Stop**, then **Start** the app in **Apps**, or push a fix.
- **PostgreSQL** is rolled out the same way when Docker Hub moves `postgres:18`: PostgreSQL 18's minor releases and
  rebuilds of its image, never 19, since the tag decides how far an image moves. The script checks Docker Hub with HEAD
  requests, which don't count against its pull limits.
- **To hold an image back**, set it to `:sha-<commit>` in the app's YAML (**Apps → essence → Edit**). A sha tag doesn't
  move, so the script leaves it alone until you set it back to `:latest`. Only the images a push rebuilt get its sha tag:
  pick one listed on the image's package page (the repository's **Packages**). Holding `web` back also keeps the version
  and changelog it shows. To hold PostgreSQL at a minor version, use its tag, e.g. `postgres:18.1`; to fix the image
  itself, pin its digest (`postgres:18@sha256:…`). To pause everything, disable the cron job.
- **Migrations only go forward**, so rolling back the images doesn't undo one. Stop the app. Roll the postgres dataset back
  to the `@autodeploy-` snapshot taken before the bad rollout: **Datasets** → the dataset → **Data Protection** → **View
  Snapshots** → that snapshot's row → **Rollback**. If newer snapshots exist, the default choice is refused: choose
  **Newer Clone**, which deletes the snapshots taken after it. Then, in **Apps → essence → Edit**, set the images to the
  `sha-<commit>` tags of the release before, **Save**, and **Start** the app: Save doesn't start a stopped app, and the
  cron job leaves a stopped app alone. Starting it on `latest` instead would run the new migration again.
- **To update the script**, look at what changed in `deploy/truenas-autodeploy.py`, since root runs it, then run the
  `curl` command again.

## Routing and address search

Road distances, Best on the way and the address search come from the `routing` container (OSRM, Québec's roads from
Geofabrik, [src/Essence.Routing](../src/Essence.Routing)) and the `geocoding` container (Photon, Québec's places from Photon's
dump of Canada, [src/Essence.Geocoding](../src/Essence.Geocoding)). Both are in [deploy/truenas.yaml](../deploy/truenas.yaml):
pasting it is all they need. Each runs a supervisor ([src/Essence.Supervisor](../src/Essence.Supervisor)) that:

- builds its data on its first start, into its volume, and serves it once it's built. The app reports running at once:
  the healthcheck only asks whether the supervisor is alive, so a first build doesn't hold the autodeploy's 10-minute
  wait. Meanwhile Best near you estimates distances, and the map says trips and the search will be ready soon, with how
  far they are (*Trips will be ready soon: preparing Québec's road map (45 %)*), and switches them on when they are.
- refreshes it every `REFRESH_DAYS` days (30; 0 never), when the source changed (Geofabrik's extract daily, the dump
  weekly): it builds the new data beside the current one while the server keeps answering, then restarts the server on
  it, which takes the server off for a few seconds, and keeps the previous data until the server answers from the new
  one (going back to it if it doesn't within 10 minutes, a restart in between included).
- rebuilds the data after an image bumps OSRM's or Photon's version (data built by another version may not load), or
  changes the car profile.
- retries a failed download or build, or new data the server doesn't start on, after 1 minute, then twice as long
  each time, up to 6 hours, and says when (the map: *couldn't be prepared. Trying again at 2:15 p.m.*); a restart
  throws a build in progress away, and a download resumes where it stopped. A server that keeps stopping is started
  again, and after 5 times in a row its data is rebuilt.
- reports what it's doing at `:9090/status`, which the api reads (`/health`, `/services`).

The ingest asks the `geocoding` container too, a few dozen addresses a day, when it checks the stations' positions
(`Positions:GeocodingUrl`, [Position corrections](position-corrections.md)); while it builds, that check compares
OpenStreetMap and the locators alone.

**Storage: Docker volumes, not datasets.** The data is a cache that rebuilds itself, so it lives in the named volumes
`routing` and `geocoding` that the YAML declares: Docker creates them in the apps pool (`ix-apps`), owned by the
containers' user, with nothing to create or `chown` by hand. TrueNAS deletes them with the app, and leaves them out of
its app backups; either way the containers rebuild them. The routing volume holds about 0.9 GB, 3 GB while it builds;
the geocoding volume about 2 GB, 6 GB while it builds.

**Memory:** `mem_limit: 5g` each, measured while building and serving at once: osrm-extract takes 3.2 GB (the extract is
cut down to roads first with osmium, which gives the same routes; the whole extract took 6.6 GB) and the server 0.7 GB;
Photon's import about 2.7 GB with its server. Serving alone takes about 0.7 GB and 0.4–1.3 GB.

**By hand, if ever:** `docker exec ix-essence-routing-1 essence-routing refresh` (or `ix-essence-geocoding-1
essence-geocoding refresh`) rebuilds now without waiting for the source to change; `docker exec ix-essence-routing-1
curl -s localhost:9090/status` shows the status. Their logs say what they did.

**The packages.** The publish workflow creates `essence-routing` and `essence-geocoding` on GHCR the first time it
builds them. A package a workflow creates in a public repository should be public too; if one isn't, the Publish run's
summary warns about it, and its owner makes it public once (the repository's **Packages** → the package → **Package
settings** → **Change visibility**): the autodeploy reads digests anonymously.
