// Capturas de la web del móvil en horizontal contra un simdash en modo demo.
//
//   dotnet run --project src/SimDash -f net10.0 -- --demo --puerto 18080 --web src/SimDash/web
//   cd tools && npm install && node capturas.mjs [http://localhost:18080] [carpeta-salida]
//
// Usa el Chromium del sistema sin GPU (--disable-gpu): nada de aceleración gráfica.
// CHROMIUM=ruta elige el navegador (en Windows, por defecto, el Edge instalado).
// Las capturas salen en inglés; SHOTS=idiomas saca además una en español, alemán y francés.
// SHOTS=drift: la pantalla Drift contra DRIFT=http://localhost:18081 (otro simdash con --demo-forza o, mejor, con
// --reproducir-forza y un volcado real de un derrape): en la zona, pasado, contravolante corto, resumen, trompo y latigazo,
// y en vertical (-v) en la zona, resumen y trompo.
// SHOTS=layouts: los layouts de la botonera (FORZA=http://localhost:18081 con otro simdash --demo-forza para los de Forza).
import puppeteer from 'puppeteer-core';
import { mkdir } from 'node:fs/promises';
import { existsSync } from 'node:fs';

const base = process.argv[2] || 'http://localhost:18080';
const out = process.argv[3] || '../docs/capturas';
const edge = 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe';
const chrome = process.env.CHROMIUM || (process.platform === 'win32' && existsSync(edge) ? edge : '/usr/bin/chromium');
await mkdir(out, { recursive: true });

const browser = await puppeteer.launch({
  executablePath: chrome,
  headless: true,
  args: ['--disable-gpu', '--no-first-run', '--hide-scrollbars'],
});

// Pixel 7 en horizontal: 915×412 CSS px.
const viewport = { width: 915, height: 412, deviceScaleFactor: 2, isMobile: true, hasTouch: true, isLandscape: true };
const page = await browser.newPage();
await page.setViewport(viewport);
page.on('console', (m) => console.log('[web]', m.text()));
// Siempre en inglés salvo que la captura pida otro idioma (el móvil lo guarda en localStorage).
await page.evaluateOnNewDocument(() => { if (!localStorage.getItem('simdash.lang')) localStorage.setItem('simdash.lang', 'en'); });
page.on('pageerror', (e) => { console.error('[web] ERROR', e.message); process.exitCode = 1; });

const shots = (process.env.SHOTS || 'conduccion,botonera,music:4-musica,retrovisor,ajustes,espera,idiomas,qr,obs,temas').split(',');
if (!(shots.length === 1 && shots[0] === 'drift')) {
  await page.goto(`${base}/#0`, { waitUntil: 'networkidle2' });
  await page.waitForFunction(() => document.querySelectorAll('#buttonGrid .btn').length > 0 && !document.body.classList.contains('ac-off'), { timeout: 15000 });
}

async function tap(id) {
  const el = await page.$(`#buttonGrid .btn[data-id="${id}"]`);
  const box = await el.boundingBox();
  await page.touchscreen.tap(box.x + box.width / 2, box.y + box.height / 2);
  await new Promise((r) => setTimeout(r, 150));
}

// Pantalla por id (drive, drift, buttons, music, mirror, obs) o por número de pestaña.
async function show(screen) {
  await page.evaluate((s) => {
    const k = typeof s === 'number' ? s : pages.findIndex((p) => p.id === s);
    document.querySelectorAll('#dots button')[k].click();
  }, screen);
  await new Promise((r) => setTimeout(r, 900));
}

