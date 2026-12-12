'use strict';
// simdash: UI languages. English is the default; Spanish, German and French too.
// The texts live in lang/<code>.json (flat "key": "text" maps, {name} placeholders).
// Lookup order: chosen language → English → the key itself, so a missing text never shows as blank.
// Works in the browser (window.I18N) and in Node for the tests (module.exports).

(function (root) {
  const LANGS = ['en', 'es', 'de', 'fr'];
  const FALLBACK = 'en';
  const STORAGE_KEY = 'simdash.lang';
  const NAMES = { en: 'English', es: 'Español', de: 'Deutsch', fr: 'Français' };

  /** 'de-AT' → 'de'; anything we do not ship → null. */
  function normalize(tag) {
    if (typeof tag !== 'string') return null;
    const base = tag.trim().toLowerCase().split(/[-_]/)[0];
    return LANGS.includes(base) ? base : null;
  }

  /**
   * Which language to use: the one saved on this phone if it is valid; otherwise the first of the
   * phone's languages (navigator.languages, in order of preference) that we ship; otherwise English.
   */
  function pick(saved, phoneLanguages) {
    const chosen = normalize(saved);
    if (chosen) return chosen;
    for (const tag of phoneLanguages || []) {
      const lang = normalize(tag);
      if (lang) return lang;
    }
    return FALLBACK;
  }

  /** "Theme {name}" + {name: "BMW M"} → "Theme BMW M". Unknown placeholders stay as they are. */
  function format(text, vars) {
    if (!vars) return text;
    return text.replace(/\{(\w+)\}/g, (m, k) => (vars[k] === undefined || vars[k] === null ? m : String(vars[k])));
  }

  function create(dicts, lang) {
    const state = { lang: normalize(lang) || FALLBACK, dicts: dicts || {} };
    const has = (key) => {
      const d = state.dicts[state.lang], e = state.dicts[FALLBACK];
      return !!((d && typeof d[key] === 'string') || (e && typeof e[key] === 'string'));
    };
    const t = (key, vars) => {
      const d = state.dicts[state.lang], e = state.dicts[FALLBACK];
      const text = d && typeof d[key] === 'string' ? d[key] : e && typeof e[key] === 'string' ? e[key] : key;
      return format(text, vars);
    };
    return { t, has, get lang() { return state.lang; }, set lang(v) { state.lang = normalize(v) || FALLBACK; }, dicts: state.dicts };
  }

  const api = { LANGS, FALLBACK, STORAGE_KEY, NAMES, normalize, pick, format, create };

  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.I18N = api;
})(typeof window !== 'undefined' ? window : globalThis);
