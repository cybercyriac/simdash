// Tests for the button screen layouts (src/SimDash/web/botonera.js). Run: cd tools && npm test
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const B = require('../src/SimDash/web/botonera.js');

// The stock lists as the PC sends them (id, group, big), in the order of simdash.json.
const act = (id, group, big = false) => ({ id, group, ...(big ? { big: true } : {}) });
const FORZA = [
  act('claxon', 'coche', true), act('rebobinar', 'coche', true), act('ping', 'coche'), act('camara', 'vista'), act('mirar_atras', 'vista'),
  act('mirar_izq', 'vista'), act('mirar_der', 'vista'), act('freno_mano', 'coche', true), act('modo_foto', 'vista'), act('mapa', 'menu'),
  act('mini_clasificacion', 'extra'), act('telemetria', 'extra'), act('telemetria_ant', 'extra'), act('telemetria_sig', 'extra'),
  act('anna', 'extra'), act('forza_link', 'extra'), act('opcion_1', 'menu'), act('opcion_2', 'menu'), act('opcion_3', 'menu'),
  act('opcion_4', 'menu'), act('capota', 'coche'), act('radio_sig', 'extra'), act('radio_ant', 'extra'), act('activar', 'menu'),
  act('menu_esc', 'menu', true), act('menu_espacio', 'menu'), act('menu_arriba', 'menu'), act('menu_abajo', 'menu'), act('menu_izq', 'menu'),
  act('menu_der', 'menu'), act('personalizado_1', 'personalizado'), act('personalizado_2', 'personalizado'), act('personalizado_3', 'personalizado'),
  act('obs_clip', 'obs'), act('obs_rec', 'obs'),
];
const AC = [
  act('luces', 'coche'), act('largas', 'coche'), act('rafagas', 'coche'), act('intermitente_izq', 'coche', true), act('warning', 'coche', true),
  act('intermitente_der', 'coche', true), act('claxon', 'coche', true), act('limpias_mas', 'coche'), act('limpias_menos', 'coche'),
  act('limpias_off', 'coche'), act('limitador', 'coche'), act('extra_a', 'coche'), act('camara', 'vista'), act('retrovisor', 'vista'),
  act('mirar_atras', 'vista'), act('tc_mas', 'ayudas'), act('tc_menos', 'ayudas'), act('abs_mas', 'ayudas'), act('abs_menos', 'ayudas'),
  act('guardar_clip', 'obs'), act('obs_clip', 'obs'), act('obs_rec', 'obs'),
];
// Pixel 7 sized boxes for the button area (CSS px), landscape and portrait.
const LAND = { W: 880, H: 310 }, PORT = { W: 380, H: 820 };
const MIN_TARGET = 44; // smallest comfortable touch target (CSS px)

function assertNoOverlap(places, cols) {
  const taken = new Set();
  for (const p of places) {
    assert.ok(p.col >= 1 && p.col + p.w - 1 <= cols, `${p.item.kind} inside the columns`);
    for (let y = p.row; y < p.row + p.h; y++) for (let x = p.col; x < p.col + p.w; x++) {
      const k = `${x},${y}`;
      assert.ok(!taken.has(k), `cell ${k} used twice`);
      taken.add(k);
    }
  }
}

test('unknown or missing layouts fall back to the classic grid', () => {
  assert.equal(B.normalizeLayout('volante'), 'volante');
  assert.equal(B.normalizeLayout('gigante'), null);
  assert.equal(B.plan(FORZA, undefined).kind, 'grid');
  assert.equal(B.plan(FORZA, 'nope').layout, 'clasico');
});

test('groups come out in a fixed order, own groups after the known ones', () => {
  const ids = B.groupsOf([act('a', 'Rally'), act('b', 'obs'), act('c', 'coche'), act('d'), act('e', 'menu')]).map((g) => g.id);
  assert.deepEqual(ids, ['coche', 'menu', 'personalizado', 'obs', 'Rally']);
});

