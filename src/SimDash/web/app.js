'use strict';
// simdash: web del móvil. Sin dependencias ni compilación: el exe la sirve tal cual.
// Textos: i18n.js + lang/<idioma>.json (inglés por defecto; también español, alemán y francés).

const $ = (id) => document.getElementById(id);

// ---------------------------------------------------------------- idioma
const i18n = I18N.create({}, 'en');
const tr = (key, vars) => i18n.t(key, vars);

async function fetchLang(code) {
  if (i18n.dicts[code]) return;
  const r = await fetch(`lang/${code}.json`);
  if (!r.ok) throw new Error(`lang/${code}.json: ${r.status}`);
  i18n.dicts[code] = await r.json();
}

/** Carga el idioma (y el inglés de respaldo) y repinta todos los textos. */
async function setLanguage(code, save = false) {
  code = I18N.normalize(code) || I18N.FALLBACK;
  try {
    await fetchLang(I18N.FALLBACK);
    if (code !== I18N.FALLBACK) await fetchLang(code);
  } catch (e) {
    console.warn('i18n', e);
  }
  i18n.lang = code;
  if (save) localStorage.setItem(I18N.STORAGE_KEY, code);
  document.documentElement.lang = code;
  applyStaticTexts();
}

/** Textos fijos del HTML (data-i18n…) y todo lo que se pinta desde JS. */
function applyStaticTexts() {
  for (const el of document.querySelectorAll('[data-i18n]')) el.textContent = tr(el.dataset.i18n);
  for (const el of document.querySelectorAll('[data-i18n-aria]')) el.setAttribute('aria-label', tr(el.dataset.i18nAria));
  for (const el of document.querySelectorAll('[data-i18n-title]')) el.title = tr(el.dataset.i18nTitle);
  for (const [i, b] of [...$('dots').children].entries()) b.querySelector('span').textContent = tr(pages[i].dataset.tab);
  renderLangPicker();
  renderLayoutPicker();
  if (state.info) onInfo(state.info);
  if (state.theme) onTheme(state.theme, true);
  for (const el of [$('offlineTitle'), $('offlineText'), $('driftOffTitle'), $('driftOffText')]) el._v = undefined;
  renderDrift();
  renderMusic();
  renderObs();
  if (!$('settings').hidden) renderInstallInfo();
  updateMirrorInfo();
  renderPairing();
  if (!$('mirrorMsg').hidden && mirror.msgKey) showMirrorMsg(mirror.msgKey, mirror.msgVars);
  lastMaxRpm = 0;
  schedule();
}

function renderLangPicker() {
  const box = $('langPick');
  if (!box.children.length) {
    for (const code of I18N.LANGS) {
      const b = document.createElement('button');
      b.dataset.lang = code;
      b.textContent = code.toUpperCase();
      b.title = I18N.NAMES[code];
      b.addEventListener('click', () => { vibrate(12); setLanguage(code, true); });
      box.append(b);
    }
  }
  for (const b of box.children) b.classList.toggle('on', b.dataset.lang === i18n.lang);
}

/** Avisos del PC: {"t":"aviso","msg":"…","code":"noKey","args":{"id":"…"}}. Si el móvil conoce el código, en su idioma. */
function noticeText(m) {
  const key = m.code ? `notice.${m.code}` : '';
  return key && i18n.has(key) ? tr(key, m.args) : m.msg;
}

const ICONS = {
  luces: 'i-low', largas: 'i-high', rafagas: 'i-flash', intermitente_izq: 'i-left', intermitente_der: 'i-right',
  warning: 'i-hazard', claxon: 'i-horn', limpias_mas: 'i-wiper', limpias_menos: 'i-wiper', limpias_off: 'i-wiper',
  limitador: 'i-pit', extra_a: 'i-fog', camara: 'i-camera', retrovisor: 'i-mirror', mirar_atras: 'i-back',
  guardar_clip: 'i-clip', tc_mas: 'i-tc', tc_menos: 'i-tc', abs_mas: 'i-abs', abs_menos: 'i-abs',
  obs_clip: 'i-clip', obs_rec: 'i-rec',
  // Botonera de Forza (las que comparten id con AC, como claxon o camara, ya están arriba).
  rebobinar: 'i-replay', freno_mano: 'i-handbrake', mirar_izq: 'i-left', mirar_der: 'i-right',
  radio_sig: 'i-next', radio_ant: 'i-prev', modo_foto: 'i-camera',
  // Menús de Forza: por id, así salen igual en los añadidos a mano con otro nombre.
  menu_arriba: 'i-up', menu_abajo: 'i-down', menu_izq: 'i-left', menu_der: 'i-right', menu_espacio: 'i-space',
  activar: 'i-enter', mapa: 'i-map', capota: 'i-roof', telemetria: 'i-chart', mini_clasificacion: 'i-list', ping: 'i-ping', forza_link: 'i-link',
};
const COLORS = {
  luces: 'green', largas: 'blue', rafagas: 'blue', intermitente_izq: 'green', intermitente_der: 'green', warning: 'red',
  claxon: 'cyan', limitador: 'amber', extra_a: 'green', limpias_mas: 'cyan', limpias_menos: 'cyan',
  obs_clip: 'cyan', obs_rec: 'red',
  rebobinar: 'cyan', freno_mano: 'red', anna: 'blue', forza_link: 'blue', activar: 'green',
};
// Texto corto de los botones sin icono que, con las tres primeras letras, saldrían iguales (solo con el nombre de fábrica).
// Esc de los menús de Forza: se lee igual con cualquier nombre (también el añadido a mano con ese id). Flechas y espacio: ICONS.
const SHORT_ALWAYS = { menu_esc: 'ESC' };
const SHORT = {
  opcion_1: '1', opcion_2: '2', opcion_3: '3', opcion_4: '4', telemetria_ant: 'T−', telemetria_sig: 'T+',
  personalizado_1: 'P1', personalizado_2: 'P2', personalizado_3: 'P3',
};
// Botones de OBS al final de la botonera (no son teclas: van por obs-websocket). Nombres: action.obs_* en lang/*.json.
const OBS_BUTTONS = [
  { id: 'obs_clip', name: 'OBS clip', mode: 'tap', builtin: true, obs: 'clip', group: 'obs' },
  { id: 'obs_rec', name: 'OBS record', mode: 'tap', builtin: true, obs: 'grabar', group: 'obs' },
];

const state = {
  info: null,
  tel: null,
  linkOk: false,
  lastMsg: 0,
  page: 0,
  prefs: loadPrefs(),
  pressed: new Set(),
  cspHintShown: false,
  sledHintShown: false,
  fzPeak: { car: '', kw: 0 },
  themes: new Map(), // id → tema (temas/*.json del PC)
  theme: null, // {t:"tema"}: cuál se aplica y por qué
  appliedTheme: '',
};

function loadPrefs() {
  const def = { bar: false, vibrate: true, wake: true };
  try { return Object.assign(def, JSON.parse(localStorage.getItem('simdash.prefs') || '{}')); } catch { return def; }
}
function savePrefs() { localStorage.setItem('simdash.prefs', JSON.stringify(state.prefs)); }

// ---------------------------------------------------------------- conexión
let ws = null;
let retry = 0;

function connect() {
  ws = new WebSocket(`${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/ws`);
  ws.onopen = () => { retry = 0; setLink(true); hello(ws); };
  ws.onmessage = (e) => {
    state.lastMsg = performance.now();
    let m;
    try { m = JSON.parse(e.data); } catch { return; }
    if (m.t === 'tel') { state.tel = m; schedule(); }
    else if (m.t === 'info') onInfo(m);
    else if (m.t === 'aviso') onNotice(m);
    else if (m.t === 'music') onMusic(m);
    else if (m.t === 'temas') onThemes(m);
    else if (m.t === 'tema') onTheme(m);
    else if (m.t === 'dev') devReload(m.cmd);
    else if (m.t === 'obs') onObs(m);
    else if (m.t === 'obsres') onObsReply(m);
    else if (m.t === 'acceso') onAccess(m);
    else if (m.t === 'drift') onDrift(m);
  };
  ws.onclose = () => {
    setLink(false);
    setTimeout(connect, Math.min(3000, 250 * 2 ** retry++));
  };
  ws.onerror = () => ws.close();
}

// Solo con «simdash --dev»: el PC avisa al guardar un fichero de la web. CSS → se cambia la hoja sin recargar.
function devReload(cmd) {
  if (cmd !== 'css') { location.reload(); return; }
  for (const old of document.querySelectorAll('link[rel="stylesheet"]')) {
    const url = new URL(old.href);
    url.searchParams.set('v', Date.now());
    const link = old.cloneNode();
    link.href = url.href;
    link.onload = () => { old.remove(); cssDefaults = null; lastMaxRpm = 0; schedule(); };
    old.after(link);
  }
}

function send(obj) {
  // Sin emparejar, nada que actúe sobre el PC: se ofrece emparejar (el PC lo rechazaría igualmente).
  if (needsPairing(obj)) { openPairing(); return true; }
  if (ws && ws.readyState === WebSocket.OPEN) { ws.send(JSON.stringify(obj)); return true; }
  return false;
}

function setLink(ok) {
  state.linkOk = ok;
  if (!ok) { state.tel = null; schedule(); }
  updateLinkDot();
  renderObs();
}

function updateLinkDot() {
  const dot = $('link');
  const fresh = performance.now() - state.lastMsg < 3000;
  dot.className = 'dot' + (state.linkOk && fresh ? (state.tel && state.tel.on ? ' ok' : ' wait') : '');
}

setInterval(() => {
  updateLinkDot();
  // Si el PC deja de mandar (Wi-Fi caída sin cerrar el socket), forzar reconexión.
  if (ws && ws.readyState === WebSocket.OPEN && performance.now() - state.lastMsg > 6000) ws.close();
  const d = new Date();
  setText($('clock'), `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`);
}, 1000);

// ---------------------------------------------------------------- info y botonera
function onInfo(m) {
  state.info = m;
  setText($('car'), m.car ? `${m.car}${m.track ? ' · ' + m.track : ''}` : 'simdash');
  buildButtons(m.actions || []);
  $('aboutInfo').textContent = tr('settings.about', { version: m.version || '', source: sourceText(m) });
  lastMaxRpm = 0;
  schedule();
}

/** De dónde lee el PC, para «Ajustes». Los PCs con un simdash anterior solo mandan "source" ("demo" o "ac"). */
function sourceText(m) {
  const game = m.game || m.wait || 'ac';
  if (m.source === 'demo') return game === 'forza' ? tr('source.demoForza') : tr('source.demo');
  if (game === 'forza') return tr('source.forza');
  if (game === 'auto') return tr('source.auto');
  return tr('source.ac');
}

/** Pantalla de espera según a qué juego espera el PC ("wait": ac, forza o auto). */
function waitTexts() {
  const info = state.info || {};
  const port = info.forzaPort || 5301;
  // Forza abierto pero en un menú o en pausa: no manda datos, pero su botonera sigue activa.
  if (info.forzaOpen) return [tr('off.forzaMenuTitle'), tr('off.forzaMenuText')];
  if (info.wait === 'forza') return [tr('off.waitTitleForza'), tr('off.waitTextForza', { port })];
  if (info.wait === 'auto') return [tr('off.waitTitleAuto'), tr('off.waitTextAuto', { port })];
  return [tr('off.waitTitle'), tr('off.waitText')];
}

// Clases de Forza con los colores del juego (Horizon: D…X; Motorsport: E…X).
const CLASS_COLORS = { E: '#9aa0a6', D: '#3cc3ff', C: '#ffd21f', B: '#ff8a1e', A: '#ff3b3b', S: '#b45cff', S1: '#b45cff', S2: '#3f6bff', R: '#3f6bff', P: '#2bd96b', X: '#2bd96b' };
const DRIVETRAINS = ['FWD', 'RWD', 'AWD'];

const buttons = new Map(); // id → { el, action, badge }

