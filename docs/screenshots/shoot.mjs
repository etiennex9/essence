#!/usr/bin/env node
// Takes the README's screenshots of the web app and its savings figures, from the same moment, so that what the pictures
// say and what the tables say agree. No dependencies: Node 22+ (its WebSocket and fetch) and an installed Chrome, driven
// over the DevTools protocol.
//
//   node docs/screenshots/shoot.mjs [--web http://localhost:5173] [--api http://localhost:8080] [--chrome <path>]
//                                   [--langs en,fr] [--only best-desktop,trip-desktop] [--wait-import] [--data-only]
//
// The web app must run from this checkout (`dotnet run --project src/Essence.Web`, port 5173) against an API with live
// data and its trip services ready (docs/run-it.md). Only public points are used: city centres, no one's home.
// Writes docs/images/*.webp (English), docs/images/fr/*.webp (French) and docs/screenshots/savings.json.
// The Android app's widgets.webp and alerts-phone.webp aren't taken here but on a phone, from a separate build of the app
// with test places only (docs/README.md): take them again when the figures change.

import { spawn } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync, existsSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const args = {};
for (let i = 2; i < process.argv.length; i++) {
  const a = process.argv[i];
  if (!a.startsWith('--')) throw new Error(`unexpected argument ${a}`);
  const next = process.argv[i + 1];
  args[a.slice(2)] = next === undefined || next.startsWith('--') ? true : (i++, next);
}

const WEB = (args.web ?? 'http://localhost:5173').replace(/\/$/, '');
const API = (args.api ?? 'http://localhost:8080').replace(/\/$/, '');
const CHROME = args.chrome ?? process.env.CHROME ?? defaultChrome();
const LANGS = String(args.langs ?? 'en,fr').split(',');
const ONLY = args.only ? String(args.only).split(',') : null;
const HERE = dirname(fileURLToPath(import.meta.url));
const IMAGES = join(HERE, '..', 'images');

const FUEL = 'Régulier';
// The app's typical car, until the driver sets one up (src/Essence.UI/Services/CarProfiles.cs).
const CAR = { fillL: 40, per100Km: 8.5, costco: false, maxDetourMin: 10, spareKm: 30 };

// City centres, never anyone's home.
const PLACES = [
  { key: 'trois-rivieres', name: 'Trois-Rivières', lat: 46.3432, lon: -72.5477 },
  { key: 'gatineau', name: 'Gatineau', lat: 45.4765, lon: -75.7013 },
  { key: 'longueuil', name: 'Longueuil', lat: 45.5312, lon: -73.5181 },
  { key: 'sherbrooke', name: 'Sherbrooke', lat: 45.4042, lon: -71.8929 },
  { key: 'montreal', name: 'Montréal', lat: 45.5017, lon: -73.5673 },
  { key: 'laval', name: 'Laval', lat: 45.6066, lon: -73.7124 },
  { key: 'quebec', name: 'Québec', lat: 46.8139, lon: -71.208 },
  { key: 'saguenay', name: 'Saguenay', lat: 48.4284, lon: -71.0685 },
];
const at = (key) => PLACES.find((p) => p.key === key);
const TRIPS = [['montreal', 'sherbrooke'], ['montreal', 'quebec']];
const REGIONS = ['Montréal', 'Laval', 'Capitale-Nationale', 'Outaouais', 'Estrie', 'Mauricie'];

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const enc = encodeURIComponent;
const log = (...m) => console.error(...m);

function defaultChrome() {
  const candidates = process.platform === 'win32'
    ? [`${process.env.ProgramFiles}\\Google\\Chrome\\Application\\chrome.exe`, `${process.env['ProgramFiles(x86)']}\\Google\\Chrome\\Application\\chrome.exe`,
       `${process.env.LOCALAPPDATA}\\Google\\Chrome\\Application\\chrome.exe`]
    : process.platform === 'darwin'
      ? ['/Applications/Google Chrome.app/Contents/MacOS/Google Chrome']
      : ['/usr/bin/google-chrome', '/usr/bin/chromium', '/usr/bin/chromium-browser'];
  return candidates.find((c) => existsSync(c)) ?? candidates[0];
}

async function api(path) {
  for (let attempt = 0; ; attempt++) {
    const r = await fetch(API + path);
    if (r.status === 429 && attempt < 4) {
      await sleep((Number(r.headers.get('retry-after')) || 30) * 1000);
      continue;
    }
    if (!r.ok) throw new Error(`${path}: HTTP ${r.status}`);
    return r.json();
  }
}