test('every group has a colour, own groups always the same one', () => {
  for (const g of B.GROUPS) assert.match(B.colorOf(g), /^#[0-9a-f]{6}$/);
  assert.equal(B.colorOf('Rally'), B.colorOf('Rally'));
});

test('the Forza menu arrows become a D-pad with Enter in the middle', () => {
  const menu = B.groupsOf(FORZA).find((g) => g.id === 'menu');
  const items = B.zoneItems(menu.actions, 'volante');
  const pad = items.find((i) => i.kind === 'dpad');
  assert.ok(pad);
  assert.deepEqual(Object.keys(pad.parts).sort(), ['center', 'down', 'left', 'right', 'up']);
  assert.equal(pad.parts.center.id, 'activar');
  assert.equal(items.filter((i) => i.kind === 'btn').length, menu.actions.length - 5, 'each action exactly once');
  assert.ok(items.some((i) => i.kind === 'btn' && i.action.id === 'menu_esc' && i.w === 2 && i.h === 2), 'Esc is big, beside the pad');
});

test('one arrow alone is just a button, and arrows moved to another group take their pad with them', () => {
  assert.ok(!B.zoneItems([act('menu_arriba', 'menu'), act('mapa', 'menu')], 'volante').some((i) => i.kind === 'dpad'));
  const moved = B.zoneItems([act('menu_izq', 'coche'), act('menu_der', 'coche')], 'volante');
  assert.equal(moved[0].kind, 'dpad');
  assert.equal(moved[0].parts.center, undefined);
});

test('big buttons are 2×2 in the wheel layouts and 2×1 in the compact one', () => {
  const [w] = B.zoneItems([act('claxon', 'coche', true)], 'volante');
  const [c] = B.zoneItems([act('claxon', 'coche', true)], 'compacto');
  assert.deepEqual([w.w, w.h, c.w, c.h], [2, 2, 2, 1]);
});

test('packing never overlaps and never leaves the grid', () => {
  for (const list of [FORZA, AC]) {
    for (const g of B.groupsOf(list)) {
      for (const layout of ['volante', 'compacto']) {
        const items = B.zoneItems(g.actions, layout);
        for (let cols = Math.max(...items.map((i) => i.w)); cols <= 8; cols++) {
          const p = B.pack(items, cols);
          assert.equal(p.places.length, items.length);
          assertNoOverlap(p.places, cols);
        }
      }
    }
  }
});

test('wheel layout: the menu is the fixed zone with Forza, the car zone with AC', () => {
  const fz = B.plan(FORZA, 'volante');
  assert.equal(fz.kind, 'wheel');
  assert.equal(fz.fixed.id, 'menu');
  assert.equal(fz.tabs[0].id, 'coche', 'car buttons are the first tab');
  assert.ok(!fz.mirrored);
  const ac = B.plan(AC, 'zurdo');
  assert.equal(ac.fixed.id, 'coche');
  assert.ok(ac.mirrored);
  assert.deepEqual(ac.tabs.map((g) => g.id), ['vista', 'ayudas', 'obs']);
});

for (const [name, list] of [['Forza', FORZA], ['AC', AC]]) {
  for (const [orient, box] of [['landscape', LAND], ['portrait', PORT]]) {
    const portrait = orient === 'portrait';

    test(`${name}, ${orient}: wheel layout fits with big targets and no scrolling`, () => {
      const plan = B.plan(list, 'volante');
      const fixedItems = B.zoneItems(plan.fixed.actions, 'volante');
      const tabItems = plan.tabs.map((g) => B.zoneItems(g.actions, 'volante'));
      const s = B.wheelSplit(fixedItems, tabItems, box.W, box.H, portrait);
      assert.ok(s >= 0.3 && s <= 0.7);
      const aW = portrait ? box.W : (box.W - 12) * s, aH = portrait ? (box.H - 12) * s : box.H;
      const bW = portrait ? box.W : (box.W - 12) * (1 - s), bH = portrait ? (box.H - 12) * (1 - s) : box.H;
      const a = B.fit(fixedItems, aW - 20, aH - 30 - 20);
      assert.ok(a.cellW >= MIN_TARGET && a.cellH >= MIN_TARGET, `fixed zone cells ${a.cellW | 0}×${a.cellH | 0}`);
      for (const items of tabItems) {
        const f = B.fit(items, bW - 20, bH - 56 - 20);
        assert.ok(f.cellW >= MIN_TARGET && f.cellH >= MIN_TARGET, `tab cells ${f.cellW | 0}×${f.cellH | 0}`);
        assertNoOverlap(f.places, f.cols);
      }
    });

    test(`${name}, ${orient}: compact layout shows every button at once`, () => {
      const plan = B.plan(list, 'compacto');
      const lists = plan.zones.map((g) => B.zoneItems(g.actions, 'compacto'));
      const f = B.fitCompact(lists, box.W, box.H, portrait);
      assert.ok(f, 'a fit exists');
      assert.equal(f.zones.reduce((n, z) => n + z.places.reduce((m, p) => m + (p.item.kind === 'dpad' ? 5 : 1), 0), 0), list.length);
      // Smaller than the wheel layout, but still a finger: at least 36 px each way.
      assert.ok(f.cell.w >= 36 && f.cell.h >= 36, `compact cells ${f.cell.w | 0}×${f.cell.h | 0}`);
      for (const z of f.zones) assertNoOverlap(z.places, z.cols);
    });
  }
}