// ---- layouts de la botonera (botonera.js): clásico, volante, zurdo y compacto. Se elige en Ajustes, por móvil.
// Emparejado: se guarda en el PC con el móvil (como los módulos); si no, en este navegador.
const layoutPick = { local: Botonera.normalizeLayout(localStorage.getItem(Botonera.STORAGE_KEY)), server: null };
// Medidas que usa el cálculo y que pinta app.css (.zone, .zone-grid…): tienen que coincidir.
const ZONE_CSS = { gap: 8, zoneGap: 12, head: 30, tabs: 56, pad: 10 };
const COMPACT_CSS = { gap: 6, zoneGap: 8, head: 24, pad: 7 };

function buttonLayout() { return layoutPick.server || layoutPick.local || Botonera.DEFAULT_LAYOUT; }

function makeButton(a, opts = {}) {
  const el = document.createElement('button');
  el.className = 'btn' + (COLORS[a.id] ? ' ' + COLORS[a.id] : '') + (a.big ? ' big' : '');
  el.dataset.id = a.id;
  const name = actionName(a);
  const icon = ICONS[a.id];
  if (icon) {
    el.insertAdjacentHTML('beforeend', `<svg aria-hidden="true"><use href="#${icon}"/></svg>`);
  } else {
    const t = document.createElement('span');
    t.className = 'txt';
    t.textContent = SHORT_ALWAYS[a.id] || (a.builtin && SHORT[a.id]) || name.slice(0, 3).toUpperCase();
    el.append(t);
  }
  if (!opts.iconOnly) {
    const label = document.createElement('span');
    label.className = 'label';
    label.textContent = name;
    el.append(label);
  }
  el.setAttribute('aria-label', name);
  if (a.mode === 'hold') {
    const hold = document.createElement('span');
    hold.className = 'hold';
    hold.textContent = tr('btn.hold');
    el.append(hold);
  }
  const badge = document.createElement('span');
  badge.className = 'badge';
  el.append(badge);
  el.title = a.obs ? 'OBS' : a.keys ? tr('btn.key', { keys: a.keys }) : tr('btn.noKey');
  bindButton(el, a);
  buttons.set(a.id, { el, action: a, badge });
  return el;
}

/** Cruceta de menú: flechas alrededor y Enter («activar») en el centro, como un mando. */
function makeDpad(parts) {
  const pad = document.createElement('div');
  pad.className = 'dpad';
  for (const k of ['up', 'left', 'center', 'right', 'down']) {
    if (!parts[k]) continue;
    const el = makeButton(parts[k], { iconOnly: true });
    el.classList.add(`dp-${k}`);
    pad.append(el);
  }
  return pad;
}

function groupName(g) { return Botonera.GROUPS.includes(g) ? tr(`group.${g}`) : g; }

function groupHead(g, tag = 'div') {
  const el = document.createElement(tag);
  el.className = 'zone-head';
  el.insertAdjacentHTML('beforeend', `<svg aria-hidden="true"><use href="#${Botonera.GROUP_ICONS[g] || 'i-dots'}"/></svg>`);
  const s = document.createElement('span');
  s.textContent = groupName(g);
  el.append(s);
  return el;
}

/** La rejilla de un grupo: sus elementos (cruceta, botones) se colocan luego, al medir (layoutButtons). */
function makeZoneGrid(group, layout) {
  const grid = document.createElement('div');
  grid.className = 'zone-grid';
  grid.dataset.group = group.id;
  grid._items = Botonera.zoneItems(group.actions, layout);
  for (const item of grid._items) {
    item.el = item.kind === 'dpad' ? makeDpad(item.parts) : makeButton(item.action);
    grid.append(item.el);
  }
  return grid;
}

function makeZone(group, layout) {
  const zone = document.createElement('section');
  zone.className = 'zone';
  zone.dataset.group = group.id;
  zone.style.setProperty('--gc', Botonera.colorOf(group.id));
  zone.setAttribute('aria-label', groupName(group.id));
  zone.append(groupHead(group.id), makeZoneGrid(group, layout));
  return zone;
}

/** Zona con pestañas (volante): el resto de grupos, uno a la vista; la pestaña elegida se recuerda en el móvil. */
function makeTabsZone(groups, layout) {
  if (groups.length === 1) return makeZone(groups[0], layout);
  const zone = document.createElement('section');
  zone.className = 'zone tabbed';
  const bar = document.createElement('nav');
  bar.className = 'zone-tabs';
  zone.append(bar);
  for (const g of groups) {
    const tab = groupHead(g.id, 'button');
    tab.className = 'ztab';
    tab.setAttribute('aria-label', groupName(g.id));
    tab.setAttribute('role', 'tab');
    tab.dataset.group = g.id;
    tab.style.setProperty('--gc', Botonera.colorOf(g.id));
    bindTap(tab, () => selectTab(zone, g.id, true));
    bar.append(tab);
    zone.append(makeZoneGrid(g, layout));
  }
  const saved = localStorage.getItem('simdash.layoutTab');
  selectTab(zone, groups.some((g) => g.id === saved) ? saved : groups[0].id, false);
  return zone;
}

function selectTab(zone, group, save) {
  zone.dataset.group = group;
  zone.style.setProperty('--gc', Botonera.colorOf(group));
  for (const t of zone.querySelectorAll('.ztab')) { setClass(t, 'on', t.dataset.group === group); t.setAttribute('aria-selected', t.dataset.group === group); }
  for (const g of zone.querySelectorAll('.zone-grid')) g.hidden = g.dataset.group !== group;
  if (save) { localStorage.setItem('simdash.layoutTab', group); layoutButtons(); }
}

function buildButtons(actions) {
  if (obsEnabled()) actions = [...actions, ...OBS_BUTTONS];
  const grid = $('buttonGrid');
  grid.textContent = '';
  buttons.clear();
  const layout = buttonLayout();
  document.body.dataset.layout = layout;
  const plan = Botonera.plan(actions, layout);
  grid.className = `button-grid layout-${plan.kind}` + (plan.mirrored ? ' mirrored' : '');
  grid._plan = plan;
  if (plan.kind === 'grid') {
    // Clásico: la rejilla de siempre, en el orden de simdash.json.
    const n = actions.length;
    grid.style.setProperty('--cols', n <= 8 ? 4 : n <= 20 ? 5 : 6);
    for (const a of actions) grid.append(makeButton(a));
  } else if (plan.kind === 'compact') {
    for (const g of plan.zones) grid.append(makeZone(g, layout));
  } else {
    if (plan.fixed) { const z = makeZone(plan.fixed, layout); z.classList.add('fixed'); grid.append(z); }
    if (plan.tabs.length) { const z = makeTabsZone(plan.tabs, layout); z.classList.add('main'); grid.append(z); }
  }
  layoutButtons();
  if (state.tel) renderButtons(state.tel);
}

/** Coloca cada elemento en su rejilla (columna, fila y lo que ocupa) para el tamaño de pantalla de ahora. */
function placeGrid(grid, fit) {
  grid.style.gridTemplateColumns = `repeat(${fit.cols}, minmax(0, 1fr))`;
  grid.style.gridTemplateRows = `repeat(${fit.rows}, minmax(0, 1fr))`;
  for (const p of fit.places) {
    p.item.el.style.gridColumn = `${p.col} / span ${p.w}`;
    p.item.el.style.gridRow = `${p.row} / span ${p.h}`;
  }
}

function layoutButtons() {
  const grid = $('buttonGrid');
  const plan = grid._plan;
  if (!plan || plan.kind === 'grid' || !grid.clientWidth) return;
  const W = grid.clientWidth, H = grid.clientHeight;
  const portrait = H > W * 1.05;
  setClass(grid, 'portrait', portrait);
  const zones = [...grid.children];
  if (plan.kind === 'compact') {
    const lists = zones.map((z) => z.querySelector('.zone-grid')._items);
    const fit = Botonera.fitCompact(lists, W, H, portrait, COMPACT_CSS);
    if (!fit) return;
    const c = COMPACT_CSS;
    zones.forEach((z, i) => {
      const f = fit.zones[i];
      const size = portrait
        ? c.head + c.pad * 2 + f.rows * fit.cell.h + (f.rows - 1) * c.gap
        : c.pad * 2 + f.cols * fit.cell.w + (f.cols - 1) * c.gap;
      z.style.flex = i === zones.length - 1 ? `1 1 ${Math.floor(size)}px` : `0 0 ${Math.floor(size)}px`;
      placeGrid(z.querySelector('.zone-grid'), f);
    });
    return;
  }
  // Volante / zurdo: el reparto entre las dos zonas, y luego cada rejilla en el sitio que le queda.
  const fixed = grid.querySelector('.zone.fixed'), main = grid.querySelector('.zone.main');
  const tabGrids = main ? [...main.querySelectorAll('.zone-grid')] : [];
  const s = Botonera.wheelSplit(fixed ? fixed.querySelector('.zone-grid')._items : [], tabGrids.map((g) => g._items), W, H, portrait, ZONE_CSS);
  if (fixed) fixed.style.flex = `${s} 1 0`;
  if (main) main.style.flex = `${1 - s} 1 0`;
  for (const g of grid.querySelectorAll('.zone-grid')) {
    // Las rejillas escondidas (otras pestañas) tienen el mismo sitio que la visible.
    const box = g.hidden ? main.querySelector('.zone-grid:not([hidden])') : g;
    if (!box || !box.clientWidth) continue;
    placeGrid(g, Botonera.fit(g._items, box.clientWidth, box.clientHeight, ZONE_CSS.gap));
  }
}

let layoutFrame = 0;
new ResizeObserver(() => { cancelAnimationFrame(layoutFrame); layoutFrame = requestAnimationFrame(layoutButtons); }).observe($('buttonGrid'));

/** Ajustes → Botonera: el móvil elige su layout. */
function chooseLayout(v) {
  v = Botonera.normalizeLayout(v);
  if (!v || v === buttonLayout()) return;
  vibrate(12);
  layoutPick.local = v;
  localStorage.setItem(Botonera.STORAGE_KEY, v);
  if (layoutPick.server) layoutPick.server = v;
  saveLayoutOnPc(v);
  applyLayout();
}

function saveLayoutOnPc(v) {
  if (access.required && access.paired && localStorage.getItem(TOKEN_KEY) && ws && ws.readyState === WebSocket.OPEN) ws.send(JSON.stringify({ t: 'botonera', layout: v }));
}

function applyLayout() {
  if (state.info) buildButtons(state.info.actions || []);
  else document.body.dataset.layout = buttonLayout();
  renderLayoutPicker();
  lockOrientation();
}

function renderLayoutPicker() {
  const box = $('layoutPick');
  if (!box.children.length) {
    for (const v of Botonera.LAYOUTS) {
      const b = document.createElement('button');
      b.dataset.layout = v;
      b.addEventListener('click', () => chooseLayout(v));
      box.append(b);
    }
  }
  for (const b of box.children) {
    b.textContent = tr(`layout.${b.dataset.layout}`);
    b.classList.toggle('on', b.dataset.layout === buttonLayout());
  }
  // Con la botonera apagada en este móvil no hay nada que colocar.
  $('layoutRow').hidden = access.off.includes('botonera');
}

/**
 * Nombre del botón: el de simdash.json → "nombre". Las acciones incluidas que siguen con su nombre de fábrica
 * (el PC lo marca con "builtin": true) salen traducidas por su id; las que el usuario ha renombrado, tal cual.
 */
function actionName(a) {
  const key = `action.${a.id}`;
  return a.builtin && i18n.has(key) ? tr(key) : a.name;
}

function vibrate(ms) { if (state.prefs.vibrate && navigator.vibrate) navigator.vibrate(ms); }

function bindButton(el, a) {
  let active = false;
  const press = (e) => {
    if (e.button > 0) return;
    active = true;
    el.classList.add('down');
    vibrate(a.mode === 'hold' ? 25 : 14);
    if (a.mode === 'hold') { state.pressed.add(a.id); send({ t: 'a', id: a.id, p: 'down' }); }
  };
  const release = (commit) => {
    if (!active) return;
    active = false;
    el.classList.remove('down');
    // Confirmación visible al soltar (además de la vibración al apretar): un destello corto.
    if (commit && a.mode !== 'hold') { el.classList.remove('fired'); void el.offsetWidth; el.classList.add('fired'); setTimeout(() => el.classList.remove('fired'), 260); }
    if (a.mode === 'hold') { state.pressed.delete(a.id); send({ t: 'a', id: a.id, p: 'up' }); }
    else if (commit && a.obs) obsCommand(a.obs);
    else if (commit && !send({ t: 'a', id: a.id, p: 'tap' })) toast(tr('toast.noLink'));
  };
  el.addEventListener('pointerdown', press);
  el.addEventListener('pointerup', () => release(true));
  // pointercancel: el navegador se ha quedado el gesto para deslizar de pantalla → no es un toque.
  el.addEventListener('pointercancel', () => release(false));
  el.addEventListener('pointerleave', () => release(false));
}