// ---- The figures -----------------------------------------------------------------------------------------------------

async function latestImport() {
  const imports = await api('/imports?limit=10');
  return imports.find((i) => i.status === 'succeeded')?.generatedAt ?? null;
}

const carQuery = `fuel=${enc(FUEL)}&fillL=${CAR.fillL}&per100Km=${CAR.per100Km}&costco=${CAR.costco}&maxDetourMin=${CAR.maxDetourMin}`;
const round = (x, d = 2) => (x == null ? null : Math.round(x * 10 ** d) / 10 ** d);
const brief = (s) => s && {
  id: s.id, brand: s.brand, name: s.name, address: s.address, priceCents: s.priceCents,
  distanceKm: round(s.distanceKm), durationMin: round(s.durationMin, 1), costDollars: s.costDollars,
  savesDollars: s.savesDollars, overDetourLimit: s.overDetourLimit,
};
const briefTrip = (s) => s && {
  id: s.id, brand: s.brand, name: s.name, address: s.address, priceCents: s.priceCents, kmAlong: round(s.kmAlong, 1),
  detourKm: round(s.detourKm, 1), detourMin: round(s.detourMin, 1), costDollars: s.costDollars, savesDollars: s.savesDollars,
};
const median = (xs) => {
  const s = [...xs].sort((a, b) => a - b);
  return s.length === 0 ? null : s.length % 2 ? s[(s.length - 1) / 2] : (s[s.length / 2 - 1] + s[s.length / 2]) / 2;
};
const priceOf = (station) => station.prices?.find((p) => p.fuel === FUEL && p.isAvailable && p.priceCents != null)?.priceCents;

async function nearYou() {
  const out = [];
  for (const p of PLACES) {
    const r = await api(`/stations/best?lat=${p.lat}&lon=${p.lon}&${carQuery}`);
    const find = (id) => r.stations.find((s) => s.id === id);
    out.push({
      place: p.name, key: p.key, latitude: p.lat, longitude: p.lon, byRoad: r.byRoad, radiusKm: r.radiusKm,
      pick: brief(r.pick), closest: brief(find(r.referenceId)), cheapest: brief(find(r.cheapestId)),
      saves: r.pick?.savesDollars ?? 0,
      // The cheapest station costs more, or saves less than the pick, once the drive is counted.
      cheapestNotWorthIt: !!r.pick && r.cheapestId !== r.pick.id,
    });
  }
  return out;
}

async function trips() {
  const out = [];
  for (const [fromKey, toKey] of TRIPS) {
    const from = at(fromKey), to = at(toKey);
    const r = await api(`/trips/best?fromLat=${from.lat}&fromLon=${from.lon}&toLat=${to.lat}&toLon=${to.lon}&${carQuery}&spareKm=${CAR.spareKm}`);
    const find = (id) => r.stations.find((s) => s.id === id);
    const pick = find(r.pickId), reference = find(r.referenceId);
    // Filling up before leaving: the cheapest station in the trip's first 10 km.
    const early = r.stations.filter((s) => s.kmAlong <= 10 && s.detourMin <= CAR.maxDetourMin)
      .sort((a, b) => a.costDollars - b.costDollars)[0];
    out.push({
      from: from.name, to: to.name, distanceKm: round(r.distanceKm, 1), durationMin: Math.round(r.durationMin),
      longTrip: r.longTrip, referenceOnTheWay: r.referenceOnTheWay, pick: briefTrip(pick), reference: briefTrip(reference),
      saves: pick?.savesDollars ?? 0,
      beforeLeaving: early && { ...briefTrip(early), costsMoreDollars: round(early.costDollars - pick.costDollars) },
      stations: r.stations.length,
      priceRange: [Math.min(...r.stations.map((s) => s.priceCents)), Math.max(...r.stations.map((s) => s.priceCents))],
    });
  }
  return out;
}

async function trends() {
  const p = at('montreal');
  const r = await api(`/stations/trends?lat=${p.lat}&lon=${p.lon}&fuel=${enc(FUEL)}&costco=false`);
  const medians = (r.last24h?.medianCents ?? []).filter((x) => x != null);
  const lows = (r.last24h?.lowestCents ?? []).filter((x) => x != null);
  return {
    place: p.name, stations: r.stations, now: r.now, yesterday: r.yesterday, lastWeek: r.lastWeek, low: r.low,
    last24h: { medianMin: Math.min(...medians), medianMax: Math.max(...medians), lowestMin: Math.min(...lows) },
    jump: r.jump && { since: r.jump.since, raised: r.jump.raised, stations: r.jump.stations, riseCents: r.jump.riseCents, usual: r.jump.usual },
    pattern: r.pattern,
  };
}

