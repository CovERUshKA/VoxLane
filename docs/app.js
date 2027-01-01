(() => {
  'use strict';
  const selector = document.querySelector('#language select');
  const dialog = document.querySelector('dialog');
  const large = dialog.querySelector('img');
  const preview = document.querySelectorAll('[data-shot]');
  const mixdeck = new URL(document.querySelector('[data-mixdeck]').href);
  const sdk = document.querySelector('[data-sdk]');
  const sdkHome = sdk.href;
  const storageKey = 'voxlane-language';
  const supported = Object.keys(voxLanguages);
  const languageOf = code => {
    const base = String(code || '').trim().toLowerCase().split(/[-_]/)[0];
    return supported.find(lang => lang.split('-')[0] === base);
  };
  const systemLanguage = () => {
    const preferences = navigator.languages?.length ? navigator.languages : [navigator.language];
    return preferences.map(languageOf).find(Boolean) || 'en';
  };
  let saved;
  try { saved = localStorage.getItem(storageKey); } catch {}
  const query = new URL(location.href).searchParams.get('lang');
  let choice = query === 'auto' ? 'auto' : languageOf(query) || languageOf(saved) || 'auto';
  let activeImage;
  let copy;

  // Preserve the actual link, its event listeners and the semantic keyboard markup.
  function setText(node, value) {
    const link = node.querySelector('a');
    const keys = node.querySelector('.shortcut');
    if (link) {
      const [before, label, after] = value.split(/\[\[(.+?)\]\]/);
      link.textContent = label;
      node.replaceChildren(before, link, after);
    } else if (keys) {
      const [before, after] = value.split('{keys}');
      node.replaceChildren(before, keys, after);
    } else {
      node.textContent = value;
    }
  }

  function showImage(link) {
    activeImage = link;
    large.src = link.href;
    large.alt = link.querySelector('img')?.alt || copy[link.dataset.caption];
    dialog.querySelector('output').textContent = link.dataset.shot;
  }

  function render() {
    const lang = choice === 'auto' ? systemLanguage() : choice;
    copy = voxLanguages[lang];
    document.documentElement.lang = lang;
    document.title = copy.title;
    document.querySelector('meta[name="description"]').content = copy.description;
    document.querySelector('meta[property="og:title"]').content = copy.title;
    document.querySelector('meta[property="og:description"]').content = copy.description;
    document.querySelectorAll('[data-t]').forEach(node => setText(node, copy[node.dataset.t]));
    document.querySelectorAll('[data-label]').forEach(node => {
      node.setAttribute('aria-label', copy[node.dataset.label]);
    });
    for (const input of document.querySelectorAll('.theme-switch input')) input.title = input.getAttribute('aria-label');
    document.querySelectorAll('[data-alt]').forEach(node => { node.alt = copy[node.dataset.alt]; });
    const root = lang === 'en' ? './assets/' : './assets/screens/' + lang + '/';
    const suffix = document.documentElement.dataset.theme === 'dark' ? '-dark.png' : '.png';
    for (const link of preview) {
      const img = link.querySelector('img');
      const file = !img ? 'pairing' : link.dataset.shot === 'Android' ? 'android' : 'windows';
      link.href = root + file + suffix;
      if (img) img.src = link.href;
    }
    selector.value = choice;
    const label = selector.options[0];
    const nativeName = lang => selector.querySelector('option[value="' + lang + '"]').textContent;
    label.textContent = copy.auto + ' · ' + nativeName(systemLanguage());
    document.querySelector('#lang-code').textContent = lang.slice(0, 2).toUpperCase();
    selector.title = copy.language + ' · ' + nativeName(lang);
    mixdeck.searchParams.set('lang', lang);
    document.querySelector('[data-mixdeck]').href = mixdeck.href;
    sdk.href = lang === 'ru' ? sdkHome.replace('/tree/', '/blob/') + '/README.ru.md' : sdkHome;
    if (activeImage && dialog.open) showImage(activeImage);
  }

  render();
  document.querySelector('#language').hidden = false;
  selector.addEventListener('change', () => {
    choice = selector.value;
    render();
    try {
      if (choice === 'auto') localStorage.removeItem(storageKey);
      else localStorage.setItem(storageKey, choice);
    } catch {}
    const url = new URL(location.href);
    if (choice === 'auto') url.searchParams.delete('lang');
    else url.searchParams.set('lang', choice);
    try { history.replaceState(history.state, '', url.href); } catch {}
  });
  window.addEventListener('languagechange', render);
  window.addEventListener('themechange', render);

  if (!dialog.showModal) return;
  for (const link of preview) {
    link.addEventListener('click', event => {
      if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
      event.preventDefault();
      showImage(link);
      dialog.showModal();
    });
  }
  dialog.querySelector('button').addEventListener('click', () => dialog.close());
  dialog.addEventListener('click', event => { if (event.target === dialog) dialog.close(); });
})();