// Si la pestaña se oculta con algo apretado (claxon), soltarlo.
document.addEventListener('visibilitychange', () => {
  if (document.visibilityState !== 'visible') {
    for (const id of state.pressed) send({ t: 'a', id, p: 'up' });
    state.pressed.clear();
  }
});

// ---------------------------------------------------------------- pintado
let pending = false;
function schedule() {
  if (!pending) { pending = true; requestAnimationFrame(render); }
}

function setText(el, v) {
  if (el._v !== v) { el._v = v; el.textContent = v; }
}
function setClass(el, cls, on) {
  if (el.classList.contains(cls) !== on) el.classList.toggle(cls, on);
}

const ARC_R = 128;
const ARC_LEN = 2 * Math.PI * ARC_R;
const ARC_SWEEP = ARC_LEN * 0.75;
let lastMaxRpm = 0;

// Luces de cambio: las pone el tema (colores por zonas, forma, si se encienden de izquierda a derecha o
// desde los lados hacia el centro, si una zona entera se enciende de golpe y a qué ritmo parpadean al cambiar).
// rank[i] = a partir de cuántas «luces de RPM» se enciende la i.
const DEFAULT_LEDS = { zonas: [{ color: '#2bff88', n: 5 }, { color: '#ffc400', n: 5 }, { color: '#ff2d2d', n: 5 }] };
const leds = { levels: 15, rank: [], els: [], blinkMs: 70 };

function ledColors(style) {
  const zones = style && style.zonas && style.zonas.length ? style.zonas : DEFAULT_LEDS.zonas;
  const half = zones.flatMap((z) => Array(z.n).fill(z.color));
  return { half, full: style && style.orden === 'centro' ? [...half, ...half.slice().reverse()] : half };
}

function buildLeds(style) {
  const box = $('leds');
  const { half, full } = ledColors(style);
  box.textContent = '';
  box.style.setProperty('--leds', full.length);
  box.dataset.forma = (style && style.forma) || 'pastilla';
  leds.levels = half.length;
  leds.rank = full.map((_, i) => (full.length === half.length ? i : Math.min(i, full.length - 1 - i)));
  if (style && style.porZonas) {
    // Una zona entera se enciende a la vez, en cuanto toca su primera luz.
    const zones = style.zonas && style.zonas.length ? style.zonas : DEFAULT_LEDS.zonas;
    const firstOfZone = [];
    let start = 0;
    for (const z of zones) { for (let k = 0; k < z.n; k++) firstOfZone.push(start); start += z.n; }
    leds.rank = leds.rank.map((r) => firstOfZone[r]);
  }
  leds.blinkMs = style && Number.isFinite(style.parpadeoMs) ? style.parpadeoMs : 70;
  leds.els = full.map((c) => {
    const el = document.createElement('i');
    el.style.setProperty('--c', c);
    box.append(el);
    return el;
  });
}

function buildTicks(maxRpm, shiftFrac) {
  const g = $('ticks');
  g.textContent = '';
  const ns = 'http://www.w3.org/2000/svg';
  const step = maxRpm > 12000 ? 2000 : 1000;
  for (let r = 0; r <= maxRpm + 1; r += step / 2) {
    const major = r % step === 0;
    const a = (135 + 270 * (r / maxRpm)) * Math.PI / 180;
    const r1 = major ? 106 : 111, r2 = 118;
    const line = document.createElementNS(ns, 'line');
    line.setAttribute('x1', 150 + r1 * Math.cos(a)); line.setAttribute('y1', 150 + r1 * Math.sin(a));
    line.setAttribute('x2', 150 + r2 * Math.cos(a)); line.setAttribute('y2', 150 + r2 * Math.sin(a));
    if (major) line.setAttribute('class', 'major');
    g.append(line);
    if (major) {
      const t = document.createElementNS(ns, 'text');
      t.setAttribute('x', 150 + 92 * Math.cos(a)); t.setAttribute('y', 150 + 92 * Math.sin(a));
      t.textContent = r / 1000;
      g.append(t);
    }
  }
  const start = Math.max(0, Math.min(1, shiftFrac));
  $('arcRed').style.strokeDasharray = `0 ${ARC_SWEEP * start} ${ARC_SWEEP * (1 - start)} ${ARC_LEN}`;

  // Barra (temas con "reloj": "barra"): escala debajo y zona roja desde el punto de cambio.
  const scale = $('tachScale');
  scale.textContent = '';
  for (let r = 0; r <= maxRpm + 1; r += step) {
    const s = document.createElement('span');
    s.style.left = `${(r / maxRpm) * 100}%`;
    s.textContent = r / 1000;
    if (r / maxRpm >= start) s.className = 'red';
    if (r === 0) s.style.transform = 'none';
    scale.append(s);
  }
  $('tachRed').style.left = `${start * 100}%`;
}

function fmtLap(ms) {
  if (!(ms > 0)) return '--:--.---';
  const m = Math.floor(ms / 60000);
  const s = (ms % 60000) / 1000;
  return `${m}:${s.toFixed(3).padStart(6, '0')}`;
}

function tempColor(t) {
  if (!(t > 1)) return '#2b2f36';
  if (t < 55) return '#2f6bff';
  if (t < 70) return '#5ec8ff';
  if (t < 96) return '#2bff88';
  if (t < 106) return '#ffc400';
  return '#ff2d2d';
}

const tyreEls = [...document.querySelectorAll('.tyre')].map((el) => ({ el, t: el.querySelector('b'), p: el.querySelector('span'), su: el.querySelector('.susp') }));

/** Deslizamiento combinado de Forza (0 agarre, 1 al límite, más de 1 patinando) → clase del texto. */
function slipClass(v) { return v >= 1 ? 'slip-high' : v >= 0.6 ? 'slip-mid' : ''; }
const tt = {
  left: $('ttLeft'), right: $('ttRight'), low: $('ttLow'), high: $('ttHigh'), fog: $('ttFog'), hazard: $('ttHazard'),
  wiper: $('ttWiper'), pit: $('ttPit'), tc: $('ttTc'), abs: $('ttAbs'),
};

function render() {
  pending = false;
  const t = state.tel;
  const on = !!(t && t.on);
  setClass(document.body, 'ac-off', !on);
  if (!state.linkOk) {
    setText($('offlineTitle'), tr('off.linkTitle'));
    setText($('offlineText'), tr('off.linkText'));
  } else {
    const [title, text] = waitTexts();
    setText($('offlineTitle'), title);
    setText($('offlineText'), text);
  }
  // Juego que se está leyendo: "gm" en cada mensaje (los PCs anteriores no lo mandan: eran siempre AC).
  const game = on ? (t.gm === 'forza' ? 'forza' : 'ac') : '';
  if (document.body.dataset.game !== game) document.body.dataset.game = game;
  const chip = $('game');
  chip.hidden = !game;
  if (game && chip._g !== `${game}|${i18n.lang}`) {
    chip._g = `${game}|${i18n.lang}`;
    chip.textContent = game === 'forza' ? 'FORZA' : 'AC';
    chip.className = `game-chip ${game}`;
    chip.title = tr(game === 'forza' ? 'game.forza' : 'game.ac');
  }
  if (!on) { renderButtons(null); return; }

  const info = state.info || {};
  const shift = info.shift || { start: 0.7, shift: 0.94 };
  const maxRpm = Math.max(1000, t.mrpm || 8000);
  if (maxRpm !== lastMaxRpm) { lastMaxRpm = maxRpm; buildTicks(maxRpm, shift.shift); }

  // Marcha, velocidad, RPM
  const gear = t.g < 0 ? 'R' : t.g === 0 ? 'N' : String(t.g);
  const speed = String(Math.round(t.spd));
  setText($('gear'), gear);
  setText($('speed'), speed);
  setText($('miniGear'), gear);
  setText($('miniSpeed'), speed);
  setText($('rpm'), String(t.rpm));
  const frac = Math.max(0, Math.min(1.02, t.rpm / maxRpm));
  $('arcVal').style.strokeDasharray = `${ARC_SWEEP * Math.min(1, frac)} ${ARC_LEN}`;
  $('tachFill').style.clipPath = `inset(0 ${(100 - Math.min(1, frac) * 100).toFixed(2)}% 0 0)`;

  // Luces de cambio
  const lit = Math.max(0, Math.min(leds.levels, Math.ceil((frac - shift.start) / (shift.shift - shift.start) * leds.levels)));
  const shiftNow = frac >= shift.shift;
  const ledBox = $('leds');
  setClass(ledBox, 'shift', shiftNow);
  setClass(ledBox, 'blink', shiftNow && leds.blinkMs > 0 && Math.floor(performance.now() / leds.blinkMs) % 2 === 0);
  for (let i = 0; i < leds.els.length; i++) setClass(leds.els[i], 'on', leds.rank[i] < lit);
  setClass($('gear'), 'shift', shiftNow && !t.lim);
  setClass($('gear'), 'limit', !!t.lim);
  if (shiftNow) schedule(); // para que parpadee aunque no lleguen datos nuevos

  $('pedThrottle').style.height = `${Math.round(t.thr * 100)}%`;
  $('pedBrake').style.height = `${Math.round(t.brk * 100)}%`;

  // Neumáticos. Forza no manda presiones: bajo la temperatura va el deslizamiento y al lado la suspensión.
  const bar = state.prefs.bar;
  const fzTyres = game === 'forza' && Array.isArray(t.sl);
  setText($('tyreUnit'), fzTyres ? tr('drive.slip') : bar ? 'bar' : 'psi');
  for (let i = 0; i < 4; i++) {
    const temp = t.tt[i], psi = t.tp[i];
    setText(tyreEls[i].t, temp > 1 ? `${Math.round(temp)}°` : '--°');
    if (fzTyres) {
      const sl = t.sl[i] || 0, su = Array.isArray(t.su) ? t.su[i] || 0 : 0;
      setText(tyreEls[i].p, sl.toFixed(2));
      tyreEls[i].p.className = slipClass(sl);
      tyreEls[i].su.style.height = `${Math.round(su * 84)}%`;
      setClass(tyreEls[i].su, 'bottom', su >= 0.95);
    } else {
      setText(tyreEls[i].p, psi > 1 ? (bar ? (psi * 0.0689476).toFixed(2) : psi.toFixed(1)) : '--');
      if (tyreEls[i].p.className) tyreEls[i].p.className = '';
    }
    const c = tempColor(temp);
    if (tyreEls[i].el._c !== c) { tyreEls[i].el._c = c; tyreEls[i].el.style.setProperty('--t', c); setClass(tyreEls[i].el, 'cold', !(temp > 1)); }
  }

  // G
  const ring = $('gdot').parentElement.clientHeight / 2 - 5;
  const gx = Math.max(-1.6, Math.min(1.6, t.gx)), gz = Math.max(-1.6, Math.min(1.6, t.gz));
  $('gdot').style.transform = `translate(${(gx / 1.6) * ring}px, ${(-gz / 1.6) * ring}px)`;
  setText($('gval'), `${Math.hypot(t.gx, t.gz).toFixed(1)} G`);

  // Vueltas
  const deltaEl = $('delta');
  if (t.d === null || t.d === undefined) {
    setText(deltaEl, '—');
    deltaEl.className = 'delta';
    $('deltaBar').style.width = '0';
  } else {
    const s = t.d / 1000;
    setText(deltaEl, `${s >= 0 ? '+' : '−'}${Math.abs(s).toFixed(2)}`);
    deltaEl.className = 'delta ' + (s < 0 ? 'faster' : s > 0.005 ? 'slower' : '');
    const w = Math.min(1, Math.abs(s) / 2) * 50;
    const b = $('deltaBar');
    b.style.width = `${w}%`;
    b.style.left = s < 0 ? `${50 - w}%` : '50%';
    b.style.background = s < 0 ? 'var(--green)' : 'var(--red)';
  }
  setText($('tCur'), fmtLap(t.cur));
  setText($('tLast'), fmtLap(t.last));
  setText($('tBest'), fmtLap(t.best));
  const laps = t.nlaps > 0 ? `${t.laps}/${t.nlaps}` : String(t.laps);
  // Forza: la posición en la carrera junto a las vueltas (en libre es 0 y no se pone).
  setText($('lapCount'), t.gm === 'forza' && t.pos > 0 ? `${laps} · P${t.pos}` : laps);

  // Combustible (Forza lo da en % del depósito: "fu":"%"; sin el formato Dash no hay dato)
  const pct = t.fu === '%';
  setText($('fuel'), pct ? (t.fmax > 0 ? `${Math.round(t.fuel)} %` : '-- %') : `${t.fuel.toFixed(1)} L`);
  const ff = t.fmax > 0 ? t.fuel / t.fmax : 0;
  $('fuelBar').style.width = `${Math.round(ff * 100)}%`;
  setClass($('fuelBar').parentElement, 'low', t.fmax > 0 && ff < 0.1);
  const lines = [];
  if (t.l100 > 0) {
    const km = Math.round(t.fuel / t.l100 * 100);
    lines.push(pct ? tr('drive.rangePct', { km, p100: t.l100.toFixed(1) }) : tr('drive.range', { km, l100: t.l100.toFixed(1) }));
  }
  if (t.fpl > 0) {
    const laps = (t.fuel / t.fpl).toFixed(1);
    lines.push(pct ? tr('drive.lapsLeftPct', { laps, fpl: t.fpl.toFixed(2) }) : tr('drive.lapsLeft', { laps, fpl: t.fpl.toFixed(2) }));
  }
  // En % (Forza) no se dice «calculando»: en muchas pruebas de Horizon la gasolina no baja nunca.
  setText($('fuelInfo'), lines.join('\n') || (t.fmax > 0 && !pct ? tr('drive.calc') : ''));

  // Testigos
  const csp = !!t.csp;
  const blinkOn = !csp || t.bp === 1;
  const turnL = csp && (t.tl || t.hz), turnR = csp && (t.tr || t.hz);
  setClass(tt.left, 'on', !!turnL); setClass(tt.left, 'phase-off', !!turnL && !blinkOn);
  setClass(tt.right, 'on', !!turnR); setClass(tt.right, 'phase-off', !!turnR && !blinkOn);
  setClass(tt.low, 'on', csp && !!t.lt);
  setClass(tt.high, 'on', csp && !!t.hb);
  setClass(tt.fog, 'on', csp && !!t.xa);
  setClass(tt.hazard, 'on', csp && !!t.hz && blinkOn);
  setClass(tt.wiper, 'on', csp && t.wp > 0);
  setText($('wiperMode'), csp && t.wp > 0 ? String(t.wp) : '');
  setClass(tt.pit, 'on', !!t.pit);
  setTelltaleAid(tt.tc, t.tc, csp && t.tci, csp && t.tcms > 0 ? t.tcm : null, $('tcMode'));
  setTelltaleAid(tt.abs, t.abs, csp && t.absi, csp && t.absms > 0 ? t.absm : null, $('absMode'));

  // Forza: clase/PI, freno de mano y tracción en lugar de los testigos de AC/CSP.
  if (game === 'forza') {
    const fz = (state.info && state.info.forza) || {};
    const cls = $('fzClass');
    setText(cls, fz.cls || '');
    cls.hidden = !fz.cls;
    $('ttClass').style.setProperty('--cls', CLASS_COLORS[fz.cls] || 'var(--line)');
    setText($('fzPi'), fz.pi > 0 ? String(fz.pi) : '');
    setText($('fzDrive'), DRIVETRAINS[fz.dt] || '');
    setClass($('ttHandbrake'), 'on', t.hbk > 0.1);
    renderForzaPower(t, fz);
    const steer = Math.max(-1, Math.min(1, t.str || 0));
    const sb = $('steerBar');
    sb.style.width = `${Math.abs(steer) * 50}%`;
    sb.style.left = steer < 0 ? `${50 + steer * 50}%` : '50%';
    $('clutchBar').style.height = `${Math.round((t.clu || 0) * 100)}%`;
    if (!state.prefs.fzNoPressure && Array.isArray(t.sl)) {
      state.prefs.fzNoPressure = true;
      savePrefs();
      toast(tr('forza.noPressure'), 9000);
    }
    if (t.sled && !state.sledHintShown) {
      state.sledHintShown = true;
      toast(tr('forza.sled'), 7000);
    }
  } else if (!csp && !state.cspHintShown && state.info && state.info.source !== 'demo') {
    state.cspHintShown = true;
    toast(tr('csp.hint'), 6000);
  }

  renderButtons(t);
}

