'use strict';
// simdash: the "Drift" screen of the phone. Pure logic, no DOM: zone colour, ideal countersteer, spin and grip-snap
// warnings, one summary per drift and the best ones. app.js draws the result. Works in the browser (window.Drift) and
// in Node for the tests (module.exports): tools/drift.test.mjs.
//
// Input: the {"t":"drift"} message of the PC (see src/SimDash/Telemetry/Drift.cs). Common convention for every game:
// angle > 0 = the car moves towards its right (the nose points left of where it goes), steer > 0 = wheel to the right.
// So countersteering means steering with the same sign as the angle.
//
// Heuristics (simple on purpose, documented in README → Drift):
//   Ideal countersteer: the front wheels pointing where the car goes, i.e. a steering angle equal to the drift angle.
//     As a fraction of the wheel: ideal = angle / lock, where lock = the car's steering lock in degrees (per phone,
//     Settings → Drift; Forza does not send it). Within ±TOLERANCE of the wheel it is "ok"; less is "short", more "over".
//   Spin: the part of the yaw rate that does not come from following the curve is exactly how fast the drift angle
//     grows. Already in the good zone (or past it), if the angle keeps growing faster than SPIN.growth for SPIN.sustainMs
//     while the wheel is already at the ideal countersteer (or at lock) and the car yaws faster than SPIN.minYaw, more
//     countersteer will not catch it: spin warning. Also when it grows faster than SPIN.wild whatever the wheel does,
//     or once the angle passes SPIN.angle (sideways/backwards). Growing while still under the zone is just the entry.
//   Grip snap: still sideways (|angle| >= DRIFT.start), a rear tyre that was sliding (slip >= SNAP.from) grips again
//     (slip <= SNAP.to) within SNAP.ms: the car is about to snap back. Without per-wheel slip (some AC versions), the
//     angle collapsing faster than SNAP.dropRate from a real drift counts as a snap.
//   A drift starts at |angle| >= DRIFT.start and ends once it stays below DRIFT.end for DRIFT.endMs (or the car slows
//   under the speed threshold). It counts if it lasted DRIFT.minMs and reached DRIFT.minPeak. Clean = no spin warning,
//   no grip snap and the peak not past the good zone.

