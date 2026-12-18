# OpenStreetMap edits

[Essence](../README.md) › [Documentation](README.md)

The apps send hours corrections to OpenStreetMap with each user's own account ([Opening hours](opening-hours.md#sending-the-correction-to-openstreetmap)), through
one OAuth 2 application that the deployment registers on openstreetmap.org. It's a public client (no secret: the app
proves itself with PKCE), so only its client id is configured, and the token each device gets never reaches the server.

1. Sign in to <https://www.openstreetmap.org>, then **My Settings → OAuth 2 applications → Register new application**.
2. Name it (Essence, or the deployment's name), and give it both redirect URIs, one per line:
   `https://<your domain>/osm-auth.html` (the web app) and `essence://osm-auth` (the Android app). OpenStreetMap compares
   them exactly: no trailing slash on the second.
3. Untick **Confidential application?** (a public client), and tick only **Modify the map** (`write_api`) and **Read user
   preferences** (`read_prefs`, which says who's linked). Register.
4. Copy its **Client ID** into the api's `Osm__ClientId` ([deploy/truenas.yaml](../deploy/truenas.yaml), or `OSM_CLIENT_ID`
   in `.env` for Compose) and restart the api. `/api/client-config` then names it, and the editor and Settings offer to link
   an account.

**To test** without touching the real map, do the same on OpenStreetMap's development server,
<https://master.apis.dev.openstreetmap.org> (an account of its own; its data is a sandbox), and set `Osm__AuthUrl` and
`Osm__ApiUrl` to `https://master.apis.dev.openstreetmap.org` as well as its client id, and the web container's
`ESSENCE_CSP_CONNECT_SRC` to the same address, which its Content-Security-Policy then lets the browser reach. Set both
OpenStreetMap addresses: the api doesn't start with one on the development server and the other on OpenStreetMap's, nor
with an address that isn't https (plain http only on the machine itself), since the apps send a token only to its own
OpenStreetMap's API and refuse a server that names another. A token is kept with the OpenStreetMap and the API it's for, so switching the api between the two asks
each device to link again. Production OpenStreetMap is never used for tests.

To link from the web app on your machine, add its local redirect URIs too: `http://127.0.0.1:5173/osm-auth.html` for
`dotnet watch` and `http://127.0.0.1:8081/osm-auth.html` for Compose. OpenStreetMap takes plain http only for 127.0.0.1 and
::1, not `localhost` (nor a LAN address), and the sign-in comes back to the page's own origin, so open the app at
<http://127.0.0.1:5173> (or <http://127.0.0.1:8081>) to link. With `dotnet watch`, the api must allow that origin: set
`CORS_ORIGIN=http://127.0.0.1:5173` in `.env` for the api in Compose (an api run in Development allows both). A deployment
links only from the origin it registered, its https domain: not from its LAN address.

On the web, the sign-in opens in a window of its own, which comes back to `osm-auth.html` next to the page: OpenStreetMap
sends `Cross-Origin-Opener-Policy: same-origin`, which cuts that window off from the page, so the page hands the code back
through a `BroadcastChannel` of the app's origin (the page checks the state it sent before trading the code). The web
container doesn't log `/osm-auth.html`, whose query string has the code. The browser must let the window open: a blocked
one says so.