/** Forza: potencia (CV/hp o kW, se cambia tocando), par y turbo, con una barra sobre lo máximo visto en este coche. */
function renderForzaPower(t, fz) {
  if (t.kw === undefined) {
    setText($('pwr'), '--');
    setText($('pwrSub'), '');
    $('pwrBar').style.width = '0';
    return;
  }
  const kwUnit = !!state.prefs.kw;
  const car = `${fz.ord || ''}|${fz.pi || ''}`;
  if (state.fzPeak.car !== car) state.fzPeak = { car, kw: 0 };
  const kw = Math.max(0, t.kw);
  if (kw > state.fzPeak.kw) state.fzPeak.kw = kw;
  setText($('pwrUnit'), kwUnit ? tr('unit.kw') : tr('unit.hp'));
  setText($('pwr'), String(Math.round(kwUnit ? kw : kw * 1.35962)));
  const parts = [`${Math.max(0, Math.round(t.nm || 0))} N·m`];
  if (t.turbo > 0.05) parts.push(`${t.turbo.toFixed(2)} bar`);
  setText($('pwrSub'), parts.join(' · '));
  $('pwrBar').style.width = `${state.fzPeak.kw > 0 ? Math.round(kw / state.fzPeak.kw * 100) : 0}%`;
}

function setTelltaleAid(el, enabled, active, mode, modeEl) {
  setClass(el, 'ready', !!enabled && !active);
  setClass(el, 'on', !!active);
  setText(modeEl, mode === null || mode === undefined ? '' : String(mode));
}

function renderButtons(t) {
  const csp = !!(t && t.csp);
  const blinkOn = !csp || t.bp === 1;
  for (const [id, b] of buttons) {
    let on = false, phaseOff = false, badge = '';
    if (t) {
      switch (id) {
        case 'luces': on = csp && !!t.lt; break;
        case 'largas': on = csp && !!t.hb; break;
        case 'rafagas': on = state.pressed.has(id); break;
        case 'claxon': on = state.pressed.has(id) || (csp && !!t.hn); break;
        case 'intermitente_izq': on = csp && !!t.tl && !t.hz; phaseOff = on && !blinkOn; break;
        case 'intermitente_der': on = csp && !!t.tr && !t.hz; phaseOff = on && !blinkOn; break;
        case 'warning': on = csp && !!t.hz; phaseOff = on && !blinkOn; break;
        case 'limitador': on = !!t.pit; break;
        case 'extra_a': on = csp && !!t.xa; break;
        case 'limpias_mas': case 'limpias_menos': on = csp && t.wp > 0; badge = csp ? `${t.wp}/${Math.max(0, t.wpm - 1)}` : ''; break;
        case 'tc_mas': case 'tc_menos': badge = csp && t.tcms > 0 ? String(t.tcm) : ''; break;
        case 'abs_mas': case 'abs_menos': badge = csp && t.absms > 0 ? String(t.absm) : ''; break;
        default: on = state.pressed.has(id);
      }
    }
    const o = obsOn() ? obs.m : null;
    if (id === 'obs_rec') { on = !!(o && o.rec); badge = on ? fmtRec(obsRecMs()) : ''; }
    if (id === 'obs_clip') { on = !!(o && o.rb); badge = o && o.rb && o.rbSeg ? `${o.rbSeg}s` : ''; }
    setClass(b.el, 'on', on);
    setClass(b.el, 'phase-off', phaseOff);
    setText(b.badge, badge);
  }
}

// ---------------------------------------------------------------- temas
// El PC elige el tema (coche > marca > defecto, o el que fijes) y lo manda; aquí solo se aplica.
const reasonText = (r) => (r ? tr(`reason.${r}`) : '');
let themeVars = [];

/**
 * Por qué se eligió el tema, en el idioma del móvil. El PC manda {"code","car","brand","from","carId"}
 * en "porque"/"autoPorque"; los PCs con un simdash anterior solo mandan el texto en español ("detalle").
 */
function whyText(why, fallback) {
  if (!why || !why.code || !i18n.has(`why.${why.code}`)) return fallback || '';
  const from = why.from ? tr(`from.${why.from}`, { carId: why.carId }) : '';
  return tr(`why.${why.code}`, { car: why.car, brand: why.brand, from, carId: why.carId });
}

function onThemes(m) {
  state.themes = new Map((m.lista || []).map((t) => [t.id, t]));
  state.appliedTheme = '';
  if (state.theme) onTheme(state.theme, true);
  if (!$('themes').hidden) renderThemeSheet();
}

function onTheme(m, quiet = false) {
  const before = state.appliedTheme;
  state.theme = m;
  const def = state.themes.get(m.id) || state.themes.get('defecto');
  if (def && def.id !== state.appliedTheme) {
    applyTheme(def);
    if (before && !quiet) toast(tr('theme.toast', { name: def.nombre, reason: reasonText(m.motivo).toLowerCase() }));
  }
  setText($('settingsTheme'), def ? def.nombre : '—');
  if (!$('themes').hidden) renderThemeSheet();
}

// Valores del tema por defecto (los de :root en app.css), para que una muestra no herede el tema aplicado.
let cssDefaults = null;
function defaultVar(name) {
  if (!cssDefaults) {
    cssDefaults = new Map();
    for (const sheet of document.styleSheets) {
      for (const rule of sheet.cssRules) {
        if (rule.selectorText !== ':root') continue;
        for (const prop of rule.style) if (prop.startsWith('--')) cssDefaults.set(prop, rule.style.getPropertyValue(prop).trim());
      }
    }
  }
  return cssDefaults.get(name);
}

function themeVarsOf(def, complete = false) {
  const vars = Object.assign({}, def.variables || {});
  if (def.luces && def.luces.cambio && !vars['--led-shift']) vars['--led-shift'] = def.luces.cambio;
  if (complete) {
    // Lo que este tema no pone, con el valor por defecto: si no, la muestra heredaría el tema aplicado.
    for (const t of state.themes.values()) {
      for (const k of Object.keys(t.variables || {})) if (!(k in vars) && defaultVar(k) !== undefined) vars[k] = defaultVar(k);
    }
  }
  return vars;
}

function applyTheme(def) {
  const root = document.documentElement.style;
  for (const k of themeVars) root.removeProperty(k);
  themeVars = [];
  for (const [k, v] of Object.entries(themeVarsOf(def))) { root.setProperty(k, v); themeVars.push(k); }
  state.appliedTheme = def.id;
  document.body.dataset.tema = def.id;
  document.body.dataset.reloj = def.reloj || 'esfera';
  buildLeds(def.luces);
  const badge = $('badge');
  badge.textContent = def.insignia || '';
  badge.hidden = !def.insignia;
  const bg = getComputedStyle(document.documentElement).getPropertyValue('--bg').trim();
  if (bg) document.querySelector('meta[name="theme-color"]').setAttribute('content', bg);
  lastMaxRpm = 0; // repintar marcas del reloj con los colores nuevos
  schedule();
}

function openThemes() {
  $('settings').hidden = true;
  renderThemeSheet();
  $('themes').hidden = false;
}