// Costco sells to members only, and Best near you leaves it out for the typical car: so do the spreads.
const membersOnly = (brand) => brand === 'Costco';

async function spreads() {
  const out = [];
  for (const region of REGIONS) {
    const rows = await api(`/prices/current?fuel=${enc(FUEL)}&region=${enc(region)}&limit=500`);
    const prices = rows.filter((x) => x.latitude != null && x.isAvailable && x.priceCents != null && !membersOnly(x.brand))
      .map((x) => x.priceCents);
    const lowest = Math.min(...prices), highest = Math.max(...prices), med = median(prices);
    out.push({
      region, stations: prices.length, lowest, median: med, highest,
      lowestVsMedianOnFill: round((med - lowest) / 100 * CAR.fillL), spreadOnFill: round((highest - lowest) / 100 * CAR.fillL),
    });
  }
  const p = at('montreal');
  const near = await api(`/stations/nearby?lat=${p.lat}&lon=${p.lon}&radiusKm=3&fuel=${enc(FUEL)}&limit=100`);
  const prices = near.filter((x) => !membersOnly(x.brand)).map(priceOf).filter((x) => x != null);
  return {
    note: 'Costco left out: it sells to members only, and Best near you leaves it out unless the car says otherwise.',
    regions: out,
    downtownMontreal: { radiusKm: 3, stations: prices.length, lowest: Math.min(...prices), highest: Math.max(...prices),
      spreadOnFill: round((Math.max(...prices) - Math.min(...prices)) / 100 * CAR.fillL) },
  };
}

async function figures() {
  const asOf = await latestImport();
  const data = {
    asOf, fuel: FUEL, car: CAR,
    nearYou: await nearYou(), trips: await trips(), trends: await trends(), spreads: await spreads(),
  };
  const saves = data.nearYou.map((n) => Number(n.saves));
  const best = Math.max(...saves);
  data.estimate = {
    fillsPerYear: 52, medianSaves: round(median(saves)), bestSaves: best,
    perYearMedian: Math.round(median(saves) * 52), perYearBest: Math.round(best * 52),
  };
  if ((await latestImport()) !== asOf) throw new Error('an import landed while the figures were read: run again (--wait-import)');
  return data;
}

// ---- The browser -----------------------------------------------------------------------------------------------------

class Cdp {
  constructor(url) {
    this.ws = new WebSocket(url);
    this.id = 0;
    this.pending = new Map();
    this.listeners = new Set();
    this.ws.onmessage = (e) => {
      const msg = JSON.parse(e.data);
      if (msg.id && this.pending.has(msg.id)) {
        const { resolve, reject, method } = this.pending.get(msg.id);
        this.pending.delete(msg.id);
        msg.error ? reject(new Error(`${method}: ${msg.error.message}`)) : resolve(msg.result);
      } else {
        for (const fn of this.listeners) fn(msg);
      }
    };
  }

  open() {
    return new Promise((resolve, reject) => { this.ws.onopen = resolve; this.ws.onerror = reject; });
  }

  send(method, params = {}, sessionId) {
    const id = ++this.id;
    this.ws.send(JSON.stringify({ id, method, params, ...(sessionId ? { sessionId } : {}) }));
    return new Promise((resolve, reject) => this.pending.set(id, { resolve, reject, method }));
  }

  close() { this.ws.close(); }
}

async function launch(lang, port) {
  const locale = lang === 'fr' ? 'fr-CA' : 'en-CA';
  const profile = mkdtempSync(join(tmpdir(), 'essence-shots-'));
  const proc = spawn(CHROME, [
    '--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, '--no-first-run',
    '--no-default-browser-check', '--hide-scrollbars', '--force-color-profile=srgb', `--lang=${locale}`,
    `--accept-lang=${locale},${lang}`, 'about:blank',
  ], { stdio: 'ignore' });
  let url;
  for (let i = 0; i < 100 && !url; i++) {
    try { url = (await (await fetch(`http://127.0.0.1:${port}/json/version`)).json()).webSocketDebuggerUrl; } catch { await sleep(200); }
  }
  if (!url) throw new Error(`Chrome didn't start (${CHROME})`);
  const cdp = new Cdp(url);
  await cdp.open();
  return { cdp, lang, locale, close: () => { cdp.close(); proc.kill(); setTimeout(() => rmSync(profile, { recursive: true, force: true }), 2000); } };
}

