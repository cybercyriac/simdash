// Tests for the Drift screen logic (src/SimDash/web/drift.js). Run: cd tools && npm test
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const D = require('../src/SimDash/web/drift.js');

const HZ = 30;
const STEP = 1000 / HZ;
const memory = () => { const m = new Map(); return { getItem: (k) => m.get(k) ?? null, setItem: (k, v) => m.set(k, String(v)), m }; };
const at = (y, mo, d) => () => new Date(y, mo - 1, d, 12);

/** Feeds frames from fn(i, tMs) → message, at 30 Hz, and returns every view. */
function run(tracker, seconds, fn, start = 0) {
  const views = [];
  const n = Math.round(seconds * HZ);
  for (let i = 0; i < n; i++) {
    const t = start + i * STEP;
    views.push(tracker.update({ t: 'drift', v: 1, yr: 40, thr: 0.8, ...fn(i, t) }, t));
  }
  return views;
}

/** A tidy drift: 0 → peak in 0.5 s, held, back to 0 in 0.5 s, wheel at the ideal countersteer all along. */
function cleanDrift(tracker, peak, holdS, lock = 45, start = 0) {
  const ramp = 0.5 * HZ, hold = holdS * HZ;
  const angleAt = (i) => (i < ramp ? peak * i / ramp : i < ramp + hold ? peak : Math.max(0, peak * (1 - (i - ramp - hold) / ramp)));
  return run(tracker, 1 + holdS + 0.6, (i) => { const a = angleAt(i); return { a, str: a / lock, rl: a > 8 ? 1.3 : 0.2, rr: a > 8 ? 1.2 : 0.2, yr: 25 }; }, start);
}

test('settings are clamped to sensible whole degrees', () => {
  assert.deepEqual(D.normalizeConfig({}), { zoneMin: 25, zoneMax: 50, lock: 45 });
  assert.deepEqual(D.normalizeConfig({ zoneMin: '30', zoneMax: '60', lock: '55' }), { zoneMin: 30, zoneMax: 60, lock: 55 });
  assert.deepEqual(D.normalizeConfig({ zoneMin: 1, zoneMax: 500, lock: 2 }), { zoneMin: 5, zoneMax: 120, lock: 10 });
  assert.equal(D.normalizeConfig({ zoneMin: 40, zoneMax: 20 }).zoneMax, 45, 'the zone end stays above its start');
  assert.deepEqual(D.normalizeConfig({ zoneMin: 'x', lock: null }), { zoneMin: 25, zoneMax: 50, lock: 45 });
});

test('zones: under the drift threshold, low, good and over, on both sides', () => {
  const cfg = D.normalizeConfig({});
  assert.equal(D.zoneOf(4, cfg), 'none');
  assert.equal(D.zoneOf(-18, cfg), 'low');
  assert.equal(D.zoneOf(25, cfg), 'good');
  assert.equal(D.zoneOf(-50, cfg), 'good');
  assert.equal(D.zoneOf(51, cfg), 'over');
});

test('ideal countersteer is the drift angle over the steering lock, same sign as the angle', () => {
  assert.equal(D.idealSteer(30, 45), 30 / 45);
  assert.equal(D.idealSteer(-30, 60), -0.5);
  assert.equal(D.idealSteer(80, 45), 1, 'never past full lock');
  assert.equal(D.countersteer(30, 30 / 45, 45).state, 'ok');
  assert.equal(D.countersteer(30, 0.2, 45).state, 'short');
  assert.equal(D.countersteer(30, 0.95, 45).state, 'over');
  assert.equal(D.countersteer(-30, -0.2, 45).state, 'short', 'left and right drifts are mirrored');
  assert.equal(D.countersteer(-30, 0.3, 45).state, 'short', 'steering into the drift is short, not over');
  assert.equal(D.countersteer(5, 0.3, 45).state, 'none', 'not drifting');
  assert.equal(D.countersteer(30, null, 45).state, 'none', 'no steering data');
});

test('a clean drift in the zone gives one summary and becomes the session and day best', () => {
  const storage = memory();
  const tr = D.createTracker({}, { storage, now: at(2026, 12, 18) });
  const views = cleanDrift(tr, 38, 2);
  assert.ok(views.some((v) => v.zone === 'good' && v.drifting && v.cs === 'ok'));
  assert.ok(views.every((v) => !v.spin && !v.snap));
  const ended = views.filter((v) => v.ended).map((v) => v.ended);
  assert.equal(ended.length, 1);
  const s = ended[0];
  assert.equal(s.max, 38);
  assert.ok(s.dur > 2.4 && s.dur < 3.2, `duration ${s.dur}`);
  assert.equal(s.clean, true);
  assert.equal(s.bestSession, true);
  assert.equal(s.bestDay, true);
  const last = views.at(-1);
  assert.equal(last.best.session.angle, 38);
  assert.deepEqual(JSON.parse(storage.getItem(D.BEST_KEY)), { day: '2026-12-18', angle: 38, dur: s.dur });
});

test('a drift past the good zone is not clean and does not count as a best', () => {
  const tr = D.createTracker({ zoneMax: 45 }, { storage: memory() });
  const s = cleanDrift(tr, 55, 1).find((v) => v.ended).ended;
  assert.equal(s.over, true);
  assert.equal(s.clean, false);
  assert.equal(s.bestSession, false);
});