function renderThemeSheet() {
  const m = state.theme || {};
  const def = state.themes.get(m.id);
  setText($('themeNow'), def ? def.nombre : '—');
  const auto = state.themes.get(m.auto);
  let why = `${reasonText(m.motivo)}. ${whyText(m.porque, m.detalle)}`;
  if ((m.motivo === 'manual' || m.motivo === 'fijado') && auto) why += ` ${tr('theme.autoWould', { name: auto.nombre, detail: whyText(m.autoPorque, m.autoDetalle) })}`;
  $('themeWhy').textContent = why.trim();
  const t = state.tel;
  const shift = (state.info && state.info.shift) || { start: 0.7, shift: 0.94 };
  $('themeRpm').textContent = t && t.on
    ? tr('theme.rpm', { rpm: t.mrpm, source: tr(`rpmsrc.${t.mrs}`), start: Math.round(shift.start * 100), shift: Math.round(shift.shift * 100) })
    : '';
  $('btnThemeAuto').hidden = m.motivo !== 'manual';
  $('btnThemePin').hidden = !m.coche || m.motivo === 'fijado';
  $('btnThemePin').textContent = def ? tr('theme.pin', { name: def.nombre }) : tr('theme.pinGeneric');
  $('btnThemeUnpin').hidden = !m.fijado;
  $('btnDemoCar').hidden = !m.demo;

  const grid = $('themeGrid');
  grid.textContent = '';
  for (const th of state.themes.values()) {
    const b = document.createElement('button');
    b.className = 'swatch' + (th.id === m.id ? ' on' : '');
    for (const [k, v] of Object.entries(themeVarsOf(th, true))) b.style.setProperty(k, v);
    const { full } = ledColors(th.luces);
    const stops = full.map((c, i) => `${c} ${(i / full.length) * 100}% ${((i + 1) / full.length) * 100}%`).join(', ');
    b.innerHTML = '<span class="sw-name"></span><span class="sw-gear">3</span><span class="sw-kind"></span><span class="sw-leds"></span><span class="sw-tags"></span>';
    b.querySelector('.sw-name').textContent = th.nombre;
    b.querySelector('.sw-kind').textContent = th.tipo ? tr(`kind.${th.tipo}`) : '';
    b.querySelector('.sw-leds').style.background = `linear-gradient(90deg, ${stops})`;
    const tags = [];
    if (th.id === m.auto) tags.push(tr('theme.tagAuto'));
    if (th.id === m.fijado) tags.push(tr('theme.tagPinned'));
    for (const tag of tags) { const s = document.createElement('span'); s.textContent = tag; b.querySelector('.sw-tags').append(s); }
    b.addEventListener('click', () => { vibrate(12); send({ t: 'tema', cmd: 'elegir', id: th.id }); });
    grid.append(b);
  }
}

$('btnTheme').addEventListener('click', openThemes);
$('btnOpenThemes').addEventListener('click', openThemes);
$('btnCloseThemes').addEventListener('click', () => { $('themes').hidden = true; });
$('themes').addEventListener('click', (e) => { if (e.target === $('themes')) $('themes').hidden = true; });
$('btnThemeAuto').addEventListener('click', () => { vibrate(12); send({ t: 'tema', cmd: 'auto' }); });
$('btnThemePin').addEventListener('click', () => {
  vibrate(20);
  if (send({ t: 'tema', cmd: 'fijar' })) toast(tr('theme.pinned'));
});
$('btnThemeUnpin').addEventListener('click', () => { vibrate(12); send({ t: 'tema', cmd: 'soltar' }); });
$('btnDemoCar').addEventListener('click', () => { vibrate(12); send({ t: 'demo', cmd: 'coche' }); });

// ---------------------------------------------------------------- música
const music = { m: null, at: 0, art: '' };

function onMusic(m) {
  music.m = m;
  music.at = performance.now();
  renderMusic();
}

function fmtTime(s) {
  s = Math.max(0, Math.floor(s));
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
}

function renderMusic() {
  const m = music.m;
  const on = !!(m && m.on);
  setText($('musicApp'), on ? (m.app || tr('music.app')) : tr('music.nothing'));
  setText($('musicTitle'), on ? (m.title || tr('music.untitled')) : tr('music.putOn'));
  setText($('musicArtist'), on ? [m.artist, m.album].filter(Boolean).join(' · ') : tr('music.hint'));
  $('playIcon').setAttribute('href', on && m.playing ? '#i-pause' : '#i-play');
  const art = on ? m.art : '';
  if (art !== music.art) {
    music.art = art;
    const img = $('cover');
    if (art) {
      img.src = `/api/caratula?k=${art}`;
    } else {
      img.removeAttribute('src');
      img.classList.remove('on');
    }
  }
  updateMusicProgress();
}

$('cover').addEventListener('load', () => $('cover').classList.add('on'));
$('cover').addEventListener('error', () => $('cover').classList.remove('on'));

function updateMusicProgress() {
  const m = music.m;
  if (!m || !m.on) {
    setText($('musicPos'), '0:00');
    setText($('musicDur'), '0:00');
    $('musicBar').style.width = '0';
    return;
  }
  let pos = m.pos + (m.playing ? (performance.now() - music.at) / 1000 : 0);
  if (m.dur > 0) pos = Math.min(pos, m.dur);
  setText($('musicPos'), fmtTime(pos));
  setText($('musicDur'), m.dur > 0 ? fmtTime(m.dur) : '--:--');
  $('musicBar').style.width = m.dur > 0 ? `${(pos / m.dur) * 100}%` : '0';
}
setInterval(updateMusicProgress, 500);

for (const b of document.querySelectorAll('[data-cmd]')) {
  b.addEventListener('pointerdown', () => { b.classList.add('down'); vibrate(12); });
  const up = (commit) => {
    if (!b.classList.contains('down')) return;
    b.classList.remove('down');
    if (!commit) return;
    if (!send({ t: 'm', cmd: b.dataset.cmd })) { toast(tr('toast.noLink')); return; }
    // Respuesta inmediata en el botón; el PC confirma al momento.
    if (b.dataset.cmd === 'toggle' && music.m && music.m.on) {
      updateMusicProgress();
      music.m.pos += music.m.playing ? (performance.now() - music.at) / 1000 : 0;
      music.at = performance.now();
      music.m.playing = music.m.playing ? 0 : 1;
      renderMusic();
    }
  };
  b.addEventListener('pointerup', () => up(true));
  b.addEventListener('pointercancel', () => up(false));
  b.addEventListener('pointerleave', () => up(false));
}

// ---------------------------------------------------------------- OBS
// El PC habla con OBS (obs-websocket) y manda su estado; aquí se pinta y se mandan los botones.
// Los textos del PC llegan como código (obs.<code> en lang/*.json) con {arg}; "msg" en español es el respaldo.
const obs = { m: null, at: 0, scenesKey: null };
const OBS_TITLE = { conectando: 'obs.title.conectando', cerrado: 'obs.title.cerrado', 'contraseña': 'obs.title.auth', desactivado: 'obs.title.desactivado' };

function obsEnabled() { return !!(obs.m && obs.m.estado !== 'desactivado'); }
function obsOn() { return !!(obs.m && obs.m.estado === 'ok'); }
function obsRecMs() {
  const m = obs.m;
  if (!m || !m.rec) return 0;
  return m.recMs + (m.recPausa ? 0 : performance.now() - obs.at);
}
function fmtRec(ms) {
  const s = Math.floor(ms / 1000);
  const h = Math.floor(s / 3600), mm = Math.floor(s / 60) % 60, ss = String(s % 60).padStart(2, '0');
  return h ? `${h}:${String(mm).padStart(2, '0')}:${ss}` : `${mm}:${ss}`;
}
/** Texto de un código de OBS en el idioma del móvil; si no lo conoce, el español del PC. */
function obsText(code, arg, fallback) {
  const key = code ? `obs.${code}` : '';
  return key && i18n.has(key) ? tr(key, { arg }) : fallback || '';
}

function onObs(m) {
  const wasEnabled = obsEnabled();
  obs.m = m;
  obs.at = performance.now();
  if (obsEnabled() !== wasEnabled && state.info) buildButtons(state.info.actions || []);
  renderObs();
  schedule();
}

function onObsReply(m) {
  if (m.ofrecer === 'replay_on') { offerReplay(); return; }
  let text = m.code === 'notConnected' && obs.m ? obsStateText() : obsText(m.code, m.arg, m.msg);
  // Fallos con el motivo de OBS (en inglés): «No se pudo…: motivo».
  if (/Failed$/.test(m.code || '') && m.arg) text += `: ${m.arg}`;
  if (text) toast(text, m.ok ? 2500 : 5000);
  if (!m.ok) vibrate([40, 60, 40]);
}

function onNotice(m) {
  toast(noticeText(m), m.code === 'obs.clipSaved' ? 4000 : 2500);
  if (m.code === 'obs.clipSaved') {
    // Se nota sin mirar: doble vibración y el botón en verde un momento.
    vibrate([30, 50, 30]);
    $('obsClip').classList.add('flash');
    setTimeout(() => $('obsClip').classList.remove('flash'), 1200);
  }
}

function obsStateText() {
  const m = obs.m || {};
  return obsText(m.code, m.arg, m.msg);
}

function obsCommand(cmd, arg) {
  const m = obs.m;
  // Clip con el replay buffer apagado: ofrecer encenderlo sin esperar al PC.
  if (cmd === 'clip' && obsOn() && !m.rb && m.rbOk) { offerReplay(); return; }
  if (!send({ t: 'obs', cmd, id: arg })) { toast(tr('toast.noLink')); return; }
  if (cmd === 'clip') toast(tr('obs.saving'), 1500);
}

function offerReplay() {
  vibrate([40, 60, 40]);
  $('obsOfferText').textContent = `${tr('obs.replayOff')}. ${tr('obs.offerText')}`;
  $('obsOffer').hidden = false;
}

function renderObs() {
  const m = obs.m || { estado: 'conectando' };
  const on = obsOn();
  setClass($('obsOff'), 'show', !on || !state.linkOk);
  if (!state.linkOk) {
    setText($('obsOffTitle'), tr('off.linkTitle'));
    setText($('obsOffText'), tr('off.linkText'));
  } else if (!on) {
    setText($('obsOffTitle'), tr(OBS_TITLE[m.estado] || 'obs.notConnected'));
    setText($('obsOffText'), obsStateText());
  }

  // Clip
  setClass($('obsClip'), 'off', on && !m.rb);
  setText($('obsClipSub'), !on ? 'OBS' : m.rb ? (m.rbSeg ? tr('obs.clipSub', { s: m.rbSeg }) : tr('obs.clipSubAny')) : tr(m.rbOk ? 'obs.clipSubOff' : 'obs.clipSubNotSet'));

  // Grabar
  const rec = !!(on && m.rec);
  setClass($('obsRec'), 'on', rec);
  setClass($('obsRec'), 'paused', rec && !!m.recPausa);
  setText($('obsRecLabel'), tr(rec ? (m.recPausa ? 'obs.paused' : 'obs.stop') : 'obs.record'));
  updateObsTimes();

  // Replay buffer y micro
  setClass($('obsReplay'), 'on', on && !!m.rb);
  setClass($('obsReplay'), 'na', on && !m.rbOk);
  setText($('obsReplayState'), !on ? '—' : tr(m.rb ? 'obs.on' : m.rbOk ? 'obs.off' : 'obs.notSet'));
  const hasMic = on && !!m.mic;
  setClass($('obsMic'), 'on', hasMic && !m.micMute);
  setClass($('obsMic'), 'muted', hasMic && !!m.micMute);
  setClass($('obsMic'), 'na', on && !m.mic);
  setText($('obsMicName'), hasMic ? m.mic : tr('obs.mic'));
  setText($('obsMicState'), !on ? '—' : tr(!m.mic ? 'obs.micNone' : m.micMute ? 'obs.micMuted' : 'obs.micOpen'));
  $('obsMicIcon').setAttribute('href', hasMic && m.micMute ? '#i-mic-off' : '#i-mic');

  // Escenas
  setText($('obsVer'), on && m.ver ? `OBS ${m.ver}` : '');
  const scenes = on ? m.escenas || [] : [];
  const key = `${i18n.lang}\n${scenes.join('\n')}`;
  const list = $('obsScenes');
  if (key !== obs.scenesKey) {
    obs.scenesKey = key;
    list.textContent = '';
    for (const name of scenes) {
      const b = document.createElement('button');
      b.className = 'scene';
      b.textContent = name;
      b.dataset.scene = name;
      bindTap(b, () => { if (obs.m && obs.m.escena !== name) obsCommand('escena', name); });
      list.append(b);
    }
    if (on && !scenes.length) {
      const empty = document.createElement('span');
      empty.className = 'scene-empty';
      empty.textContent = tr('obs.noScenes');
      list.append(empty);
    }
  }
  for (const b of list.children) if (b.dataset.scene !== undefined) setClass(b, 'on', b.dataset.scene === m.escena);

  // Barra de arriba
  $('pillRec').hidden = !rec;
  setClass($('pillRec'), 'paused', rec && !!m.recPausa);
  $('pillReplay').hidden = !(on && m.rb);
}

