// Resolve the palette before loading the stylesheet, even on a cold visit.
(() => {
  'use strict';
  const key = 'voxlane-theme';
  const root = document.documentElement;
  const chrome = document.querySelector('meta[name="theme-color"]');
  const system = window.matchMedia('(prefers-color-scheme: dark)');
  const normalize = value => value === 'light' || value === 'dark' ? value : 'system';
  let preference = 'system';
  let controls;

  function apply() {
    const theme = preference === 'system' ? (system.matches ? 'dark' : 'light') : preference;
    const changed = root.dataset.theme !== theme;
    root.dataset.theme = theme;
    root.style.colorScheme = theme;
    chrome.content = chrome.dataset[theme];
    if (changed) window.dispatchEvent(new Event('themechange'));
    if (controls) controls.querySelector('input[value="' + preference + '"]').checked = true;
  }

  function restore() {
    try { preference = normalize(localStorage.getItem(key)); } catch {}
    apply();
  }

  restore();
  if (system.addEventListener) system.addEventListener('change', apply);
  else system.addListener(apply);
  window.addEventListener('storage', event => {
    if (event.key === key || event.key === null) restore();
  });
  window.addEventListener('pageshow', event => {
    if (event.persisted) restore();
  });
  document.addEventListener('DOMContentLoaded', () => {
    controls = document.querySelector('.theme-switch');
    controls.addEventListener('change', event => {
      preference = normalize(event.target.value);
      apply();
      try {
        if (preference === 'system') localStorage.removeItem(key);
        else localStorage.setItem(key, preference);
      } catch {} // Keep this tab usable when the browser blocks storage.
    });
    apply();
    controls.hidden = false;
  });
})();