test('a short flick is not a drift', () => {
  const tr = D.createTracker({});
  const views = run(tr, 1, (i) => ({ a: i < 9 ? 20 : 0, str: 0.4 }));
  assert.ok(views.every((v) => !v.ended), 'under the minimum duration');
});

test('going under the speed threshold ends the drift at once', () => {
  const tr = D.createTracker({});
  const views = run(tr, 1.5, (i) => (i < 30 ? { a: 30, str: 30 / 45 } : { v: 0, a: 0 }));
  const s = views.find((v) => v.ended).ended;
  assert.equal(s.max, 30);
  assert.equal(views.at(-1).zone, 'none');
});

test('spin warning: the angle runs away while the wheel is already at the ideal countersteer', () => {
  const tr = D.createTracker({});
  // 20° → 20 + 80 °/s with full ideal countersteer and plenty of yaw: more lock will not catch it.
  const views = run(tr, 1, (i, t) => { const a = 20 + 80 * t / 1000; return { a, str: Math.min(1, a / 45), yr: 90 }; });
  assert.ok(views.some((v) => v.spin), 'spin shown');
  // The warning is kept a moment so it does not flicker.
  const after = tr.update({ t: 'drift', v: 1, a: 30, str: 0.66, yr: 10 }, 1000 + STEP);
  assert.equal(after.spin, true);
});

test('no spin warning while the wheel is short of countersteer and the angle grows slowly enough', () => {
  const tr = D.createTracker({});
  const views = run(tr, 0.6, (i, t) => { const a = 20 + 60 * t / 1000; return { a, str: 0.05, yr: 80 }; });
  assert.ok(views.every((v) => !v.spin));
  assert.ok(views.some((v) => v.cs === 'short'), 'it tells you to countersteer more instead');
});

test('spin warning regardless of the wheel when the angle grows wildly or passes 100°', () => {
  const a = D.createTracker({});
  assert.ok(run(a, 0.5, (i, t) => ({ a: 20 + 200 * t / 1000, str: 0, yr: 150 })).some((v) => v.spin));
  const b = D.createTracker({});
  assert.ok(run(b, 0.3, () => ({ a: 110, str: 1, yr: 0 })).some((v) => v.spin));
});

test('rear tyres gripping again all of a sudden flash and make the drift not clean', () => {
  const tr = D.createTracker({});
  // Holding 35° with both rears sliding, then the rears grip in one frame while the angle stays up.
  const views = run(tr, 2.5, (i) => (i < 45 ? { a: 35, str: 35 / 45, rl: 1.4, rr: 1.3 } : i < 50 ? { a: 33, str: 0.7, rl: 0.2, rr: 0.25 } : { v: 1, a: 0, str: 0, rl: 0.1, rr: 0.1 }));
  assert.ok(views.some((v) => v.snap), 'snap shown');
  assert.equal(views.find((v) => v.ended).ended.clean, false);
});

test('slowly regaining grip at the end of a drift is not a snap', () => {
  const tr = D.createTracker({});
  const views = run(tr, 3, (i) => {
    const k = Math.max(0, Math.min(1, (i - 40) / 30)); // over a whole second
    return { a: 35 * (1 - k), str: (35 * (1 - k)) / 45, rl: 1.4 - 1.3 * k, rr: 1.3 - 1.2 * k };
  });
  assert.ok(views.every((v) => !v.snap));
  assert.equal(views.find((v) => v.ended).ended.clean, true);
});

test('without per-wheel slip (some AC versions) a collapsing angle counts as a snap', () => {
  const tr = D.createTracker({});
  const views = run(tr, 2, (i) => ({ a: i < 30 ? 35 : Math.max(0, 35 - (i - 30) * 9), str: 0.6 }));
  assert.ok(views.some((v) => v.snap));
  assert.equal(views[0].slipOn, false);
});

test('the day best is kept across reloads on the same day and starts over the next day', () => {
  const storage = memory();
  const one = D.createTracker({}, { storage, now: at(2026, 12, 18) });
  cleanDrift(one, 40, 1);
  const again = D.createTracker({}, { storage, now: at(2026, 12, 18) });
  const v = cleanDrift(again, 30, 0.5).at(-1);
  assert.equal(v.best.day.angle, 40, 'same day: the saved best stays');
  assert.equal(v.best.session.angle, 30, 'the session starts empty');
  const tomorrow = D.createTracker({}, { storage, now: at(2026, 12, 19) });
  assert.equal(tomorrow.update({ v: 0 }, 0).best.day.angle, 0);
});

test('reset clears the session best only', () => {
  const storage = memory();
  const tr = D.createTracker({}, { storage, now: at(2026, 12, 18) });
  cleanDrift(tr, 40, 1);
  tr.resetSession();
  const v = tr.update({ v: 0 }, 99999);
  assert.equal(v.best.session.angle, 0);
  assert.equal(v.best.day.angle, 40);
  assert.equal(v.last, null);
});

test('a broken saved best is ignored', () => {
  const storage = memory();
  storage.setItem(D.BEST_KEY, '{nope');
  const tr = D.createTracker({}, { storage, now: at(2026, 12, 18) });
  assert.deepEqual(tr.update({ v: 0 }, 0).best.day, { angle: 0, dur: 0 });
});