function updateObsTimes() {
  const rec = obsOn() && obs.m.rec;
  const t = fmtRec(obsRecMs());
  setText($('obsRecTime'), rec ? t : '');
  setText($('pillRecTime'), t);
  const b = buttons.get('obs_rec');
  if (b) setText(b.badge, rec ? t : '');
}
setInterval(() => { if (obs.m && obs.m.rec) updateObsTimes(); }, 500);

// Toque con respuesta (vibración, botón hundido); deslizar encima cambia de pantalla sin pulsar.
function bindTap(el, fn) {
  el.addEventListener('pointerdown', (e) => { if (e.button > 0) return; el.classList.add('down'); vibrate(14); });
  const up = (commit) => {
    if (!el.classList.contains('down')) return;
    el.classList.remove('down');
    if (commit) fn();
  };
  el.addEventListener('pointerup', () => up(true));
  el.addEventListener('pointercancel', () => up(false));
  el.addEventListener('pointerleave', () => up(false));
}

for (const b of document.querySelectorAll('[data-obs]')) bindTap(b, () => obsCommand(b.dataset.obs));
for (const id of ['pillRec', 'pillReplay']) $(id).addEventListener('click', () => goTo(pages.findIndex((p) => p.id === 'obs')));
$('btnObsOffer').addEventListener('click', () => { vibrate(20); $('obsOffer').hidden = true; obsCommand('replay_on'); });
$('btnObsOfferClose').addEventListener('click', () => { $('obsOffer').hidden = true; });
$('obsOffer').addEventListener('click', (e) => { if (e.target === $('obsOffer')) $('obsOffer').hidden = true; });

// ---------------------------------------------------------------- pantallas deslizables
const screens = $('screens');
const allPages = [...screens.children];
// Las pantallas que este móvil no ha apagado (ajustes → Módulos): solo esas tienen pestaña y se pueden deslizar.
const pages = [...allPages];

function buildDots() {
  const dots = $('dots');
  dots.textContent = '';
  pages.forEach((p, i) => {
    const b = document.createElement('button');
    b.innerHTML = `<i>0${i + 1}</i><span></span>`;
    b.querySelector('span').textContent = tr(p.dataset.tab);
    b.addEventListener('click', () => { vibrate(8); goTo(i); });
    dots.append(b);
  });
}

function goTo(i, smooth = true) {
  screens.scrollTo({ left: i * screens.clientWidth, behavior: smooth ? 'smooth' : 'instant' });
}

function onScroll() {
  const i = Math.round(screens.scrollLeft / Math.max(1, screens.clientWidth));
  if (i === state.page) return;
  state.page = i;
  document.body.className = document.body.className.replace(/\bpage-\d\b/g, '').trim() + ` page-${i}`;
  [...$('dots').children].forEach((d, k) => d.classList.toggle('on', k === i));
  localStorage.setItem('simdash.page', String(i));
  // En vertical solo se usa la botonera (las demás pantallas piden girar el móvil): ver app.css → #rotate.
  if (pages[i]) document.body.dataset.screen = pages[i].id;
  setMirrorVisible(pages[i] && pages[i].id === 'mirror');
}

screens.addEventListener('scroll', onScroll, { passive: true });
window.addEventListener('resize', () => { goTo(state.page, false); drawMirror(); });

// ---------------------------------------------------------------- retrovisor
// Solo se conecta (y el PC solo captura) mientras esta pantalla está a la vista.
const mirror = {
  ws: null, wanted: false, closeTimer: 0, retryTimer: 0,
  calib: false, zona: null, sel: null, status: '', msgKey: '', msgVars: null, denied: false,
  img: null, busy: false, pending: null, drawRect: null,
  frames: 0, fps: 0, fpsAt: performance.now(),
};

function setMirrorVisible(visible) {
  mirror.wanted = visible;
  clearTimeout(mirror.closeTimer);
  if (visible) openMirror();
  else mirror.closeTimer = setTimeout(() => { if (mirror.ws) mirror.ws.close(); }, 1500);
}

function openMirror() {
  if (mirror.ws || mirror.denied) return;
  const ws = new WebSocket(`${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/ws/retrovisor`);
  ws.binaryType = 'arraybuffer';
  mirror.ws = ws;
  ws.onopen = () => hello(ws);
  ws.onmessage = (e) => {
    if (typeof e.data === 'string') {
      const m = JSON.parse(e.data);
      if (m.t === 'acceso') { if (!m.emparejado || (m.modulosOff || []).includes('retrovisor')) mirrorDenied(m); }
      else onMirrorStatus(m);
    }
    else { mirror.pending = e.data; if (!mirror.busy) decodeMirror(); }
  };
  ws.onclose = () => {
    mirror.ws = null;
    if (mirror.calib) exitCalib();
    clearTimeout(mirror.retryTimer);
    if (mirror.denied) return; // sin emparejar: nada de reintentar hasta que se empareje
    showMirrorMsg(mirror.wanted ? 'mirror.retry' : '');
    if (mirror.wanted) mirror.retryTimer = setTimeout(openMirror, 1500);
  };
  ws.onerror = () => ws.close();
}

function showMirrorMsg(key, vars) {
  const el = $('mirrorMsg');
  mirror.msgKey = key;
  mirror.msgVars = vars || null;
  el.textContent = key ? tr(key, vars) : '';
  el.hidden = !key;
}

function onMirrorStatus(m) {
  mirror.zona = m.zona;
  mirror.status = m.status || '';
  if (m.status && m.status.startsWith('Error')) showMirrorMsg('mirror.error', { status: m.status });
  // Sin juego abierto el PC no captura: fuera la última imagen (que no se quede el escritorio a la vista).
  if (m.juego === false) {
    if (mirror.img && mirror.img.close) mirror.img.close();
    mirror.img = null;
    const c = $('mirrorCanvas');
    c.getContext('2d').clearRect(0, 0, c.width, c.height);
    showMirrorMsg('mirror.noGame');
  } else if (mirror.msgKey === 'mirror.noGame') showMirrorMsg('mirror.connecting');
  if (m.mode === 'calibrar') enterCalib(); else exitCalib();
  updateMirrorInfo();
}

async function decodeMirror() {
  const buf = mirror.pending;
  mirror.pending = null;
  if (!buf) return;
  mirror.busy = true;
  try {
    const kind = new Uint8Array(buf, 0, 1)[0];
    const blob = new Blob([new Uint8Array(buf, 1)], { type: kind === 1 ? 'image/jpeg' : 'image/svg+xml' });
    let img;
    if (kind === 1 && window.createImageBitmap) {
      img = await createImageBitmap(blob);
    } else {
      const url = URL.createObjectURL(blob);
      img = new Image();
      img.src = url;
      try { await img.decode(); } finally { URL.revokeObjectURL(url); }
    }
    if (mirror.img && mirror.img.close) mirror.img.close();
    mirror.img = img;
    showMirrorMsg('');
    drawMirror();
    mirror.frames++;
  } catch { /* imagen rota: se salta */ }
  finally {
    mirror.busy = false;
    if (mirror.pending) decodeMirror();
  }
}

setInterval(() => {
  const now = performance.now();
  mirror.fps = Math.round(mirror.frames * 1000 / (now - mirror.fpsAt));
  mirror.frames = 0;
  mirror.fpsAt = now;
  if (mirror.ws) updateMirrorInfo();
}, 1000);

function updateMirrorInfo() {
  const parts = [];
  if (mirror.status && !mirror.status.startsWith('Error')) parts.push(mirror.status);
  if (mirror.ws) parts.push(`${mirror.fps} fps`);
  if (mirror.calib) parts.push(tr('mirror.drag'));
  setText($('mirrorInfo'), parts.join(' · '));
}

function drawMirror() {
  const canvas = $('mirrorCanvas');
  const stage = $('mirrorStage');
  const img = mirror.img;
  if (!img || !stage.clientWidth) return;
  const dpr = window.devicePixelRatio || 1;
  const cw = stage.clientWidth, ch = stage.clientHeight;
  if (canvas.width !== Math.round(cw * dpr) || canvas.height !== Math.round(ch * dpr)) {
    canvas.width = Math.round(cw * dpr);
    canvas.height = Math.round(ch * dpr);
  }
  const iw = img.width || img.naturalWidth, ih = img.height || img.naturalHeight;
  if (!iw || !ih) return;
  const scale = Math.min(cw / iw, ch / ih);
  const w = iw * scale, h = ih * scale;
  const r = { x: (cw - w) / 2, y: (ch - h) / 2, w, h };
  mirror.drawRect = r;
  const ctx = canvas.getContext('2d');
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.fillStyle = '#000';
  ctx.fillRect(0, 0, cw, ch);
  ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(img, r.x, r.y, r.w, r.h);
  renderSel();
}

// --- ajustar zona: el PC manda la pantalla entera y se marca el retrovisor arrastrando el dedo.
function enterCalib() {
  if (!mirror.calib) mirror.sel = mirror.zona ? { ...mirror.zona } : null;
  mirror.calib = true;
  $('mirrorStage').classList.add('calib');
  $('btnCalib').hidden = true;
  $('btnCalibSave').hidden = false;
  $('btnCalibCancel').hidden = false;
  renderSel();
}

function exitCalib() {
  mirror.calib = false;
  mirror.sel = null;
  $('mirrorStage').classList.remove('calib');
  $('btnCalib').hidden = false;
  $('btnCalibSave').hidden = true;
  $('btnCalibCancel').hidden = true;
  renderSel();
}

function renderSel() {
  const el = $('mirrorSel');
  const r = mirror.drawRect, s = mirror.sel;
  if (!mirror.calib || !r || !s) { el.hidden = true; return; }
  el.hidden = false;
  el.style.left = `${r.x + s.x * r.w}px`;
  el.style.top = `${r.y + s.y * r.h}px`;
  el.style.width = `${s.w * r.w}px`;
  el.style.height = `${s.h * r.h}px`;
}

function stagePoint(e) {
  const box = $('mirrorStage').getBoundingClientRect();
  const r = mirror.drawRect || { x: 0, y: 0, w: box.width, h: box.height };
  const clamp = (v) => Math.max(0, Math.min(1, v));
  return { x: clamp((e.clientX - box.left - r.x) / r.w), y: clamp((e.clientY - box.top - r.y) / r.h) };
}

let dragFrom = null;
$('mirrorStage').addEventListener('pointerdown', (e) => {
  if (!mirror.calib) return;
  dragFrom = stagePoint(e);
  $('mirrorStage').setPointerCapture(e.pointerId);
});
$('mirrorStage').addEventListener('pointermove', (e) => {
  if (!dragFrom) return;
  const p = stagePoint(e);
  mirror.sel = { x: Math.min(dragFrom.x, p.x), y: Math.min(dragFrom.y, p.y), w: Math.abs(p.x - dragFrom.x), h: Math.abs(p.y - dragFrom.y) };
  renderSel();
});
const endDrag = () => {
  if (!dragFrom) return;
  dragFrom = null;
  if (mirror.sel && (mirror.sel.w < 0.02 || mirror.sel.h < 0.02)) mirror.sel = mirror.zona ? { ...mirror.zona } : null;
  renderSel();
};
$('mirrorStage').addEventListener('pointerup', endDrag);
$('mirrorStage').addEventListener('pointercancel', endDrag);

function mirrorSend(obj) {
  if (mirror.ws && mirror.ws.readyState === WebSocket.OPEN) { mirror.ws.send(JSON.stringify(obj)); return true; }
  toast(tr('mirror.noLink'));
  return false;
}

