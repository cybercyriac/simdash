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

const shots = (process.env.SHOTS || 'conduccion,botonera,2:4-musica').split(',');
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

await browser.close();
