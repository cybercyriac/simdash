// Tests for the phone's language logic (src/SimDash/web/i18n.js). Run: cd tools && npm test
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { readFileSync } from 'node:fs';

const require = createRequire(import.meta.url);
const I18N = require('../src/SimDash/web/i18n.js');
const lang = (code) => JSON.parse(readFileSync(new URL(`../src/SimDash/web/lang/${code}.json`, import.meta.url), 'utf8'));

test('first run follows the phone language when we ship it', () => {
  assert.equal(I18N.pick(null, ['de-AT', 'en-US']), 'de');
  assert.equal(I18N.pick(undefined, ['fr_CA']), 'fr');
  assert.equal(I18N.pick(null, ['it-IT', 'es-419']), 'es');
});

test('first run falls back to English for other phone languages', () => {
  assert.equal(I18N.pick(null, ['it-IT', 'pt-BR']), 'en');
  assert.equal(I18N.pick(null, []), 'en');
  assert.equal(I18N.pick(null, undefined), 'en');
});

test('a language saved on the phone wins over the phone language', () => {
  assert.equal(I18N.pick('es', ['de-DE']), 'es');
  assert.equal(I18N.pick('xx', ['fr-FR']), 'fr', 'an invalid saved value is ignored');
});

test('missing texts fall back to English, then to the key', () => {
  const t = I18N.create({ en: { a: 'Alpha', b: 'Beta' }, de: { a: 'Alfa' } }, 'de');
  assert.equal(t.t('a'), 'Alfa');
  assert.equal(t.t('b'), 'Beta');
  assert.equal(t.t('nope'), 'nope');
  assert.ok(t.has('b'));
  assert.ok(!t.has('nope'));
  t.lang = 'it';
  assert.equal(t.lang, 'en', 'an unknown language switches to English');
});

test('placeholders are filled and unknown ones are kept', () => {
  assert.equal(I18N.format('Theme {name}', { name: 'BMW M' }), 'Theme BMW M');
  assert.equal(I18N.format('{a} and {b}', { a: 1 }), '1 and {b}');
  assert.equal(I18N.format('Lap {n}', { n: 0 }), 'Lap 0');
});

test('every language has the same keys as English', () => {
  const en = Object.keys(lang('en')).sort();
  for (const code of I18N.LANGS) assert.deepEqual(Object.keys(lang(code)).sort(), en, code);
});