const money = (lang, x) => (lang === 'fr' ? `${Number(x).toFixed(2).replace('.', ',')} $` : `$${Number(x).toFixed(2)}`);
const norm = (s) => s.replace(/\s+/g, ' ');

async function shoot(browser, shot) {
  const { cdp, lang, locale } = browser;
  const { targetId } = await cdp.send('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await cdp.send('Target.attachToTarget', { targetId, flatten: true });
  const s = (method, params) => cdp.send(method, params, sessionId);
  const inflight = new Set();
  const onEvent = (msg) => {
    if (msg.sessionId !== sessionId) return;
    if (msg.method === 'Network.requestWillBeSent' && msg.params.type !== 'WebSocket') inflight.add(msg.params.requestId);
    if (msg.method === 'Network.loadingFinished' || msg.method === 'Network.loadingFailed') inflight.delete(msg.params.requestId);
  };
  cdp.listeners.add(onEvent);
  const evaluate = async (expression) => {
    const r = await s('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
    if (r.exceptionDetails) throw new Error(`${shot.name}: ${r.exceptionDetails.exception?.description ?? r.exceptionDetails.text}`);
    return r.result.value;
  };
  const quiet = async (ms = 1500) => {
    let since = Date.now();
    for (const end = Date.now() + 30000; Date.now() < end; await sleep(100)) {
      if (inflight.size > 0) since = Date.now();
      else if (Date.now() - since >= ms) return;
    }
  };
  try {
    await s('Page.enable');
    await s('Runtime.enable');
    await s('Network.enable');
    await cdp.send('Browser.grantPermissions', { origin: WEB, permissions: ['geolocation'] });
    const phone = shot.device === 'phone';
    await s('Emulation.setDeviceMetricsOverride', phone
      ? { width: 390, height: 844, deviceScaleFactor: 2, mobile: true }
      : { width: 1440, height: 900, deviceScaleFactor: 1.5, mobile: false });
    if (phone) await s('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 });
    if (shot.at) await s('Emulation.setGeolocationOverride', { latitude: shot.at.lat, longitude: shot.at.lon, accuracy: 15 });
    await s('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: 'light' }, { name: 'prefers-reduced-motion', value: 'reduce' }] });
    await s('Emulation.setTimezoneOverride', { timezoneId: 'America/Toronto' });
    await s('Emulation.setLocaleOverride', { locale }).catch(() => {});
    const seed = { 'essence.fuel': FUEL, ...(shot.seed ?? {}) };
    await s('Page.addScriptToEvaluateOnNewDocument', {
      source: `if (location.origin === ${JSON.stringify(WEB)} && !sessionStorage.getItem('shots.seeded')) {
        localStorage.clear(); sessionStorage.clear(); sessionStorage.setItem('shots.seeded', '1');
        for (const [k, v] of Object.entries(${JSON.stringify(seed)})) localStorage.setItem(k, v);
      }`,
    });
    await s('Page.navigate', { url: WEB + shot.path });
    const deadline = Date.now() + 60000;
    while (!(await evaluate(shot.ready).catch(() => false))) {
      if (Date.now() > deadline) throw new Error(`${shot.name}: not ready after 60 s (${shot.ready})`);
      await sleep(250);
    }
    await quiet();
    if (shot.action) {
      await shot.action({ s, evaluate });
      await sleep(600);
      await quiet();
    }
    await sleep(700);
    if (shot.expect) {
      const text = norm(await evaluate(`document.querySelector('.pane .hero .saves')?.textContent ?? ''`));
      const want = norm(money(lang, shot.expect));
      if (!text.includes(want)) throw new Error(`${shot.name} (${lang}): the page says "${text}", the figures ${want}`);
    }
    if (shot.expectTile) {
      const [brand, cents] = shot.expectTile;
      const tile = norm(await evaluate(`[...document.querySelectorAll('.pane .tiles > *')].at(-1)?.textContent ?? ''`));
      const price = lang === 'fr' ? String(cents).replace('.', ',') : String(cents);
      if (!tile.includes(brand) || !tile.includes(price)) throw new Error(`${shot.name} (${lang}): the cheapest tile says "${tile}", the figures ${brand} ${price}`);
    }
    const clip = shot.clip ? await evaluate(shot.clip) : null;
    const { data } = await s('Page.captureScreenshot', {
      format: 'webp', quality: 82, ...(clip ? { clip: { ...clip, scale: 1 } } : {}),
    });
    const dir = lang === 'en' ? IMAGES : join(IMAGES, lang);
    mkdirSync(dir, { recursive: true });
    const file = join(dir, `${shot.name}.webp`);
    writeFileSync(file, Buffer.from(data, 'base64'));
    log(`  ${lang} ${shot.name}: ${Math.round(Buffer.byteLength(data, 'base64') / 1024)} KB`);
  } finally {
    cdp.listeners.delete(onEvent);
    await cdp.send('Target.closeTarget', { targetId }).catch(() => {});
  }
}

// The union of elements' boxes, padded: what a cropped shot keeps.
const clipOf = (selectors, pad = 12) => `(() => {
  const rects = ${JSON.stringify(selectors)}.map((q) => document.querySelector(q)?.getBoundingClientRect()).filter(Boolean);
  const x = Math.min(...rects.map((r) => r.left)) - ${pad}, y = Math.min(...rects.map((r) => r.top)) - ${pad};
  const right = Math.max(...rects.map((r) => r.right)) + ${pad}, bottom = Math.max(...rects.map((r) => r.bottom)) + ${pad};
  return { x: Math.max(0, x), y: Math.max(0, y), width: right - Math.max(0, x), height: bottom - Math.max(0, y) };
})()`;

const bestReady = `(() => !!document.querySelector('.pane .result:not(.is-loading) .hero') && !!document.querySelector('.pane .tiles')
  && document.querySelectorAll('.ess-marker').length > 3)()`;

// Drags the bottom sheet's handle up with a finger, to its expanded size.
async function expandSheet({ s, evaluate }) {
  const r = await evaluate(`(() => { const h = document.querySelector('.pane .handle') ?? document.querySelector('.pane header');
    const b = h.getBoundingClientRect(); return { x: b.left + b.width / 2, y: b.top + b.height / 2 }; })()`);
  const touch = (type, y) => s('Input.dispatchTouchEvent', { type, touchPoints: type === 'touchEnd' ? [] : [{ x: r.x, y }] });
  await touch('touchStart', r.y);
  for (let i = 1; i <= 12; i++) { await touch('touchMove', r.y - i * 40); await sleep(30); }
  await sleep(150);
  await touch('touchEnd', r.y - 480);
}

function shots(data) {
  const saving = data.nearYou.filter((n) => n.saves >= 0.25).sort((a, b) => b.saves - a.saves);
  if (saving.length < 2) throw new Error('fewer than two places where Best near you saves $0.25 or more right now');
  const [hero, second] = saving;
  const montreal = data.nearYou.find((n) => n.key === 'montreal');
  // Where the cheapest station costs the most once the drive there is counted.
  const notWorthIt = data.nearYou.filter((n) => n.cheapestNotWorthIt && n.cheapest.savesDollars < 0)
    .sort((a, b) => a.cheapest.savesDollars - b.cheapest.savesDollars)[0];
  const trip = data.trips[0];
  const places = JSON.stringify([
    { id: 'montreal', kind: 'Other', name: 'Montréal', latitude: at('montreal').lat, longitude: at('montreal').lon, address: 'Montréal' },
    { id: 'sherbrooke', kind: 'Other', name: 'Sherbrooke', latitude: at('sherbrooke').lat, longitude: at('sherbrooke').lon, address: 'Sherbrooke' },
  ]);
  const list = [
    { name: 'best-desktop', device: 'desktop', at: at(hero.key), path: '/?view=best', ready: bestReady, expect: hero.saves },
    { name: 'best-phone', device: 'phone', at: at(second.key), path: '/?view=best', ready: bestReady, expect: second.saves },
    {
      name: 'trip-desktop', device: 'desktop', at: at('montreal'), path: '/?from=montreal&to=sherbrooke', seed: { 'essence.places': places },
      ready: `location.search.includes('view=trip') && !!document.querySelector('.pane .result:not(.is-loading) .hero')`,
      expect: trip.saves >= 0.25 ? trip.saves : null,
    },
    {
      name: 'details-phone', device: 'phone', at: at(hero.key), path: `/?station=${hero.pick.id}`,
      ready: `(() => { const t = document.getElementById('ess-details-title'); return !!t && t.textContent.trim() !== '…'
        && !!document.querySelector('.pane .chart .plot path.line'); })()`,
      action: expandSheet,
    },
    {
      name: 'compare-phone', device: 'phone', at: at('montreal'), path: '/?view=compare',
      seed: { 'essence.compare': JSON.stringify(data.compare) },
      ready: `document.querySelectorAll('.pane .chart .plot path.line').length >= ${data.compare.length}
        && document.querySelectorAll('.ess-marker').length > 3`,
      action: async (page) => {
        await page.evaluate(`document.querySelector('.pane [role=radio]')?.click()`); // the first period: 7 days
        await sleep(1500);
        await expandSheet(page);
      },
    },
    {
      name: 'trends-card', device: 'desktop', at: at('montreal'), path: '/?view=best',
      ready: `${bestReady} && !!document.querySelector('.pane .trends .spark')`,
      action: ({ evaluate }) => evaluate(`document.querySelector('.pane .trends').scrollIntoView({ block: 'center' })`),
      clip: clipOf(['.pane .trends']),
    },
    {
      name: 'map-montreal', device: 'desktop', at: at('montreal'), path: '/', ready: `document.querySelectorAll('.ess-marker').length >= 15`,
      action: ({ evaluate }) => evaluate(`document.querySelector('.maplibregl-ctrl-zoom-out').click()`),
    },
  ];
  if (notWorthIt) {
    list.push({
      name: 'cheapest-not-worth-it', device: 'desktop', at: at(notWorthIt.key), path: '/?view=best', ready: bestReady,
      clip: clipOf(['.pane .hero', '.pane .tiles']), expect: notWorthIt.saves >= 0.25 ? notWorthIt.saves : null,
      expectTile: [notWorthIt.cheapest.brand, notWorthIt.cheapest.priceCents],
    });
  }
  data.shots = Object.fromEntries(list.map((x) => [x.name, x.at?.name ?? null]));
  return ONLY ? list.filter((x) => ONLY.includes(x.name)) : list;
}

// Four stations near downtown Montréal for the comparison: the pick, the closest, the cheapest and the dearest.
async function compareStations(data) {
  const m = data.nearYou.find((n) => n.key === 'montreal');
  const p = at('montreal');
  const near = await api(`/stations/nearby?lat=${p.lat}&lon=${p.lon}&radiusKm=3&fuel=${enc(FUEL)}&limit=100`);
  const first = [...new Set([m.pick?.id, m.closest?.id, m.cheapest?.id].filter(Boolean))];
  const dearest = near.filter((x) => priceOf(x) != null && !first.includes(x.id)).sort((a, b) => priceOf(b) - priceOf(a))[0];
  const ids = [...first, dearest?.id].filter(Boolean);
  const out = [];
  for (const id of ids) {
    const d = await api(`/stations/${id}`);
    out.push({ id: d.id, brand: d.brand, name: d.name, address: d.address, region: d.region, latitude: d.latitude, longitude: d.longitude, hours: null });
  }
  return out;
}

// ---- The run ---------------------------------------------------------------------------------------------------------

if (args['wait-import']) {
  const was = await latestImport();
  log('Waiting for the next import…');
  while ((await latestImport()) === was) await sleep(10000);
}
log('Reading the figures…');
const data = await figures();
data.compare = await compareStations(data);
const list = args['data-only'] ? [] : shots(data);
if (list.length) {
  const browsers = await Promise.all(LANGS.map((lang, i) => launch(lang, 9333 + i)));
  try {
    for (const shot of list) {
      log(`${shot.name}…`);
      // Each language at the same moment, in its own browser.
      await Promise.all(browsers.map((b) => shoot(b, shot)));
      await sleep(3000);
    }
  } finally {
    for (const b of browsers) b.close();
  }
  if ((await latestImport()) !== data.asOf) {
    const key = (near, trip) => JSON.stringify([near.map((n) => [n.pick, n.closest, n.cheapest]), trip.map((t) => [t.pick, t.reference])]);
    const same = key(await nearYou(), await trips()) === key(data.nearYou, data.trips);
    if (!same) throw new Error('prices changed while shooting: run again (--wait-import)');
    log('An import landed meanwhile, but Best near you and the trips say the same.');
  }
}
const { compare, ...saved } = data;
writeFileSync(join(HERE, 'savings.json'), JSON.stringify({ ...saved, compare: compare.map((c) => c.id) }, null, 2) + '\n');
log(`Figures as of ${data.asOf}: docs/screenshots/savings.json`);