(function (root) {
  const STORAGE_KEY = 'simdash.drift';
  const BEST_KEY = 'simdash.driftBest';
  const DEFAULTS = { zoneMin: 25, zoneMax: 50, lock: 45 };
  const LIMITS = { zoneMin: [5, 85], zoneMax: [10, 120], lock: [10, 90] };
  const TOLERANCE = 0.08; // of the wheel, either side of the ideal
  const DRIFT = { start: 10, end: 6, endMs: 350, minMs: 500, minPeak: 15 };
  const SPIN = { growth: 45, wild: 140, angle: 100, minYaw: 30, sustainMs: 150, holdMs: 900, rateTau: 120 };
  const SNAP = { from: 1.0, to: 0.45, ms: 350, dropRate: 120, holdMs: 700 };
  const STALE_MS = 2000;

  function clamp(v, lo, hi) { return Math.min(hi, Math.max(lo, v)); }
  function num(v, def) { if (v == null || v === '') return def; const n = Number(v); return Number.isFinite(n) ? n : def; }

  /** Settings from localStorage (or anything): whole degrees inside LIMITS, zoneMax at least 5° above zoneMin. */
  function normalizeConfig(c) {
    c = c || {};
    const zoneMin = Math.round(clamp(num(c.zoneMin, DEFAULTS.zoneMin), ...LIMITS.zoneMin));
    const zoneMax = Math.round(clamp(Math.max(num(c.zoneMax, DEFAULTS.zoneMax), zoneMin + 5), ...LIMITS.zoneMax));
    const lock = Math.round(clamp(num(c.lock, DEFAULTS.lock), ...LIMITS.lock));
    return { zoneMin, zoneMax, lock };
  }

  /** 'none' (not drifting), 'low' (under the good zone), 'good' or 'over'. */
  function zoneOf(angle, cfg) {
    const a = Math.abs(angle);
    if (a < DRIFT.start) return 'none';
    if (a < cfg.zoneMin) return 'low';
    if (a <= cfg.zoneMax) return 'good';
    return 'over';
  }

  /** Ideal steering (−1…1) for this angle: front wheels along the velocity, angle / lock. */
  function idealSteer(angle, lock) { return clamp(angle / Math.max(1, lock), -1, 1); }

  /**
   * Countersteer compared with the ideal, both measured towards the drift (positive = countersteering):
   * { ideal, actual, state } with state 'none' (not drifting or no steering data), 'short', 'ok' or 'over'.
   */
  function countersteer(angle, steer, lock) {
    const ideal = idealSteer(angle, lock);
    if (steer == null || !Number.isFinite(steer) || Math.abs(angle) < DRIFT.start) return { ideal, actual: steer ?? null, state: 'none' };
    const side = Math.sign(angle);
    const want = Math.abs(ideal), have = steer * side;
    const state = have < want - TOLERANCE ? 'short' : have > want + TOLERANCE ? 'over' : 'ok';
    return { ideal, actual: steer, state };
  }

  function todayKey(d) {
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
  }

  function emptyBest() { return { angle: 0, dur: 0 }; }

  /** Keeps the better angle and the better duration among clean drifts. Returns true if anything improved. */
  function improve(best, s) {
    if (!s.clean) return false;
    let better = false;
    if (s.max > best.angle) { best.angle = s.max; better = true; }
    if (s.dur > best.dur) { best.dur = s.dur; better = true; }
    return better;
  }

  /**
   * One tracker per phone. opts.storage: { getItem, setItem } for the day best (localStorage in the browser); opts.now:
   * () => Date. update(msg, tMs) takes each {"t":"drift"} message with its arrival time and returns what to draw.
   */
  function createTracker(config, opts = {}) {
    const storage = opts.storage || null;
    const now = opts.now || (() => new Date());
    let cfg = normalizeConfig(config);
    let last = null; // { t, abs }
    let rate = 0; // d|angle|/dt, °/s, smoothed
    let spinUntil = -1, snapUntil = -1, fastSince = -1;
    let slipPeakAt = -1e9; // last time a rear tyre was sliding
    let cur = null; // the drift going on
    let lastSummary = null;
    const session = emptyBest();
    let day = loadDay();
    let lastT = -1e9;

    function loadDay() {
      const key = todayKey(now());
      try {
        const saved = storage && JSON.parse(storage.getItem(BEST_KEY) || 'null');
        if (saved && saved.day === key) return { key, angle: num(saved.angle, 0), dur: num(saved.dur, 0) };
      } catch { /* broken: start over */ }
      return { key, angle: 0, dur: 0 };
    }

    function saveDay() {
      if (!storage) return;
      try { storage.setItem(BEST_KEY, JSON.stringify({ day: day.key, angle: day.angle, dur: day.dur })); } catch { /* full or private */ }
    }

    function finish(t) {
      const c = cur;
      cur = null;
      const dur = (c.lastAt - c.start) / 1000;
      if (c.lastAt - c.start < DRIFT.minMs || c.max < DRIFT.minPeak) return null;
      const s = {
        max: Math.round(c.max), dur: Math.round(dur * 10) / 10, side: c.side,
        spin: c.spin, snap: c.snap, over: c.max > cfg.zoneMax,
        clean: !c.spin && !c.snap && c.max <= cfg.zoneMax, at: t,
      };
      if (todayKey(now()) !== day.key) day = { key: todayKey(now()), angle: 0, dur: 0 };
      s.bestSession = improve(session, s);
      s.bestDay = improve(day, s);
      if (s.bestDay) saveDay();
      lastSummary = s;
      return s;
    }

    function update(m, t) {
      const valid = !!(m && m.v);
      const angle = valid ? num(m.a, 0) : 0;
      const abs = Math.abs(angle);
      const steer = m && m.str != null ? num(m.str, null) : null;
      const yaw = num(m && m.yr, 0);
      const rl = m && m.rl != null ? num(m.rl, null) : null;
      const rr = m && m.rr != null ? num(m.rr, null) : null;
      const hasSlip = rl != null || rr != null;
      const slip = hasSlip ? Math.max(rl ?? 0, rr ?? 0) : null;
      lastT = t;

      // How fast |angle| grows (°/s), lightly smoothed. A gap in the data restarts it.
      const prevAbs = last ? last.abs : 0;
      if (last && t > last.t && t - last.t < 500) {
        const dt = t - last.t;
        const inst = (abs - last.abs) / (dt / 1000);
        rate += (inst - rate) * (1 - Math.exp(-dt / SPIN.rateTau));
      } else { rate = 0; fastSince = -1; }
      last = { t, abs };

      const cs = countersteer(angle, steer, cfg.lock);
      let ended = null;

      // Drift start / end.
      if (valid && abs >= DRIFT.start) {
        if (!cur) cur = { start: t, lastAt: t, max: abs, side: Math.sign(angle), spin: false, snap: false, belowSince: -1 };
        cur.lastAt = t;
        cur.belowSince = -1;
        cur.max = Math.max(cur.max, abs);
      } else if (cur) {
        if (!valid) ended = finish(t);
        else if (abs < DRIFT.end) {
          if (cur.belowSince < 0) cur.belowSince = t;
          else if (t - cur.belowSince >= DRIFT.endMs) ended = finish(t);
        }
      }

      // Spin warning.
      if (valid && cur) {
        const atIdeal = cs.state === 'ok' || cs.state === 'over' || (steer != null && Math.abs(steer) >= 0.95 && steer * Math.sign(angle) > 0);
        const inZone = abs >= cfg.zoneMin;
        const fast = inZone && rate >= SPIN.growth && yaw >= SPIN.minYaw && (atIdeal || steer == null);
        if (!fast) fastSince = -1;
        else if (fastSince < 0) fastSince = t;
        if ((fast && t - fastSince >= SPIN.sustainMs) || (inZone && rate >= SPIN.wild) || abs >= SPIN.angle) {
          spinUntil = t + SPIN.holdMs;
          cur.spin = true;
        }
      }

      // Rear tyres gripping again all of a sudden.
      if (hasSlip && slip >= SNAP.from) slipPeakAt = t;
      if (valid && (cur || ended)) {
        const snapped = hasSlip
          ? abs >= DRIFT.start && slip <= SNAP.to && t - slipPeakAt <= SNAP.ms
          : rate <= -SNAP.dropRate && prevAbs >= DRIFT.minPeak;
        if (snapped) {
          snapUntil = t + SNAP.holdMs;
          if (cur) cur.snap = true;
          else if (ended) { ended.snap = true; ended.clean = false; }
          slipPeakAt = -1e9;
        }
      }

      return {
        valid, angle, abs, side: Math.sign(angle),
        zone: valid ? zoneOf(angle, cfg) : 'none',
        steer, ideal: cs.ideal, cs: cs.state,
        thr: num(m && m.thr, 0), hbk: m && m.hbk != null ? num(m.hbk, 0) : null,
        rl, rr, slipOn: hasSlip,
        spin: t < spinUntil, snap: t < snapUntil,
        drifting: !!cur,
        current: cur ? { max: Math.round(cur.max), dur: Math.round((cur.lastAt - cur.start) / 100) / 10 } : null,
        ended, last: lastSummary,
        best: { session: { ...session }, day: { angle: day.angle, dur: day.dur } },
        cfg,
      };
    }

    return {
      update,
      /** No data for a while (game closed, module off): the drift going on is finished as it was. */
      stale(t) { return t - lastT > STALE_MS; },
      setConfig(c) { cfg = normalizeConfig(c); },
      get config() { return cfg; },
      resetSession() { session.angle = 0; session.dur = 0; lastSummary = null; },
    };
  }

  const api = { STORAGE_KEY, BEST_KEY, DEFAULTS, LIMITS, TOLERANCE, DRIFT, SPIN, SNAP, normalizeConfig, zoneOf, idealSteer, countersteer, createTracker, todayKey };
  if (typeof module === 'object' && module.exports) module.exports = api;
  else root.Drift = api;
})(typeof window !== 'undefined' ? window : globalThis);