// Esperar a que la demo complete una vuelta para que haya delta y consumo.
if (shots.some((s) => s !== 'drift' && s !== 'layouts' && s !== 'qr')) {
  await page.waitForFunction(() => document.getElementById('delta').textContent !== '—', { timeout: 120000 }).catch(() => console.warn('sin delta todavía'));
}
const wait = (ms) => new Promise((r) => setTimeout(r, ms));
const lang = (code) => page.evaluate((c) => setLanguage(c, false), code);
if (shots.includes('conduccion')) {
  await show('drive');
  // Una captura con el reloj alto de vueltas (luces de cambio encendidas) queda más vistosa.
  await page.waitForFunction(() => document.querySelectorAll('#leds i.on').length >= 9, { timeout: 30000 }).catch(() => {});
  await page.screenshot({ path: `${out}/1-conduccion.png` });
  console.log('1-conduccion.png');
}
if (shots.includes('botonera')) {
  await show('buttons');
  await tap('warning');
  await tap('limpias_mas');
  await tap('limpias_mas');
  await page.waitForFunction(() => document.querySelector('.btn[data-id="warning"]').classList.contains('on') && !document.querySelector('.btn[data-id="warning"]').classList.contains('phase-off'), { timeout: 3000 }).catch(() => {});
  await page.screenshot({ path: `${out}/2-botonera.png` });
  console.log('2-botonera.png');
  // Con warning y limpias puestos, los testigos de la pantalla de conducción.
  await show('drive');
  await page.waitForFunction(() => document.getElementById('ttHazard').classList.contains('on'), { timeout: 3000 }).catch(() => {});
  await page.screenshot({ path: `${out}/3-testigos.png` });
  console.log('3-testigos.png');
  await show('buttons');
  await tap('warning');
  await tap('limpias_off');
}
for (const extra of shots.filter((s) => /^\w+:/.test(s))) {
  const [i, name] = extra.split(':');
  await show(/^\d+$/.test(i) ? Number(i) : i);
  await new Promise((r) => setTimeout(r, 1500));
  await page.screenshot({ path: `${out}/${name}.png` });
  console.log(`${name}.png`);
}
if (shots.includes('retrovisor')) {
  await show('mirror');
  await page.waitForFunction(() => document.getElementById('mirrorMsg').hidden, { timeout: 10000 });
  await new Promise((r) => setTimeout(r, 1500));
  await page.screenshot({ path: `${out}/5-retrovisor.png` });
  console.log('5-retrovisor.png');
  // Ajustar zona: pantalla entera y una selección arrastrando el dedo sobre el retrovisor virtual.
  await page.click('#btnCalib');
  await page.waitForFunction(() => document.getElementById('mirrorInfo').textContent.includes('×1080'), { timeout: 5000 }).catch(() => {});
  await new Promise((r) => setTimeout(r, 1500));
  const box = await (await page.$('#mirrorStage')).boundingBox();
  const r = await page.evaluate(() => mirror.drawRect);
  const at = (fx, fy) => [box.x + r.x + fx * r.w, box.y + r.y + fy * r.h];
  await page.mouse.move(...at(0.33, 0.005));
  await page.mouse.down();
  await page.mouse.move(...at(0.5, 0.07), { steps: 5 });
  await page.mouse.move(...at(0.67, 0.13), { steps: 5 });
  await page.mouse.up();
  await new Promise((r) => setTimeout(r, 300));
  await page.screenshot({ path: `${out}/6-ajustar-zona.png` });
  console.log('6-ajustar-zona.png');
  await page.click('#btnCalibCancel');
  await new Promise((r) => setTimeout(r, 500));
}

if (shots.includes('ajustes')) {
  await show('drive');
  await page.click('#btnSettings');
  await wait(500);
  await page.screenshot({ path: `${out}/7-ajustes.png` });
  console.log('7-ajustes.png');
  await page.click('#btnCloseSettings');
}
if (shots.includes('espera')) {
  // «Esperando a Assetto Corsa»: se ignoran los datos de la demo un momento y se pinta con el juego cerrado.
  await show('drive');
  await page.evaluate(() => { ws.onmessage = () => {}; state.tel = { t: 'tel', on: false }; render(); });
  await wait(400);
  await page.screenshot({ path: `${out}/8-espera.png` });
  console.log('8-espera.png');
  await page.evaluate(() => ws.close()); // vuelve a conectar sola, con los datos de la demo
  await page.waitForFunction(() => !document.body.classList.contains('ac-off'), { timeout: 10000 });
}
if (shots.includes('idiomas')) {
  // Una pantalla en cada uno de los otros idiomas.
  await mkdir(`${out}/idiomas`, { recursive: true });
  await lang('es');
  await page.click('#btnSettings');
  await wait(500);
  await page.screenshot({ path: `${out}/idiomas/es-ajustes.png` });
  console.log('idiomas/es-ajustes.png');
  await page.click('#btnCloseSettings');
  await lang('de');
  await show('drive');
  await page.waitForFunction(() => document.querySelectorAll('#leds i.on').length >= 6, { timeout: 30000 }).catch(() => {});
  await page.screenshot({ path: `${out}/idiomas/de-conduccion.png` });
  console.log('idiomas/de-conduccion.png');
  await lang('fr');
  await show('buttons');
  await page.screenshot({ path: `${out}/idiomas/fr-botonera.png` });
  console.log('idiomas/fr-botonera.png');
  await lang('en');
  await show('drive');
}
if (shots.includes('qr')) {
  // La página del QR en el PC (http://localhost:8080/qr), en el idioma del navegador.
  const qr = await browser.newPage();
  await qr.setExtraHTTPHeaders({ 'Accept-Language': 'en-GB,en;q=0.9' });
  await qr.setViewport({ width: 1280, height: 800 });
  await qr.goto(`${base}/qr`, { waitUntil: 'networkidle2' });
  await qr.evaluate(() => document.fonts.ready);
  await qr.screenshot({ path: `${out}/9-qr.png` });
  console.log('9-qr.png');
  await qr.close();
}

