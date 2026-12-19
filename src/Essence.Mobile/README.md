# Essence.Mobile

The Android app: a .NET MAUI Blazor Hybrid app that hosts `Essence.UI`, the same map and panels as the web app, in a
`BlazorWebView`. Android only (`net11.0-android`, package `io.github.etiennex9.essence`). Around the shared UI, it adds:

- the device's own location and storage (MAUI `Geolocation` and `Preferences`) in place of the browser's;
- three home-screen widgets: Best near where you are (or a place you choose), your favorite stations' prices, and Best on
  a route you drive often, which can follow where you are ([below](#widgets-that-follow-where-you-are)) and go elsewhere
  once you're there (to Home, and to Work once home);
- API calls through .NET's `HttpClient`, so no CORS entry is needed, each saying which build asks
  (`Essence-Android/<version name> (<version code>)`, see [API compatibility](../../docs/api.md#api-compatibility)), and
  to the Essence server only, the installation's random id (`Essence-Install`, `Services/InstallId.cs`), by which the
  server counts installations per version ([Usage](../../docs/usage.md));
- price alerts: a notification when the price near a place comes down to yours, or when prices there start going up at
  an unusual time ([below](#price-alerts));
- updates from the GitHub releases of the repository that built it, which it downloads and installs itself
  ([below](#updates)).

## The server

The first launch asks for the server: a website's address, such as `<your domain>`, whose API the app finds under `api/`,
or at that address itself for an API on its own, as in development. A release build fills in the one it was built with,
if any ([ESSENCE_DEFAULT_SERVER](../../docs/versions.md#android-app-releases) secret), and accepts `https://` only. To change it later:
**Settings → App → Server**. Favorites and the comparison are kept per server, since a station's id is its row in that
server's database; cars, places and the fuel are the driver's and follow along.

## How the widgets refresh

Every 30 minutes while one is placed, and right away when one is added or set up, on its **↻**, when the app leaves the
screen, after the server changes, and with Follow on, after a move ([below](#widgets-that-follow-where-you-are)). Each
refresh is one job for all the widgets, run once there's a network (`Platforms/Android/Widgets/WidgetUpdates.cs`). The
jobs are Android's JobScheduler's, not WorkManager's: WorkManager runs a job that's due in the app's process when that's
still there, and from Android 15 a process kept after leaving the screen has no network, so the widgets said they
couldn't be updated. To run the 30-minute refresh now:

```bash
adb shell cmd jobscheduler run -f io.github.etiennex9.essence 1045601
```

## Widgets that follow where you are

Best near you, and Best on the way from **Where I am**, rank from the device's latest location, kept by the app
(`LastLocation`). How up to date it is depends on what the user allows:

- **While using the app** (no new permission): the app's own fixes, and **↻** on the widget, which starts a short location
  foreground service (`WidgetLocationService`). Android lets a service started by a tap on a widget use the location while
  the app is closed. From Android 12 its notice rarely shows (Android holds one back for 10 s, and a fix takes less);
  before, it shows for the few seconds a fix takes.
- **Follow where I am** (Settings → App → *Widgets follow where you are*, or a widget's settings → *Keep it up to date*):
  after saying what it's for, the app asks for *Allow all the time* on its own, as Android 11+ wants (it opens Android's
  settings). Then each 30-minute refresh takes a fix of its own (network, not GPS, within 5 s), and Android's passive
  location (fixes other apps already take) refreshes the widgets when the phone has moved 1 km or more, at most every
  5 minutes. *Turn off* forgets the choice; *Allow all the time* stays until changed in Android's settings, which the
  screen then offers.

The location goes only to the server, as the page's does (`/stations/best`, `/trips/best`). On the phone it's kept in a
preferences file of its own, `essence.location`, which Android's backups and transfers to a new phone leave out
(`Resources/xml/backup_rules.xml`, `data_extraction_rules.xml`). Once a fix is over 30 minutes old, the widget's footer
gives its time ("Location as of 6:10 a.m."), and says when it's approximate or the location is turned off. Without any
location permission, a fix kept from before still ranks; without one, the widget asks to allow it, or to turn the location
on. A trip from where you are that's
already at its destination goes to the place set up for then ("When I'm already there": to Home, and to Work once home),
or says so without asking the server when there's none, or you're there too.

On Samsung phones, One UI puts apps it thinks unused to sleep, which stops every background refresh: the Follow screen links
to its *Never sleeping apps*. A build for Google Play would leave all-the-time location out
(`-p:EssenceBackgroundLocation=false`): Google allows it for core features only. ↻ still locates.

To check it on a phone, give the shell a test location instead of moving:

```bash
adb shell appops set com.android.shell android:mock_location allow
```

```bash
adb shell cmd location providers add-test-provider network
```

```bash
adb shell cmd location providers set-test-provider-enabled network true
```

```bash
adb shell cmd location providers set-test-provider-location network --location 45.5017,-73.5673 --accuracy 20
```

Do the same for `gps` and `fused`, and `remove-test-provider` each one after. `adb shell pm grant|revoke
io.github.etiennex9.essence android.permission.ACCESS_BACKGROUND_LOCATION` switches *Allow all the time*.

## Corrected hours and OpenStreetMap

Hours the user corrects in a station's details are kept with the favorites, per server (`essence.hours`), so the widgets
go by them too and send them as `ignoreHours` ([Opening hours](../../docs/opening-hours.md#corrections-on-the-device)). To send a
correction to OpenStreetMap as well, the user links their own account (Settings → App, or the hours editor) with the server's
OpenStreetMap application, which `/client-config` names ([OpenStreetMap
edits](../../docs/openstreetmap-edits.md)): register `essence://osm-auth` among its redirect URIs. The sign-in opens in
a Custom Tab (MAUI's `WebAuthenticator`, `Services/MauiOsm.cs`), and OpenStreetMap's answer comes back to
`essence://osm-auth`, which only `OsmAuthCallbackActivity` takes: the widgets' links (`essence://open/…`) go to
`MainActivity` by name, and `DeepLinks` never reads the sign-in's. The token is kept in MAUI's `SecureStorage` (Android's
keystore), not in the preferences the widgets read, and Android's backups and transfers leave its file out
(`io.github.etiennex9.essence.microsoft.maui.essentials.preferences.xml`): restored elsewhere it couldn't be decrypted,
and the user links again. The account isn't per server, but its token goes only to the API it was linked for: since any
server can be picked here, the app doesn't take a server's word for where OpenStreetMap is. It refuses one that names an
API other than its sign-in's own (the same host, or `www.` and `api.openstreetmap.org`) or an address that isn't https,
and a server naming another API than the account's asks for the account to be linked again.

To check it against OpenStreetMap's development server, point a local api at it (`OSM_CLIENT_ID`, `OSM_AUTH_URL` and
`OSM_API_URL` in `.env`) with an application registered there, run the app as below, and link from Settings → App.

## Price alerts

Up to 5 alerts, set up from **Settings → Features → Price alerts** (`?view=alerts`, in the app only: `PriceAlerts.Opens`),
each for Home, Work, another saved place or where you are, and a fuel:

- **A price**: the cheapest station near the place (the `cheapestId` of the question Best near you asks, with the car
  being driven and the hours corrected on the device) at or below the user's price. It tells once, then again only after
  the price went back above it, and at most every 12 hours.
- **An unusual rise**: prices around the place going up (`/stations/trends`' `jump`) at a time they usually don't
  (`usual` false), by at least the user's cents (5 at least, the smallest rise the server tells of), naming the fuel and
  the cheapest of Best's stations not up yet. A rise is told of once near a place for a fuel. A server without trends is
  only asked whether it has them, without a point, as the trends card does, and the panel doesn't offer rises then.

Turning an alert back on, changing it or putting it back with Undo starts it afresh. A check runs on the server it began
with and posts only for the alerts still on as they were checked: one changed, turned off or deleted meanwhile tells
nothing, and changing server takes back what the alerts posted.

A background job checks them every 30 minutes while one is on, notifications are allowed and a server is chosen, and soon
after they change or the server does (`Platforms/Android/Alerts/PriceAlertUpdates.cs`): its own JobScheduler jobs, with
widgets placed or not. The check itself is shared and tested with the UI's (`src/Essence.UI/App/Alerts/AlertChecks.cs`).
Nothing is told in the quiet hours, on the phone's clock: 10 p.m. to 7 a.m. until changed in the panel, which can also
turn them off (`essence.alerts-quiet`). The first check after them tells what's still so, a price still down or a rise
still going on. *Where you are* is the latest fix the app keeps (`LastLocation`), skipped once it's more
than a day old: it stays fresh only while the app is used, or with a widget placed that follows where you are
([above](#widgets-that-follow-where-you-are)). What the alerts told is kept per server (`essence.alert-state`), the
alerts themselves for every server (`essence.alerts`), and changing server takes back what they posted.

They're best effort: the server pushes nothing, the phone asks, and Android runs the jobs later while the phone dozes;
One UI may also put the app to sleep (the Follow screen links to its list of apps it never puts to sleep). Each alert has
one notification (its id is the tag), on two channels, **Price alerts** and **Unusual rises**, which Android's settings
turn off one at a time; the lock screen shows only *Price alert*, and a tap opens the station named. Android 13 and later
ask for the permission to notify, which the panel asks for after saying what it's for; refused twice, it opens Android's
notification settings for the app instead. Allowing notifications also lets ↻'s *Finding where you are…* notice show,
which Android 13 and later hide for an app that may not notify; it rarely does, Android waiting 10 s before showing one.
To run the 30-minute check now:

```bash
adb shell cmd jobscheduler run -f io.github.etiennex9.essence 1045701
```

## Updates

A release build looks for a newer build in its repository's latest GitHub release ([Android app
releases](../../docs/versions.md#android-app-releases)): every hour from a background job on any network, open or not; when it
starts and when it comes back, unless it got an answer in the last 10 minutes; and each time Settings opens, unless it asked
in the last minute (`Services/AppUpdateCheck.cs`). The first three ask its server, and GitHub when the server can't say;
Settings asks GitHub first ([below](#updates-through-the-server)). A look as the app opens that gets no answer from either
(offline, or Android 15 and later not yet giving the network back to an app they kept in the background) is tried again by a
job as soon as there's a network, then after 30 s, a minute, two… until one answers.
Settings → About says it's looking, then that the app is up to date, or that it couldn't look, with Retry. Once one is
found, Settings says so above its tabs, and its button becomes an *Update* pill, and the app installs it itself
(`Platforms/Android/Updates`):

- **In the background**, on Wi-Fi with the battery and storage not low: once a look in the background finds it, or a
  minute after the app leaves the screen, a job downloads the APK into the app's cache and checks it against the size and
  SHA-256 that GitHub lists for it, then hands it to Android's `PackageInstaller`, which also checks that it's signed
  with the installed app's key. From Android 12, Android installs it without asking, once the user has allowed installing
  apps from Essence. Never while one of the app's screens shows, since installing closes the app: the APK then waits,
  downloaded, until the app has been away a minute. The jobs are Android's JobScheduler's, as the widgets' refreshes are
  ([above](#how-the-widgets-refresh)); once the app is updated, it schedules them as the new version has them without
  being opened (`AppReplacedReceiver`). Android may space the hourly look out for an app left unused for days, unless one
  of its widgets is placed.
- **Settings → Install** downloads it on any network and installs it now. The first time, Android asks to allow installing
  apps from Essence (*Install unknown apps*); before Android 12, it asks each time. Allowing it restarts the app, while
  Android carries on with the install: the app finds that install among its sessions, and says *Installing* rather than
  offering Install again, which would install it twice. The app closes to update, and the user opens it again.

Google Play Protect may first ask to scan a build it hasn't seen (*App scan recommended*): the install waits for that
answer, and Settings says *Installing* meanwhile. Where it can't (a download or an install that failed, or an APK the
release doesn't list), Settings links to the release's page instead. A build that would have to ask in the background, or
that the user or Play Protect declined (*Don't install*), waits for Install rather than being tried again every hour. Pull request builds don't check (version code 1). `-p:EssenceUpdateCheck=false`
turns it all off and leaves the two permissions, `REQUEST_INSTALL_PACKAGES` and `UPDATE_PACKAGES_WITHOUT_USER_ACTION`,
out of the manifest: a Google Play build would.

### Updates through the server

GitHub answers an address 60 times an hour without a token, and many phones can share one address (a carrier's, a
household's). So the app's own looks ask its server, `GET /app-updates/android?repository=<owner>/<name>` ([API](../../docs/api.md)),
which reads the repository's releases every 5 minutes for all of them (`src/Essence.Api/AndroidReleases.cs`). The server
offers a release only once it has been out for 10 minutes (`AndroidUpdates:HoldMinutes`), counted from when GitHub
published it, whether or not the server restarted since; until then, the release before it. Opening Settings asks GitHub
first, so whoever published it sees it there at once, and can install it before every phone is offered it: Google Play
Protect may ask to scan an APK it hasn't seen, and after that first install it knows it. The server answers in GitHub's
own names, so the app reads both alike; a release it got from GitHub isn't replaced by an older one the server still
offers. A server that follows another repository (a fork's app against this server, or the other way round), one without
`AndroidUpdates:Repository`, an older one, or one that's down answers otherwise than 200, and the app asks GitHub instead.
The api image knows its repository from its build ([Deploy](../../docs/deployment.md)).

### Try the updates on a phone

Without making a release, build a debug app beside the installed release (its own package, so the release keeps its
data) at two version codes, with the APK holding its code (`EmbedAssembliesIntoApk`, which debug builds otherwise deploy
apart) and a feed of your own in place of GitHub's:

```bash
dotnet build src/Essence.Mobile/Essence.Mobile.csproj -f net11.0-android -p:ApplicationId=io.github.etiennex9.essence.debug "-p:ApplicationTitle=Essence (debug)" -p:IntermediateOutputPath=obj/side/ -p:OutputPath=bin/side/ -p:EmbedAssembliesIntoApk=true -p:ApplicationVersion=2 -p:ApplicationDisplayVersion=0.0.2 -p:EssenceRepository=<owner>/<name> -p:EssenceUpdateFeed=http://localhost:8099/latest.json
```

Copy `bin/side/io.github.etiennex9.essence.debug-Signed.apk` aside as `essence-2.apk`, build again with
`ApplicationVersion=3` and `0.0.3` into `essence-3.apk`, and serve that folder on port 8099 with a `latest.json` shaped
like GitHub's answer: `tag_name` (`android-0.0.3`), `html_url` (an `https://` page), and in `assets`, `name`
(`essence-3.apk`), `browser_download_url` (`http://localhost:8099/essence-3.apk`), `size` and `digest`
(`sha256:<hex>`). Then forward the port, install version 2 and open it:

```bash
adb reverse tcp:8099 tcp:8099
```

```bash
adb install -r essence-2.apk
```

If the debug app was last installed by a plain debug build, which deploys its assemblies beside the APK into
`files/.__override__`, it loads those before the APK's: it runs that older code, and doesn't start at all when it was built
on another .NET. Remove them before installing (only built code lives there, not the app's data):

```bash
adb shell run-as io.github.etiennex9.essence.debug rm -r files/.__override__
```

Settings offers version 0.0.3: Install takes it from there. To see it install in the background, build a version 4,
point `latest.json` at it, and make the app forget when it last checked: stop it, since it keeps its preferences in memory,
then edit them (debug builds let `run-as` at their files):

```bash
adb shell am force-stop io.github.etiennex9.essence.debug
```

```bash
adb shell run-as io.github.etiennex9.essence.debug sed -i /essence.app-update-checked/d shared_prefs/io.github.etiennex9.essence.debug_preferences.xml
```

Open the app, which finds it, and leave it: a minute later, on Wi-Fi, it updates without a word. Or, without opening it,
run the hourly look, which finds it and installs it right away (`am kill` rather than `force-stop` before editing the
preferences: Android runs no job of an app stopped that way until it's opened):

```bash
adb shell cmd jobscheduler run -f io.github.etiennex9.essence.debug 1045503
```


`adb logcat -s Essence.Update` shows why one didn't install. Rebuild each version rather than reusing a version code: the
app keeps what it last found, and an APK that isn't the one it found doesn't check out. Afterwards, `adb install -r -d`
puts a build of version code 1 back (a debug build may go down a version), so that the usual builds install over it.

## Run it on a phone

Install the MAUI Android workload: Visual Studio's *.NET Multi-platform App UI development* workload, or

```bash
dotnet workload install maui-android
```

which then needs the Android SDK and a JDK 21 or later (Android Studio brings both; the build finds them through `ANDROID_HOME` and
`JAVA_HOME`, or `-p:AndroidSdkDirectory=` and `-p:JavaSdkDirectory=`). The workflow installs the SDK's parts the project
needs with `-t:InstallAndroidDependencies` ([android.yml](../../.github/workflows/android.yml)), which works locally too.

Run the back end in Docker ([Run it](../../docs/run-it.md)), connect the phone with USB or wireless debugging (`adb devices`
lists it), forward the API's port to it, and build and start the app:

```bash
docker compose up -d postgres migrate ingest api
```

```bash
adb reverse tcp:8080 tcp:8080
```

```bash
dotnet build src/Essence.Mobile/Essence.Mobile.csproj -t:Run -f net11.0-android
```

A Debug build fills in `http://localhost:8080/`, which `adb reverse` takes to the API on your computer; run `adb reverse`
again after the phone reconnects. On the emulator, use `http://10.0.2.2:8080/` instead, the emulator's address for your
computer. Debug builds also take `http://`, which Android lets through to those addresses only.

Desktop Chrome inspects the app's page at `chrome://inspect` (Debug builds): console, DOM and network, as in the browser.
Work on the UI itself is faster in the web app, with hot reload (`dotnet watch --project src/Essence.Web`): it's the same
`Essence.UI`.

**Not in `Essence.slnx`.** Building it needs the MAUI Android workload, which the publish workflow's Linux test job and a
plain .NET SDK don't have, so `dotnet build` and `dotnet test` at the root leave it out. Build it by its path, as above.
Pull requests that touch it, `Essence.UI` or `Essence.Contracts` get an APK in the Android workflow's artifacts.

## A signed release, locally

The Android workflow makes the releases ([Android app releases](../../docs/versions.md#android-app-releases)).
To build one by hand, with the release's notes and the upload key:

```bash
dotnet run --project tools/Essence.Release -- notes src/Essence.Mobile/release
```

The build reads the keystore's password from an environment variable, which this asks for without keeping it in the
shell's history:

```bash
read -rsp "Keystore password: " ANDROID_KEYSTORE_PASSWORD && export ANDROID_KEYSTORE_PASSWORD
```

```bash
dotnet publish src/Essence.Mobile/Essence.Mobile.csproj -c Release -f net11.0-android \
  -p:ApplicationDisplayVersion=2026.11.07 -p:ApplicationVersion=<version code> \
  -p:EssenceDefaultServer=https://<your domain>/ -p:EssenceRepository=<owner>/<repository> \
  -p:AndroidKeyStore=true -p:AndroidSigningKeyStore=<path to essence-upload.jks> -p:AndroidSigningKeyAlias=essence \
  -p:AndroidSigningStorePass=env:ANDROID_KEYSTORE_PASSWORD -p:AndroidSigningKeyPass=env:ANDROID_KEYSTORE_PASSWORD
```

The APK and the App Bundle land in `src/Essence.Mobile/bin/Release/net11.0-android/publish/`, as `*-Signed.apk` and
`*-Signed.aab`.

| Property | |
|---|---|
| `ApplicationDisplayVersion` | The version name: the day `notes` printed, with dots, and from that day's second release on, its number: `2026.11.07`, `2026.11.07.2`… Settings → About shows it when the version code is above 1. |
| `ApplicationVersion` | The version code: minutes since 2026-01-01 00:00 UTC (`$(( ($(date -u +%s) - $(date -u -d 2026-01-01T00:00:00Z +%s)) / 60 ))`). Android updates an app only to a higher one. |
| `EssenceDefaultServer` | Fills in the first launch's server. Empty by default; `http://localhost:8080/` in Debug. |
| `EssenceRepository` | `owner/name` on GitHub, whose latest release the update check reads. Empty: no check. |
| `EssenceUpdateCheck` | `false` turns the [updates](#updates) off and leaves the permissions to install out of the manifest; a version code of 1 never checks either. |
| `EssenceUpdateFeed` | Read instead of GitHub's latest release, to try the updates on a phone ([below](#try-the-updates-on-a-phone)). Empty by default. |
| `EssenceBackgroundLocation` | `false` leaves *Allow all the time* out of the manifest, and Follow where I am out of the app (a Google Play build). `true` by default. |
| `EssenceReleaseNotesDir` | The folder with `release.json` and `changelog-*.json` that Settings → About shows: `src/Essence.Mobile/release/` by default, ignored by git. Without them, it says *Development version*; with them and a version code of 1, it shows their day as the version. |

The `notes` command takes its version from the first day tag containing HEAD, so run `git fetch --tags --force` first.
`adb install -r <the APK>` puts the build on a phone; over an installed release, Android accepts it only when it's signed
with the same key and its version code is higher.