$('btnCalib').addEventListener('click', () => { vibrate(12); if (mirrorSend({ cmd: 'calibrar' })) enterCalib(); });
$('btnCalibCancel').addEventListener('click', () => { vibrate(12); mirrorSend({ cmd: 'normal' }); exitCalib(); });
$('btnCalibSave').addEventListener('click', () => {
  vibrate(20);
  const s = mirror.sel;
  if (!s) { toast(tr('mirror.markFirst')); return; }
  if (mirrorSend({ cmd: 'zona', x: s.x, y: s.y, w: s.w, h: s.h })) { exitCalib(); toast(tr('mirror.saved')); }
});


// ---------------------------------------------------------------- pantalla completa y pantalla encendida
let wakeLock = null;
let wakeVideoReady = false;

async function keepAwake() {
  if (!state.prefs.wake) {
    if (wakeLock) { wakeLock.release(); wakeLock = null; }
    $('keepAwake').pause();
    return;
  }
  if ('wakeLock' in navigator && window.isSecureContext) {
    try {
      wakeLock = await navigator.wakeLock.request('screen');
      wakeLock.addEventListener('release', () => { wakeLock = null; });
      return;
    } catch { /* sin permiso: plan B */ }
  }
  // Plan B sin HTTPS: Chrome mantiene la pantalla encendida mientras se reproduce un vídeo de tipo
  // MediaStream en una página visible (aunque sea diminuto y mudo). Lo alimentamos con un canvas.
  const v = $('keepAwake');
  if (!wakeVideoReady) {
    const c = document.createElement('canvas');
    c.width = c.height = 2;
    const ctx = c.getContext('2d');
    const paint = () => { ctx.fillStyle = `rgb(0,0,${Math.random() * 4 | 0})`; ctx.fillRect(0, 0, 2, 2); };
    paint();
    setInterval(paint, 5000);
    v.srcObject = c.captureStream(1);
    wakeVideoReady = true;
  }
  v.play().catch(() => {});
}

function isStandalone() {
  return matchMedia('(display-mode: fullscreen)').matches || matchMedia('(display-mode: standalone)').matches;
}

async function goFullscreen() {
  try {
    if (!document.fullscreenElement && document.documentElement.requestFullscreen) {
      await document.documentElement.requestFullscreen({ navigationUI: 'hide' });
    }
    lockOrientation();
  } catch { /* el navegador no deja: no pasa nada */ }
}

/**
 * Con la botonera clásica, el móvil va en horizontal (como siempre). Los layouts de volante también sirven en vertical
 * (el móvil de pie junto al volante): entonces se deja girar.
 */
function lockOrientation() {
  const o = screen.orientation;
  if (!o) return;
  if (buttonLayout() === 'clasico') {
    if ((document.fullscreenElement || isStandalone()) && o.lock) o.lock('landscape').catch(() => {});
  } else if (o.unlock) {
    try { o.unlock(); } catch { /* sin bloqueo que quitar */ }
  }
}

document.addEventListener('pointerdown', () => {
  keepAwake();
  if (!isStandalone()) goFullscreen(); else lockOrientation();
}, { once: true, capture: true });

document.addEventListener('visibilitychange', () => {
  if (document.visibilityState === 'visible' && state.prefs.wake) keepAwake();
});

$('btnFull').addEventListener('click', () => {
  if (document.fullscreenElement) document.exitFullscreen(); else goFullscreen();
});
document.addEventListener('contextmenu', (e) => e.preventDefault());

// ---------------------------------------------------------------- emparejamiento y módulos
// Para que nadie más en la Wi-Fi pulse teclas en el PC: cada móvil se empareja una vez con un código de 6 cifras que
// enseña el PC. El token que da el PC se guarda aquí y se manda al conectar ({"t":"hola"}). Sin él, solo telemetría.
const TOKEN_KEY = 'simdash.token';
const access = { required: false, paired: true, off: [] };
const ACTING = new Set(['a', 'm', 'obs', 'tema', 'demo']);
const MODULE_PAGE = { conduccion: 'drive', drift: 'drift', botonera: 'buttons', musica: 'music', retrovisor: 'mirror', obs: 'obs' };

function hello(sock) {
  try { sock.send(JSON.stringify({ t: 'hola', token: localStorage.getItem(TOKEN_KEY) || '' })); } catch { /* cerrado */ }
}

function needsPairing(obj) {
  return access.required && !access.paired && ACTING.has(obj.t) && !(obj.t === 'a' && obj.p === 'up');
}

function onAccess(m) {
  if (m.olvidado) localStorage.removeItem(TOKEN_KEY);
  access.required = !!m.necesario;
  access.paired = !!m.emparejado;
  access.off = m.modulosOff || [];
  // Layout de la botonera guardado en el PC para este móvil. Si el PC aún no tiene ninguno, se le sube el de aquí.
  const saved = Botonera.normalizeLayout(m.botonera);
  if (saved) { layoutPick.local = saved; localStorage.setItem(Botonera.STORAGE_KEY, saved); }
  else if (access.paired && layoutPick.local) setTimeout(() => saveLayoutOnPc(layoutPick.local), 0);
  if (saved !== layoutPick.server) { layoutPick.server = saved; applyLayout(); }
  document.body.classList.toggle('unpaired', !access.paired);
  if (access.paired) {
    $('pair').hidden = true;
    if (mirror.denied && !access.off.includes('retrovisor')) { mirror.denied = false; showMirrorMsg('mirror.connecting'); if (mirror.wanted) openMirror(); }
  }
  applyModules();
  renderPairing();
}

function mirrorDenied(m) {
  mirror.denied = true;
  showMirrorMsg(m.emparejado ? '' : 'pair.mirror');
}

/** Esconde las pantallas de los módulos que este móvil ha apagado (el PC ya no le manda nada de ellos). */
function applyModules() {
  const visible = allPages.filter((p) => !Object.entries(MODULE_PAGE).some(([mod, id]) => id === p.id && access.off.includes(mod)));
  if (visible.length === pages.length && visible.every((p, i) => p === pages[i])) return;
  const current = pages[state.page];
  for (const p of allPages) p.hidden = !visible.includes(p);
  pages.splice(0, pages.length, ...visible);
  buildDots();
  applyStaticTexts();
  state.page = -1;
  goTo(Math.max(0, pages.indexOf(current)), false);
  onScroll();
}

function renderPairing() {
  const row = $('pairRow');
  row.hidden = !access.required;
  setText($('pairState'), tr(access.paired ? 'pair.paired' : 'pair.unpaired'));
  $('btnPairSettings').hidden = access.paired;
  const box = $('modules');
  box.hidden = !(access.required && access.paired);
  $('modulesRow').hidden = box.hidden;
  if (box.hidden) return;
  if (!box.children.length) {
    for (const mod of Object.keys(MODULE_PAGE)) {
      const b = document.createElement('button');
      b.dataset.mod = mod;
      b.addEventListener('click', () => toggleModule(mod));
      box.append(b);
    }
  }
  for (const b of box.children) {
    b.textContent = tr(`module.${b.dataset.mod}`);
    b.classList.toggle('on', !access.off.includes(b.dataset.mod));
  }
}

function toggleModule(mod) {
  const off = new Set(access.off);
  if (off.has(mod)) off.delete(mod);
  else if (off.size + 1 >= Object.keys(MODULE_PAGE).length) { toast(tr('module.last')); return; }
  else off.add(mod);
  vibrate(12);
  if (!ws || ws.readyState !== WebSocket.OPEN) { toast(tr('toast.noLink')); return; }
  ws.send(JSON.stringify({ t: 'modulos', off: [...off] }));
}

async function pairApi(path, body) {
  const r = await fetch(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body || {}) });
  let j = {};
  try { j = await r.json(); } catch { /* sin cuerpo */ }
  return j;
}

function pairMsg(key, vars) { setText($('pairMsg'), key ? tr(key, vars) : ''); }

async function requestCode() {
  pairMsg('pair.asking');
  try {
    const j = await pairApi('/api/emparejar/codigo');
    if (j.necesario === false) { $('pair').hidden = true; return; }
    if (j.error === 'locked') pairMsg('pair.locked', { min: 15 });
    else pairMsg('pair.look');
  } catch { pairMsg('pair.noLink'); }
}

function openPairing() {
  if (!$('pair').hidden) return;
  $('pairCode').value = '';
  $('pair').hidden = false;
  requestCode();
  setTimeout(() => $('pairCode').focus(), 50);
}

$('pairForm').addEventListener('submit', async (e) => {
  e.preventDefault();
  const code = $('pairCode').value.replace(/\D/g, '');
  if (code.length !== 6) { pairMsg('pair.sixDigits'); return; }
  vibrate(12);
  let j;
  try { j = await pairApi('/api/emparejar', { codigo: code }); } catch { pairMsg('pair.noLink'); return; }
  if (j.token) {
    localStorage.setItem(TOKEN_KEY, j.token);
    $('pair').hidden = true;
    toast(tr('pair.done'));
    if (ws && ws.readyState === WebSocket.OPEN) hello(ws);
    mirror.denied = false;
    if (mirror.wanted) openMirror();
  } else if (j.error === 'wrong') {
    pairMsg('pair.wrong', { n: j.quedan });
    $('pairCode').select();
  } else if (j.error === 'locked') {
    pairMsg('pair.locked', { min: Math.ceil((j.segundos || 900) / 60) });
  } else if (j.error === 'expired') {
    $('pairCode').value = '';
    await requestCode();
    pairMsg('pair.expired');
  } else if (j.necesario === false) {
    $('pair').hidden = true;
  }
});
$('btnPairClose').addEventListener('click', () => { $('pair').hidden = true; });
$('pair').addEventListener('click', (e) => { if (e.target === $('pair')) $('pair').hidden = true; });
$('btnPairSettings').addEventListener('click', () => { $('settings').hidden = true; openPairing(); });
$('btnPairBanner').addEventListener('click', openPairing);
$('mirrorMsg').addEventListener('click', () => { if (mirror.denied && !access.paired) openPairing(); });

// ---------------------------------------------------------------- ajustes
function openSettings() {
  $('optBar').checked = state.prefs.bar;
  $('optVibrate').checked = state.prefs.vibrate;
  $('optWake').checked = state.prefs.wake;
  renderDriftSettings();
  renderLangPicker();
  renderLayoutPicker();
  renderPairing();
  renderInstallInfo();
  $('settings').hidden = false;
}

async function renderInstallInfo() {
  const box = $('installInfo');
  const t = state.tel;
  const parts = [];
  // [clase, html]: «ok» y «warn» pintan la raya de la izquierda en verde o ámbar (nada de emojis).
  if (t && t.on && t.gm === 'forza') parts.push(['', tr('install.forza')]);
  else if (t && t.on) parts.push(t.csp ? ['ok', tr('install.cspOk')] : ['warn', tr('install.cspMissing')]);
  if (isStandalone()) {
    parts.push(['ok', tr('install.standalone')]);
  } else if (window.isSecureContext) {
    parts.push(['', tr('install.secure')]);
  } else {
    let https = null;
    try { const r = await fetch('/api/estado'); const j = await r.json(); if (j.httpsPort) https = `https://${location.hostname}:${j.httpsPort}/`; } catch { /* sin API */ }
    parts.push(['', tr('install.http')]);
    if (https) parts.push(['', tr('install.https', { url: https })]);
  }
  box.innerHTML = parts.map(([cls, p]) => `<p class="${cls}">${p}</p>`).join('');
}

$('btnSettings').addEventListener('click', openSettings);
$('btnCloseSettings').addEventListener('click', () => { $('settings').hidden = true; });
$('settings').addEventListener('click', (e) => { if (e.target === $('settings')) $('settings').hidden = true; });
$('optBar').addEventListener('change', (e) => { state.prefs.bar = e.target.checked; savePrefs(); schedule(); });
$('optVibrate').addEventListener('change', (e) => { state.prefs.vibrate = e.target.checked; savePrefs(); });
$('optWake').addEventListener('change', (e) => { state.prefs.wake = e.target.checked; savePrefs(); keepAwake(); });
$('tyrePanel').addEventListener('click', () => { state.prefs.bar = !state.prefs.bar; savePrefs(); schedule(); });
$('powerBox').addEventListener('click', () => { state.prefs.kw = !state.prefs.kw; savePrefs(); schedule(); });