if (shots.includes('obs')) {
  // OBS de la demo: grabando, replay buffer encendido, tres escenas.
  await mkdir(`${out}/obs`, { recursive: true });
  await show('obs');
  await page.waitForFunction(() => document.querySelectorAll('#obsScenes .scene').length > 0, { timeout: 5000 });
  await new Promise((r) => setTimeout(r, 1200));
  await page.screenshot({ path: `${out}/obs/1-obs.png` });
  console.log('obs/1-obs.png');
  // Con el replay buffer apagado, «OBS clip» ofrece encenderlo.
  await page.evaluate(() => send({ t: 'obs', cmd: 'replay' }));
  await page.waitForFunction(() => obs.m && !obs.m.rb, { timeout: 3000 });
  await page.click('#obsClip');
  await page.waitForFunction(() => !document.getElementById('obsOffer').hidden, { timeout: 3000 });
  await new Promise((r) => setTimeout(r, 300));
  await page.screenshot({ path: `${out}/obs/2-replay-apagado.png` });
  console.log('obs/2-replay-apagado.png');
  await page.click('#btnObsOffer');
  await page.waitForFunction(() => obs.m && obs.m.rb, { timeout: 3000 });
  await new Promise((r) => setTimeout(r, 2600)); // que se vaya el aviso
}

if (shots.includes('temas')) {
  // Los coches de la demo uno a uno: cada uno coge su tema solo (coche > marca > defecto).
  const dir = `${out}/temas`;
  await mkdir(`${dir}/marcas`, { recursive: true });
  await show('drive');
  const waitTheme = async (id) => {
    await page.waitForFunction((i) => document.body.dataset.tema === i, { timeout: 10000 }, id);
    await page.evaluate(() => document.fonts.ready);
    await new Promise((r) => setTimeout(r, 2800)); // que se vaya el aviso «Tema …»
    await page.waitForFunction(() => document.querySelectorAll('#leds i.on').length >= 5, { timeout: 30000 }).catch(() => {});
  };
  const cars = [
    ['civic', 'honda_civic_type_r', '1-civic-type-r'],
    ['m3_e46', 'bmw_m', '2-bmw-m'],
    ['rs3', 'audi_rs', '3-audi-rs'],
    ['evo9', 'mitsubishi_lancer_evo', '4-lancer-evo'],
    ['supra', 'toyota_supra_mkiv', '5-supra-mkiv'],
  ];
  for (const [car, theme, name] of cars) {
    await page.evaluate((c) => send({ t: 'demo', cmd: 'coche', id: c }), car);
    await waitTheme(theme);
    await page.screenshot({ path: `${dir}/${name}.png` });
    console.log(`temas/${name}.png`);
  }
  // El selector de temas (con el Supra: «Por coche»).
  await page.click('#btnTheme');
  await new Promise((r) => setTimeout(r, 600));
  await page.screenshot({ path: `${dir}/7-selector.png` });
  console.log('temas/7-selector.png');
  await page.click('#btnCloseThemes');
  // El de defecto y el resto de marcas, elegidos a mano.
  const pick = async (id, path) => {
    await page.evaluate((i) => send({ t: 'tema', cmd: 'elegir', id: i }), id);
    await waitTheme(id);
    await page.screenshot({ path });
    console.log(path);
  };
  await pick('defecto', `${dir}/6-defecto.png`);
  if (!process.env.SIN_MARCAS) {
    await page.setViewport({ ...viewport, deviceScaleFactor: 1 });
    const brands = await page.evaluate(() => [...state.themes.values()].filter((t) => t.tipo === 'marca').map((t) => t.id));
    for (const id of brands) await pick(id, `${dir}/marcas/${id}.png`);
    await page.setViewport(viewport);
  }
  await page.evaluate(() => send({ t: 'tema', cmd: 'auto' }));
}

