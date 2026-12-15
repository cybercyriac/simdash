'use strict';
// simdash: button screen layouts (the "Buttons" screen of the phone). Pure logic, no DOM: which zones there are,
// what goes in each one and how big each button is. app.js draws the result. Works in the browser
// (window.Botonera) and in Node for the tests (module.exports): tools/botonera.test.mjs.
//
// Layouts:
//   clasico  - the uniform grid of earlier versions, in the order of simdash.json.
//   volante  - two zones: one fixed (the menu D-pad if there is one, else the car buttons) and, beside it, the car
//              buttons with tabs for the other groups. Big targets, for a quick look while driving.
//   zurdo    - volante mirrored: the fixed zone on the right.
//   compacto - every group at once, each in its own zone, smaller buttons. Nothing to switch.
// Every layout fits the screen: no scrolling, in landscape or portrait.

(function (root) {
  const LAYOUTS = ['clasico', 'volante', 'zurdo', 'compacto'];
  const DEFAULT_LAYOUT = 'clasico';
  const STORAGE_KEY = 'simdash.layout';

  /** Known groups in the order their zones appear. Any other name in simdash.json is a group of its own, after these. */
  const GROUPS = ['coche', 'menu', 'vista', 'ayudas', 'extra', 'personalizado', 'obs'];
  /** Fixed colours per group (not the theme's): the zone is recognised by colour at a glance. All readable on black. */
  const GROUP_COLORS = {
    coche: '#ff8a1e', menu: '#3cc3ff', vista: '#c58cff', ayudas: '#ffd21f', extra: '#46e0c8', personalizado: '#e6e8eb', obs: '#ff4d6d',
  };
  const OTHER_COLORS = ['#9be15d', '#ff9ec7', '#7aa2ff', '#f2b880'];
  const GROUP_ICONS = {
    coche: 'i-wheel', menu: 'i-dpad', vista: 'i-camera', ayudas: 'i-tc', extra: 'i-dots', personalizado: 'i-star', obs: 'i-rec',
  };

  /** The menu arrows form a real D-pad, with Enter ("activar") in the middle, when they are in the same group. */
  const DPAD = { up: 'menu_arriba', left: 'menu_izq', right: 'menu_der', down: 'menu_abajo', center: 'activar' };
  const ARROWS = ['up', 'left', 'right', 'down'];

  function normalizeLayout(v) { return LAYOUTS.includes(v) ? v : null; }

  function groupOf(a) { return (a && typeof a.group === 'string' && a.group.trim()) || 'personalizado'; }

  function colorOf(group) {
    if (GROUP_COLORS[group]) return GROUP_COLORS[group];
    let h = 0;
    for (const ch of String(group)) h = (h * 31 + ch.codePointAt(0)) >>> 0;
    return OTHER_COLORS[h % OTHER_COLORS.length];
  }

  /** [{ id, actions }] in zone order: the known groups first, then the user's own in order of appearance. */
  function groupsOf(actions) {
    const map = new Map();
    for (const a of actions) {
      const g = groupOf(a);
      if (!map.has(g)) map.set(g, []);
      map.get(g).push(a);
    }
    const known = GROUPS.filter((g) => map.has(g));
    const own = [...map.keys()].filter((g) => !GROUPS.includes(g));
    return [...known, ...own].map((id) => ({ id, actions: map.get(id) }));
  }

  /**
   * What a zone holds: a D-pad item (3×3 cells) when at least two arrows are in the group, then the buttons. Big
   * buttons are 2×2 in the wheel layouts and 2×1 in the compact one; the rest 1×1.
   */
  function zoneItems(actions, layout) {
    const byId = new Map(actions.map((a) => [a.id, a]));
    const present = ARROWS.filter((k) => byId.has(DPAD[k]));
    const items = [];
    const used = new Set();
    if (present.length >= 2) {
      const parts = {};
      for (const k of [...ARROWS, 'center']) if (byId.has(DPAD[k])) { parts[k] = byId.get(DPAD[k]); used.add(DPAD[k]); }
      items.push({ kind: 'dpad', parts, w: 3, h: 3 });
    }
    for (const a of actions) {
      if (used.has(a.id)) continue;
      const big = !!a.big;
      const w = big ? 2 : 1;
      const h = big && layout !== 'compacto' ? 2 : 1;
      items.push({ kind: 'btn', action: a, w, h });
    }
    return items;
  }

  /**
   * Places items on a grid `cols` wide, each at the first free spot from the top-left (like CSS "dense"), the big
   * ones first so the small ones fill the gaps. Returns { rows, places: [{ item, col, row }] } (1-based).
   */
  function pack(items, cols) {
    const order = items.map((item, i) => ({ item, i })).sort((a, b) => (b.item.w * b.item.h - a.item.w * a.item.h) || a.i - b.i);
    const taken = [];
    const free = (r, c, w, h) => {
      if (c + w > cols) return false;
      for (let y = r; y < r + h; y++) for (let x = c; x < c + w; x++) if (taken[y] && taken[y][x]) return false;
      return true;
    };
    const places = [];
    let rows = 0;
    for (const { item } of order) {
      const w = Math.min(item.w, cols);
      let placed = false;
      for (let r = 0; !placed; r++) {
        for (let c = 0; c + w <= cols && !placed; c++) {
          if (!free(r, c, w, item.h)) continue;
          for (let y = r; y < r + item.h; y++) { taken[y] = taken[y] || []; for (let x = c; x < c + w; x++) taken[y][x] = true; }
          places.push({ item, col: c + 1, row: r + 1, w, h: item.h });
          rows = Math.max(rows, r + item.h);
          placed = true;
        }
      }
    }
    // Back in the original order (DOM order = reading order for screen readers).
    places.sort((a, b) => items.indexOf(a.item) - items.indexOf(b.item));
    return { rows, places };
  }

  /** How good a cell size is for a finger: the smaller side counts, a bit of width is worth less than height. */
  function cellScore(w, h) { return Math.min(w, h * 1.3); }

  /**
   * The best number of columns for these items in a W×H box (gap between cells): the one whose cells are biggest.
   * Returns { cols, rows, cellW, cellH, places }.
   */
  function fit(items, W, H, gap = 8, maxCols = 12) {
    const minCols = Math.max(1, ...items.map((i) => i.w));
    let best = null;
    for (let cols = minCols; cols <= Math.max(minCols, maxCols); cols++) {
      const p = pack(items, cols);
      const rows = Math.max(1, p.rows);
      const cellW = (W - gap * (cols - 1)) / cols;
      const cellH = (H - gap * (rows - 1)) / rows;
      const score = cellScore(cellW, cellH);
      if (!best || score > best.score + 0.5) best = { cols, rows, cellW, cellH, places: p.places, score };
    }
    return best;
  }

  /**
   * Compact layout: all zones in one row (landscape) or one column (portrait) sharing the cell size. Each zone gets
   * the columns (or rows) it needs. `head` is the height of a zone title, `pad` the zone padding + border.
   * Returns { zones: [{ cols, rows, places }], cell }.
   */
  function fitCompact(zoneItemLists, W, H, portrait, opts = {}) {
    const gap = opts.gap ?? 6, zoneGap = opts.zoneGap ?? 8, head = opts.head ?? 22, pad = opts.pad ?? 8;
    const n = zoneItemLists.length;
    let best = null;
    if (!portrait) {
      for (let R = 1; R <= 8; R++) {
        const zones = zoneItemLists.map((items) => {
          const minCols = Math.max(1, ...items.map((i) => i.w));
          for (let c = minCols; ; c++) { const p = pack(items, c); if (p.rows <= R || c > 40) return { cols: c, rows: R, places: p.places }; }
        });
        if (zones.some((z) => z.places.some((p) => p.h > R))) continue;
        const C = zones.reduce((s, z) => s + z.cols, 0);
        const innerW = W - zoneGap * (n - 1) - pad * 2 * n - gap * zones.reduce((s, z) => s + z.cols - 1, 0);
        const cellW = innerW / C;
        const cellH = (H - head - pad * 2 - gap * (R - 1)) / R;
        const score = cellScore(cellW, cellH);
        if (!best || score > best.score + 0.5) best = { zones, score, cell: { w: cellW, h: cellH } };
      }
    } else {
      for (let K = 1; K <= 8; K++) {
        const zones = zoneItemLists.map((items) => {
          const p = pack(items, K);
          return { cols: K, rows: Math.max(1, p.rows), places: p.places };
        });
        if (zoneItemLists.some((items) => items.some((i) => i.w > K))) continue;
        const Rsum = zones.reduce((s, z) => s + z.rows, 0);
        const innerH = H - zoneGap * (n - 1) - (head + pad * 2) * n - gap * zones.reduce((s, z) => s + z.rows - 1, 0);
        const cellH = innerH / Rsum;
        const cellW = (W - pad * 2 - gap * (K - 1)) / K;
        const score = cellScore(cellW, cellH);
        if (!best || score > best.score + 0.5) best = { zones, score, cell: { w: cellW, h: cellH } };
      }
    }
    return best;
  }

  /**
   * The zones of a layout. clasico → { kind: 'grid' }. volante / zurdo → { kind: 'wheel', fixed, tabs, mirrored }:
   * `fixed` is the group always on screen (the menu if there is one, else the car), `tabs` the others (the car one
   * first). compacto → { kind: 'compact', zones }.
   */
  function plan(actions, layout) {
    layout = normalizeLayout(layout) || DEFAULT_LAYOUT;
    if (layout === 'clasico') return { kind: 'grid', layout };
    const groups = groupsOf(actions);
    if (layout === 'compacto') return { kind: 'compact', layout, zones: groups };
    const fixed = groups.find((g) => g.id === 'menu') || groups.find((g) => g.id === 'coche') || groups[0] || null;
    const tabs = groups.filter((g) => g !== fixed);
    return { kind: 'wheel', layout, fixed, tabs, mirrored: layout === 'zurdo' };
  }

  /**
   * Wheel layouts: how much of the width (landscape) or height (portrait) the fixed zone gets, so that both zones end
   * up with cells as big as possible. The tab zone is sized for its biggest group (no jumping when switching tabs).
   */
  function wheelSplit(fixedItems, tabItemLists, W, H, portrait, opts = {}) {
    const gap = opts.gap ?? 8, zoneGap = opts.zoneGap ?? 12, head = opts.head ?? 30, tabsH = opts.tabs ?? 52, pad = opts.pad ?? 10;
    if (!tabItemLists.length) return 1;
    if (!fixedItems.length) return 0;
    const bTop = tabItemLists.length > 1 ? tabsH : head;
    let best = null;
    for (let s = 0.3; s <= 0.701; s += 0.025) {
      const aW = portrait ? W : (W - zoneGap) * s, aH = portrait ? (H - zoneGap) * s : H;
      const bW = portrait ? W : (W - zoneGap) * (1 - s), bH = portrait ? (H - zoneGap) * (1 - s) : H;
      const a = fit(fixedItems, aW - pad * 2, aH - head - pad * 2, gap);
      const worst = Math.min(...tabItemLists.map((items) => fit(items, bW - pad * 2, bH - bTop - pad * 2, gap).score));
      const score = Math.min(a.score, worst);
      if (!best || score > best.score + 0.25) best = { s, score };
    }
    return best.s;
  }

  const api = {
    LAYOUTS, DEFAULT_LAYOUT, STORAGE_KEY, GROUPS, GROUP_COLORS, GROUP_ICONS, DPAD,
    normalizeLayout, groupOf, colorOf, groupsOf, zoneItems, pack, fit, fitCompact, plan, wheelSplit,
  };

  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.Botonera = api;
})(typeof window !== 'undefined' ? window : globalThis);