// ---------------------------------------------------------------- drift
// Pestaña Drift: el PC manda {"t":"drift"} (ángulo ya suavizado, guiñada, volante, pedales, traseras) y drift.js
// decide colores, contravolante ideal, avisos y resúmenes. Pensada para mirarla de reojo: números grandes y colores.
const drift = {
  tracker: Drift.createTracker(loadDriftConfig(), { storage: localStorage }),
  view: null, pending: false, lastAt: 0, cfgKey: '', spinWas: false, segs: [], lit: '',
};

function loadDriftConfig() {
  try { return Drift.normalizeConfig(JSON.parse(localStorage.getItem(Drift.STORAGE_KEY) || '{}')); } catch { return Drift.normalizeConfig({}); }
}

function onDrift(m) {
  drift.lastAt = performance.now();
  drift.view = drift.tracker.update(m, drift.lastAt);
  if (drift.view.spin && !drift.spinWas) vibrate(180);
  drift.spinWas = drift.view.spin;
  if (!drift.pending) { drift.pending = true; requestAnimationFrame(renderDrift); }
}

// Medidor: semicírculo de segmentos (como el cuentarrevoluciones) de radio 128 con centro en (150,150); 0° arriba,
// ±90° en los extremos. La aguja es el morro del coche respecto a hacia dónde va: con el ángulo positivo (la velocidad
// sale a la derecha) apunta a la izquierda.
const DR_R = 128;
const DR_SEG = 5; // grados por segmento
function drPoint(deg, r = DR_R) {
  const a = (deg * Math.PI) / 180;
  return [150 + r * Math.sin(a), 150 - r * Math.cos(a)];
}
function drArc(from, to) {
  if (Math.abs(to - from) < 0.01) return '';
  const [x1, y1] = drPoint(from), [x2, y2] = drPoint(to);
  return `M${x1.toFixed(2)} ${y1.toFixed(2)} A${DR_R} ${DR_R} 0 0 ${to > from ? 1 : 0} ${x2.toFixed(2)} ${y2.toFixed(2)}`;
}

/** Segmentos (oscuros hasta la zona, verdes en la zona, rojos pasados) y marcas cada 15°: cambian con los ajustes. */
function buildDriftGauge(cfg) {
  const key = `${cfg.zoneMin}|${cfg.zoneMax}`;
  if (drift.cfgKey === key) return;
  drift.cfgKey = key;
  let segs = '';
  for (let a = -90; a < 90; a += DR_SEG) {
    const mid = Math.abs(a + DR_SEG / 2);
    const band = mid < cfg.zoneMin ? 'low' : mid <= cfg.zoneMax ? 'good' : 'over';
    segs += `<path class="dr-seg b-${band}" d="${drArc(a + 0.6, a + DR_SEG - 0.6)}"/>`;
  }
  $('drSegs').innerHTML = segs;
  drift.segs = [...$('drSegs').children];
  drift.lit = '';
  let ticks = '';
  for (let d = -90; d <= 90; d += 15) {
    const major = d % 30 === 0;
    const [x1, y1] = drPoint(d, DR_R - 15), [x2, y2] = drPoint(d, DR_R - (major ? 25 : 20));
    ticks += `<line${major ? ' class="major"' : ''} x1="${x1.toFixed(1)}" y1="${y1.toFixed(1)}" x2="${x2.toFixed(1)}" y2="${y2.toFixed(1)}"/>`;
    if (major && d !== 0) {
      const [tx, ty] = drPoint(d, DR_R + 27); // fuera del arco: dentro va el número
      ticks += `<text x="${tx.toFixed(1)}" y="${ty.toFixed(1)}">${Math.abs(d)}</text>`;
    }
  }
  $('drTicks').innerHTML = ticks;
  setText($('drZone'), `${cfg.zoneMin}–${cfg.zoneMax}°`);
  // La zona buena en la barra 0–90° del último derrape.
  const box = $('driftBox');
  box.style.setProperty('--zl', `${(Math.min(cfg.zoneMin, 90) / 90 * 100).toFixed(1)}%`);
  box.style.setProperty('--zw', `${((Math.min(cfg.zoneMax, 90) - Math.min(cfg.zoneMin, 90)) / 90 * 100).toFixed(1)}%`);
}

/** Enciende los segmentos de 0° hasta el ángulo, del lado al que apunta el morro. */
function litDriftSegments(shown) {
  const n = Math.min(90, Math.abs(shown)) >= 1 ? Math.ceil(Math.min(90, Math.abs(shown)) / DR_SEG) : 0;
  const key = `${Math.sign(shown)}|${n}`;
  if (drift.lit === key) return;
  drift.lit = key;
  const half = 90 / DR_SEG;
  drift.segs.forEach((el, i) => {
    const k = shown > 0 ? i - half : half - 1 - i; // segmentos desde el centro hacia ese lado
    setClass(el, 'lit', k >= 0 && k < n);
  });
}

function fmtDrift(angle, dur) {
  return angle > 0 ? `${Math.round(angle)}° · ${dur.toFixed(1)}s` : '—';
}

const drPct = (x) => `${Math.round(Math.max(0, Math.min(1, x || 0)) * 100)}%`;

function renderDrift() {
  drift.pending = false;
  const box = $('driftBox');
  const v = drift.view;
  const fresh = v && performance.now() - drift.lastAt < 2000;
  const on = !!(state.tel && state.tel.on) || fresh;
  // Sin datos: el mismo cartel que en conducción, o (con el juego abierto) que el PC no manda la pestaña Drift.
  setClass($('drift'), 'stale', !fresh);
  if (!fresh) {
    const [title, text] = !state.linkOk ? [tr('off.linkTitle'), tr('off.linkText')]
      : on ? [tr('drift.offTitle'), tr('drift.offText')] : waitTexts();
    setText($('driftOffTitle'), title);
    setText($('driftOffText'), text);
  }
  const cur = v && v.drifting ? v.current : null;
  setText($('drLastTitle'), tr(cur ? 'drift.now' : 'drift.last'));
  if (!v) return;
  const cfg = v.cfg;
  buildDriftGauge(cfg);

  box.className = `drift z-${v.zone}${v.spin ? ' spin' : ''}${v.snap ? ' snap' : ''}${v.drifting ? ' active' : ''}${v.valid ? '' : ' slow'}`;
  setText($('drAngle'), String(Math.round(v.abs)));
  const shown = Math.max(-90, Math.min(90, -v.angle));
  litDriftSegments(shown);
  // La aguja es una marca corta que cruza el arco (no llega al centro: ahí va el número).
  const [ix, iy] = drPoint(shown, DR_R - 24), [ox, oy] = drPoint(shown, DR_R + 15);
  const needle = $('drNeedle');
  needle.setAttribute('x1', ix.toFixed(1));
  needle.setAttribute('y1', iy.toFixed(1));
  needle.setAttribute('x2', ox.toFixed(1));
  needle.setAttribute('y2', oy.toFixed(1));

  // Volante: dónde está (blanco), dónde debería estar (muesca verde) y lo que falta o sobra entre los dos.
  const steerKnown = v.steer != null;
  setClass(box, 'no-steer', !steerKnown);
  const pos = (x) => `${(50 + Math.max(-1, Math.min(1, x)) * 50).toFixed(1)}%`;
  $('drWheel').style.left = pos(v.steer || 0);
  $('drIdeal').style.left = pos(v.ideal);
  const gap = $('drGap');
  gap.className = `dr-gap ${v.cs}`;
  if (steerKnown && v.cs !== 'none') {
    const a = Math.min(v.steer, v.ideal), b = Math.max(v.steer, v.ideal);
    gap.style.left = pos(a);
    gap.style.width = `${(Math.min(1, b) - Math.max(-1, a)) * 50}%`;
  } else gap.style.width = '0';

  // Gas y freno de mano: barras segmentadas como la de gasolina, con el valor.
  $('drThr').style.width = drPct(v.thr);
  setText($('drThrN'), drPct(v.thr));
  setClass($('drHbk').closest('.dr-ped'), 'na', v.hbk == null);
  $('drHbk').style.width = drPct(v.hbk);
  setText($('drHbkN'), v.hbk == null ? '—' : drPct(v.hbk));

  // Traseras: deslizamiento combinado (1 = al límite) y su barra hasta 1.5.
  for (const [id, slip] of [['drRL', v.rl], ['drRR', v.rr]]) {
    const el = $(id);
    setClass(el, 'na', slip == null);
    const s = slip || 0;
    setText(el.firstChild, slip == null ? '--' : s.toFixed(1));
    el.querySelector('.dr-sbar i').style.width = `${Math.round(Math.min(1, s / 1.5) * 100)}%`;
    el.dataset.s = s >= 1 ? 'slide' : s >= 0.5 ? 'edge' : 'grip';
  }

  // Último derrape (o el que va), y las mejores marcas limpias de la sesión y de hoy.
  const last = v.drifting ? null : v.last;
  const res = cur || last;
  setText($('drLastMax'), res ? `${res.max}°` : '—');
  setText($('drLastDur'), res ? `${res.dur.toFixed(1)}s` : '');
  $('drLastBar').style.width = res ? `${(Math.min(90, res.max) / 90 * 100).toFixed(1)}%` : '0';
  const best = !!(last && (last.bestSession || last.bestDay));
  $('drLast').className = `dr-last${cur ? ' live' : last ? (last.clean ? ' clean' : ' dirty') : ''}${best ? ' best' : ''}`;
  setText($('drLastTag'), best ? tr('drift.newBest') : '');
  const flag = $('drLastFlag').firstElementChild;
  const icon = last ? (last.clean ? '#i-check' : '#i-cross') : '';
  if (flag.getAttribute('href') !== icon) flag.setAttribute('href', icon);
  setText($('drBestS'), fmtDrift(v.best.session.angle, v.best.session.dur));
  setText($('drBestD'), fmtDrift(v.best.day.angle, v.best.day.dur));
}

// Sin mensajes nuevos (juego cerrado, módulo apagado): el cartel de espera.
setInterval(() => { if (performance.now() - drift.lastAt >= 2000) renderDrift(); }, 1000);

function renderDriftSettings() {
  const c = drift.tracker.config;
  $('optDriftMin').value = c.zoneMin;
  $('optDriftMax').value = c.zoneMax;
  $('optDriftLock').value = c.lock;
}

function saveDriftSettings() {
  const c = Drift.normalizeConfig({ zoneMin: $('optDriftMin').value, zoneMax: $('optDriftMax').value, lock: $('optDriftLock').value });
  localStorage.setItem(Drift.STORAGE_KEY, JSON.stringify(c));
  drift.tracker.setConfig(c);
  renderDriftSettings();
  if (drift.view) { drift.view.cfg = c; renderDrift(); }
}

for (const id of ['optDriftMin', 'optDriftMax', 'optDriftLock']) $(id).addEventListener('change', saveDriftSettings);
$('btnDriftReset').addEventListener('click', () => {
  vibrate(12);
  drift.tracker.resetSession();
  if (drift.view) { drift.view.best.session = { angle: 0, dur: 0 }; drift.view.last = null; renderDrift(); }
  toast(tr('drift.resetDone'));
});

// ---------------------------------------------------------------- avisos
let toastTimer = 0;
function toast(msg, ms = 2500) {
  const el = $('toast');
  el.textContent = msg;
  el.classList.add('show');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => el.classList.remove('show'), ms);
}

// ---------------------------------------------------------------- arranque
buildLeds(DEFAULT_LEDS);
document.body.dataset.layout = buttonLayout();
buildDots();
const savedPage = Math.min(pages.length - 1, Number(location.hash.replace('#', '')) || Number(localStorage.getItem('simdash.page')) || 0);
state.page = -1;
// Idioma: el elegido en este móvil; si no hay, el del teléfono si es uno de los cuatro; si no, inglés.
setLanguage(I18N.pick(localStorage.getItem(I18N.STORAGE_KEY), navigator.languages || [navigator.language])).finally(() => {
  document.body.classList.remove('booting');
  if (!mirror.img) showMirrorMsg('mirror.connecting');
  requestAnimationFrame(() => { goTo(savedPage, false); onScroll(); });
  connect();
  render();
});

if ('serviceWorker' in navigator && window.isSecureContext) {
  navigator.serviceWorker.register('sw.js').catch(() => {});
}