if (shots.includes('layouts')) {
  // Layouts de la botonera (Ajustes → Botonera), en horizontal y en vertical. Con AC (esta demo) y, si se da
  // FORZA=http://localhost:18081 (otro simdash con --demo-forza), también con la botonera de Forza.
  const dir = `${out}/botonera`;
  await mkdir(dir, { recursive: true });
  const portrait = { width: 412, height: 915, deviceScaleFactor: 2, isMobile: true, hasTouch: true, isLandscape: false };
  const shoot = async (p, game) => {
    await p.evaluate(() => goTo(pages.findIndex((x) => x.id === 'buttons'), false));
    for (const layout of ['volante', 'zurdo', 'compacto', 'clasico']) {
      for (const [vp, tag] of [[viewport, 'h'], [portrait, 'v']]) {
        if (layout === 'clasico' && tag === 'v') continue; // el clásico es solo en horizontal
        await p.setViewport(vp);
        await wait(400);
        await p.evaluate((l) => { chooseLayout(l); goTo(pages.findIndex((x) => x.id === 'buttons'), false); }, layout);
        await wait(900);
        const name = `${game}-${layout}-${tag}.png`;
        await p.screenshot({ path: `${dir}/${name}` });
        console.log(`botonera/${name}`);
      }
    }
    await p.setViewport(viewport);
    await p.evaluate(() => chooseLayout('clasico'));
  };
  await shoot(page, 'ac');
  if (process.env.FORZA) {
    const fz = await browser.newPage();
    await fz.setViewport(viewport);
    // Sin el aviso de la primera vez con Forza (taparía la botonera).
    await fz.evaluateOnNewDocument(() => { localStorage.setItem('simdash.lang', 'en'); localStorage.setItem('simdash.prefs', JSON.stringify({ fzNoPressure: true })); });
    fz.on('pageerror', (e) => { console.error('[forza] ERROR', e.message); process.exitCode = 1; });
    await fz.goto(`${process.env.FORZA}/#1`, { waitUntil: 'networkidle2' });
    await fz.waitForFunction(() => document.querySelectorAll('#buttonGrid .btn').length > 0 && document.body.dataset.game === 'forza', { timeout: 15000 });
    await shoot(fz, 'forza');
    await fz.close();
  }
}

if (shots.includes('drift')) {
  // Pantalla Drift con Forza: cada captura espera a que la telemetría pase por ese estado (nada inventado en la página).
  const dir = `${out}/drift`;
  await mkdir(dir, { recursive: true });
  const dr = await browser.newPage();
  await dr.setViewport(viewport);
  await dr.evaluateOnNewDocument(() => { localStorage.setItem('simdash.lang', 'en'); localStorage.setItem('simdash.prefs', JSON.stringify({ fzNoPressure: true })); localStorage.removeItem('simdash.driftBest'); });
  dr.on('pageerror', (e) => { console.error('[drift] ERROR', e.message); process.exitCode = 1; });
  await dr.goto(process.env.DRIFT || base, { waitUntil: 'networkidle2' });
  await dr.evaluate(() => goTo(pages.findIndex((p) => p.id === 'drift'), false));
  const cases = [
    ['1-drift', () => drift.view && drift.view.zone === 'good' && drift.view.drifting && drift.view.cs === 'ok' && drift.view.last],
    ['2-corto', () => drift.view && drift.view.zone === 'good' && drift.view.cs === 'short' && drift.view.abs > 28],
    ['3-pasado', () => drift.view && drift.view.zone === 'over' && !drift.view.spin],
    ['4-resumen', () => drift.view && !drift.view.drifting && drift.view.last && drift.view.last.clean && drift.view.best.session.angle > 0],
    ['5-trompo', () => drift.view && drift.view.spin],
    ['6-latigazo', () => drift.view && drift.view.snap],
  ];
  const shoot = async (list, suffix = '') => {
    for (const [name, cond] of list) {
      const ok = await dr.waitForFunction(cond, { timeout: Number(process.env.DRIFT_TIMEOUT || 90000), polling: 'raf' }).then(() => true, () => false);
      if (!ok) { console.warn(`drift/${name}${suffix}.png: ese momento no ha llegado (¿el volcado lo tiene?)`); continue; }
      await dr.screenshot({ path: `${dir}/${name}${suffix}.png` });
      console.log(`drift/${name}${suffix}.png`);
    }
  };
  await shoot(cases);
  // En vertical (el móvil de pie junto al volante): en la zona, resumen y trompo.
  await dr.setViewport({ width: 412, height: 915, deviceScaleFactor: 2, isMobile: true, hasTouch: true, isLandscape: false });
  await shoot(cases.filter(([n]) => ['1-drift', '4-resumen', '5-trompo'].includes(n)), '-v');
  await dr.close();
}

await browser.close();
