// Capturas de la web del móvil en horizontal contra un simdash en modo demo.
//
//   dotnet run --project src/SimDash -f net10.0 -- --demo --puerto 18080 --web src/SimDash/web
//   cd tools && npm install && node capturas.mjs [http://localhost:18080] [carpeta-salida]
//
// Usa el Chromium del sistema sin GPU (--disable-gpu): nada de aceleración gráfica.
import puppeteer from 'puppeteer-core';
import { mkdir } from 'node:fs/promises';

const base = process.argv[2] || 'http://localhost:18080';
const out = process.argv[3] || '../docs/capturas';
const chrome = process.env.CHROMIUM || '/usr/bin/chromium';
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
page.on('pageerror', (e) => { console.error('[web] ERROR', e.message); process.exitCode = 1; });

await page.goto(`${base}/#0`, { waitUntil: 'networkidle2' });
await page.waitForFunction(() => document.querySelectorAll('#buttonGrid .btn').length > 0 && !document.body.classList.contains('ac-off'), { timeout: 15000 });

async function tap(id) {
  const el = await page.$(`#buttonGrid .btn[data-id="${id}"]`);
  const box = await el.boundingBox();
  await page.touchscreen.tap(box.x + box.width / 2, box.y + box.height / 2);
  await new Promise((r) => setTimeout(r, 150));
}

async function show(i) {
  await page.evaluate((k) => document.querySelectorAll('#dots button')[k].click(), i);
  await new Promise((r) => setTimeout(r, 900));
}

// Esperar a que la demo complete una vuelta para que haya delta y consumo.
await page.waitForFunction(() => document.getElementById('delta').textContent !== '—', { timeout: 120000 }).catch(() => console.warn('sin delta todavía'));

const shots = (process.env.SHOTS || 'conduccion,botonera,2:4-musica,retrovisor,temas').split(',');
if (shots.includes('conduccion')) {
  await show(0);
  // Una captura con el reloj alto de vueltas (luces de cambio encendidas) queda más vistosa.
  await page.waitForFunction(() => document.querySelectorAll('#leds i.on').length >= 9, { timeout: 30000 }).catch(() => {});
  await page.screenshot({ path: `${out}/1-conduccion.png` });
  console.log('1-conduccion.png');
}
if (shots.includes('botonera')) {
  await show(1);
  await tap('warning');
  await tap('limpias_mas');
  await tap('limpias_mas');
  await page.waitForFunction(() => document.querySelector('.btn[data-id="warning"]').classList.contains('on') && !document.querySelector('.btn[data-id="warning"]').classList.contains('phase-off'), { timeout: 3000 }).catch(() => {});
  await page.screenshot({ path: `${out}/2-botonera.png` });
  console.log('2-botonera.png');
  // Con warning y limpias puestos, los testigos de la pantalla de conducción.
  await show(0);
  await page.waitForFunction(() => document.getElementById('ttHazard').classList.contains('on'), { timeout: 3000 }).catch(() => {});
  await page.screenshot({ path: `${out}/3-testigos.png` });
  console.log('3-testigos.png');
  await show(1);
  await tap('warning');
  await tap('limpias_off');
}
for (const extra of shots.filter((s) => /^\d+:/.test(s))) {
  const [i, name] = extra.split(':');
  await show(Number(i));
  await new Promise((r) => setTimeout(r, 1500));
  await page.screenshot({ path: `${out}/${name}.png` });
  console.log(`${name}.png`);
}
if (shots.includes('retrovisor')) {
  await show(3);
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

if (shots.includes('temas')) {
  // Los coches de la demo uno a uno: cada uno coge su tema solo (coche > marca > defecto).
  const dir = `${out}/temas`;
  await mkdir(`${dir}/marcas`, { recursive: true });
  await show(0);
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

await browser.close();
