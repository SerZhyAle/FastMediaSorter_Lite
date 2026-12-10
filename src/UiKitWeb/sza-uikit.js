/* ============================================================================
   Sza.UiKit.Web - classic-script entry (FMSWIN-0578, stage C-3), version 0.1.0.

   Works when a page is opened directly via file:// - no module loading, no
   local fetch, no external request, fonts included. The same file is also a
   valid ES-module body: sza-uikit.mjs loads this file and re-exports the
   window.SzaUiKit surface. Without this script the layer stays usable as CSS
   alone: groups and disclosures are native details/summary elements, copy
   boxes keep their selectable value, menu lists and dialog markup render as
   the stylesheet draws them.

   The script never takes what the page's other styles own: it reads and
   writes only the theme hook (data-theme) and the language hook (lang, dir)
   the catalog kit stylesheet already uses.
   ============================================================================ */
(function () {
  'use strict';

  var VERSION = '0.1.0';

  /* Strings: the key is the Russian source string (the product's localization
     rule); a consumer replaces or extends the table through SzaUiKit.strings.
     The library ships the Russian source and an English column. */
  var strings = {
    ru: {},
    en: {
      'Копировать': 'Copy',
      'Скопировано': 'Copied',
      'Выделено - скопируйте вручную (Ctrl+C)': 'Selected - copy it by hand (Ctrl+C)',
      'Ещё': 'More',
      'Закрыть': 'Close',
      'Справка': 'Help',
      'Развернуть': 'Expand',
      'Свернуть': 'Collapse',
      'Отмена': 'Cancel',
      'ОК': 'OK',
      'Применить': 'Apply'
    }
  };

  function t(key) {
    var el = document.documentElement;
    var lang = (el && el.lang) ? String(el.lang).toLowerCase().split('-')[0] : 'ru';
    var table = strings[lang] || strings.ru;
    return Object.prototype.hasOwnProperty.call(table, key) ? table[key] : key;
  }

  /* ---------- theme and locale hooks (the ones the kit stylesheet reads) ----
     PAGE-STYLE 3.15 item 5: sets html[data-theme] only; never reads or writes
     localStorage or sza-theme. */
  function setTheme(name) {
    document.documentElement.setAttribute('data-theme', name);
  }
  function setLang(tag) {
    var rtl = /^(ar|he|fa|ur)$/.test(String(tag).toLowerCase().split('-')[0]);
    document.documentElement.setAttribute('lang', tag);
    document.documentElement.setAttribute('dir', rtl ? 'rtl' : 'ltr');
  }

  /* ---------- tooltips (UI-33): data-uk-tip on any element ----------------- */
  var tipEl = null;
  function tipShow(target) {
    var text = target.getAttribute('data-uk-tip');
    if (!text) { return; }
    if (!tipEl) {
      tipEl = document.createElement('div');
      tipEl.className = 'uk-tip';
      tipEl.setAttribute('role', 'tooltip');
      tipEl.style.visibility = 'hidden';
      document.body.appendChild(tipEl);
    }
    tipEl.textContent = text;
    var r = target.getBoundingClientRect();
    var top = r.top - tipEl.offsetHeight - 4;
    if (top < 4) { top = r.bottom + 4; }
    tipEl.style.top = top + 'px';
    tipEl.style.left = Math.max(4, Math.min(r.left, window.innerWidth - tipEl.offsetWidth - 4)) + 'px';
    tipEl.style.visibility = 'visible';
  }
  function tipHide() { if (tipEl) { tipEl.style.visibility = 'hidden'; } }
  document.addEventListener('focusin', function (e) {
    if (e.target && e.target.getAttribute && e.target.getAttribute('data-uk-tip')) { tipShow(e.target); }
  });
  document.addEventListener('focusout', tipHide);
  document.addEventListener('mouseover', function (e) {
    for (var n = e.target; n && n !== document.body; n = n.parentNode) {
      if (n.getAttribute && n.getAttribute('data-uk-tip')) { tipShow(n); return; }
    }
    tipHide();
  });

  /* ---------- copy box (FileDO input FMSWIN-0620) ---------------------------
     Clipboard permission may be denied; the fallback chain is
     navigator.clipboard -> execCommand -> manual selection with a worded
     instruction, so the box always leaves the person with a working path. */
  function copyText(text, deny) {
    if (!deny && navigator.clipboard && navigator.clipboard.writeText) {
      return navigator.clipboard.writeText(text).then(function () { return true; });
    }
    return new Promise(function (resolve) {
      var ta = document.createElement('textarea');
      ta.value = text;
      ta.setAttribute('readonly', '');
      ta.style.position = 'fixed';
      ta.style.opacity = '0';
      document.body.appendChild(ta);
      ta.select();
      var ok = false;
      try { ok = document.execCommand('copy'); } catch (err) { ok = false; }
      ta.remove();
      resolve(ok);
    });
  }

  var SzaCopy = (function () {
    function build(host) {
      if (host._built) { return; }
      host._built = true;
      var value = host.getAttribute('value') || host.textContent || '';
      host.textContent = '';
      var box = document.createElement('span');
      box.className = 'uk-copy-value';
      box.textContent = value;
      var btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'uk-btn uk-btn-flat uk-btn-icon';
      btn.setAttribute('aria-label', t('Копировать'));
      btn.setAttribute('data-uk-tip', t('Копировать'));
      var g = document.createElement('span');
      g.className = 'gi gi-action-copy';
      g.setAttribute('aria-hidden', 'true');
      btn.appendChild(g);
      var state = document.createElement('span');
      state.className = 'uk-copy-state';
      state.style.display = 'none';
      host.appendChild(box);
      host.appendChild(btn);
      host.appendChild(state);
      function copied() {
        host.setAttribute('data-copied', '');
        state.style.display = '';
        state.textContent = t('Скопировано');
        window.setTimeout(function () {
          host.removeAttribute('data-copied');
          state.style.display = 'none';
        }, 2000);
      }
      function manual() {
        var range = document.createRange();
        range.selectNodeContents(box);
        var sel = window.getSelection();
        if (sel) { sel.removeAllRanges(); sel.addRange(range); }
        state.style.display = '';
        state.textContent = t('Выделено - скопируйте вручную (Ctrl+C)');
      }
      btn.addEventListener('click', function () {
        copyText(value, host.hasAttribute('data-deny')).then(function (ok) {
          if (ok) { copied(); } else { manual(); }
        });
      });
    }
    return class extends HTMLElement {
      connectedCallback() { build(this); }
    };
  })();

  /* ---------- menu (UI-23) -------------------------------------------------- */
  var SzaMenu = (function () {
    return class extends HTMLElement {
      connectedCallback() {
        var host = this;
        if (host._built) { return; }
        host._built = true;
        var opener = host.querySelector('[data-menu-open]');
        var list = host.querySelector('.uk-menu-list');
        if (!opener || !list) { return; }
        opener.setAttribute('aria-haspopup', 'menu');
        opener.setAttribute('aria-expanded', 'false');
        function close() {
          host.removeAttribute('data-open');
          opener.setAttribute('aria-expanded', 'false');
          var cur = list.querySelector('li[data-current]');
          if (cur) { cur.removeAttribute('data-current'); }
        }
        opener.addEventListener('click', function () {
          if (host.hasAttribute('data-open')) { close(); } else {
            host.setAttribute('data-open', '');
            opener.setAttribute('aria-expanded', 'true');
          }
        });
        list.addEventListener('click', function (e) {
          for (var n = e.target; n && n !== list; n = n.parentNode) {
            if (n.tagName === 'BUTTON' || n.tagName === 'A') { close(); return; }
          }
        });
        host.addEventListener('keydown', function (e) {
          if (e.key === 'Escape') { close(); opener.focus(); return; }
          if (!host.hasAttribute('data-open')) { return; }
          if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
            e.preventDefault();
            var items = Array.prototype.filter.call(list.querySelectorAll('li'), function (li) {
              return li.querySelector('button, a');
            });
            var current = list.querySelector('li[data-current]');
            var idx = current ? items.indexOf(current) : -1;
            idx = e.key === 'ArrowDown' ? idx + 1 : idx - 1;
            if (idx < 0) { idx = items.length - 1; }
            if (idx >= items.length) { idx = 0; }
            items.forEach(function (li) { li.removeAttribute('data-current'); });
            items[idx].setAttribute('data-current', '');
          }
        });
        document.addEventListener('click', function (e) {
          if (host.hasAttribute('data-open') && !host.contains(e.target)) { close(); }
        });
      }
    };
  })();

  /* ---------- dialog (UI-37..UI-40) ---------------------------------------- */
  var SzaDialog = (function () {
    return class extends HTMLElement {
      open() {
        this.setAttribute('data-open', '');
        var first = this.querySelector('.uk-answer-row .uk-btn-primary') ||
                    this.querySelector('.uk-answer-row .uk-btn') ||
                    this.querySelector('[data-close]');
        if (first) { first.focus(); }
      }
      close() { this.removeAttribute('data-open'); }
      connectedCallback() {
        var host = this;
        if (host._built) { return; }
        host._built = true;
        host.addEventListener('click', function (e) {
          if (e.target === host) { host.close(); return; }
          for (var n = e.target; n && n !== host; n = n.parentNode) {
            if (n.hasAttribute && (n.hasAttribute('data-close') || n.hasAttribute('data-answer'))) { host.close(); return; }
          }
        });
        host.addEventListener('keydown', function (e) {
          if (e.key === 'Escape') { host.close(); return; }
          if (e.key === 'Tab') {
            var focusables = host.querySelectorAll('button, [href], input, select, textarea');
            if (!focusables.length) { return; }
            var first = focusables[0];
            var last = focusables[focusables.length - 1];
            if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
            else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
          }
        });
      }
    };
  })();

  /* ---------- floating notice chip (UI-36) --------------------------------- */
  var chipTimer = null;
  function notice(text, opts) {
    opts = opts || {};
    var old = document.querySelector('.uk-notice-chip');
    if (old) { old.remove(); }
    if (chipTimer) { window.clearTimeout(chipTimer); }
    var chip = document.createElement('div');
    chip.className = 'uk-notice-chip';
    chip.setAttribute('role', 'status');
    var g = document.createElement('span');
    g.className = 'gi gi-' + (opts.glyph || 'app-info');
    g.setAttribute('aria-hidden', 'true');
    var words = document.createElement('span');
    words.className = 'uk-chip-words';
    words.textContent = text;
    chip.appendChild(g);
    chip.appendChild(words);
    if (opts.elapsed) {
      var el = document.createElement('span');
      el.className = 'uk-chip-elapsed';
      el.textContent = opts.elapsed;
      chip.appendChild(el);
    }
    var btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'uk-btn uk-btn-flat uk-btn-icon';
    btn.setAttribute('aria-label', t('Закрыть'));
    var bg = document.createElement('span');
    bg.className = 'gi gi-nav-close';
    bg.setAttribute('aria-hidden', 'true');
    btn.appendChild(bg);
    btn.addEventListener('click', function () { chip.remove(); });
    chip.appendChild(btn);
    document.body.appendChild(chip);
    if (opts.timeout) {
      chipTimer = window.setTimeout(function () { chip.remove(); }, opts.timeout);
    }
    return chip;
  }

  /* ---------- registration -------------------------------------------------- */
  var api = {
    version: VERSION,
    strings: strings,
    t: t,
    setTheme: setTheme,
    setLang: setLang,
    copyText: copyText,
    notice: notice
  };
  window.SzaUiKit = api;
  if (window.customElements && window.customElements.define) {
    try {
      window.customElements.define('sza-copy', SzaCopy);
      window.customElements.define('sza-menu', SzaMenu);
      window.customElements.define('sza-dialog', SzaDialog);
    } catch (err) {
      /* an older definition wins; the page keeps working as CSS alone */
    }
  }

  /* ---------- in-page self-test (?smoke=1, the local-file smoke check) ----- */
  api.selfTest = function () {
    var results = [];
    var root = document.documentElement;
    var savedTheme = root.getAttribute('data-theme');
    var savedLang = root.getAttribute('lang');
    var savedDir = root.getAttribute('dir');

    function record(name, ok, detail) {
      results.push({ name: name, ok: !!ok, detail: detail || '' });
    }

    /* theme hook: the attribute the kit stylesheet reads */
    setTheme('light');
    record('theme-light', root.getAttribute('data-theme') === 'light');
    setTheme('contrast');
    record('theme-contrast', root.getAttribute('data-theme') === 'contrast');
    setTheme('dark');
    record('theme-dark', root.getAttribute('data-theme') === 'dark');

    /* locale hook: lang + dir, rtl for Arabic */
    setLang('ar');
    record('lang-ar-rtl', root.getAttribute('lang') === 'ar' && root.getAttribute('dir') === 'rtl');
    setLang('ru');
    record('lang-ru-ltr', root.getAttribute('dir') === 'ltr');

    /* the string table resolves for the page language */
    setLang('en');
    record('t-en', t('Копировать') === 'Copy', t('Копировать'));
    setLang('ru');
    record('t-ru', t('Копировать') === 'Копировать');

    /* disclosure: a native details opens and closes */
    var d = document.querySelector('details.uk-disclosure');
    if (d) {
      d.open = true;
      record('disclosure-open', d.open === true);
      d.open = false;
      record('disclosure-close', d.open === false);
    } else {
      record('disclosure-present', false, 'no details.uk-disclosure on the page');
    }

    function restore() {
      if (savedTheme === null) { root.removeAttribute('data-theme'); } else { root.setAttribute('data-theme', savedTheme); }
      if (savedLang === null) { root.removeAttribute('lang'); } else { root.setAttribute('lang', savedLang); }
      if (savedDir === null) { root.removeAttribute('dir'); } else { root.setAttribute('dir', savedDir); }
    }
    function finish() {
      restore();
      var pass = results.filter(function (r) { return r.ok; }).length;
      var total = results.length;
      var failed = results.filter(function (r) { return !r.ok; })
        .map(function (r) { return r.name + (r.detail ? ' (' + r.detail + ')' : ''); });
      var verdict = 'UiKitWebSmoke: ' + (pass === total ? 'PASS' : 'FAIL') + ' (' + pass + '/' + total + ')' +
        (failed.length ? (' - ' + failed.join('; ')) : '');
      var pre = document.getElementById('uk-smoke-result');
      if (!pre) {
        pre = document.createElement('pre');
        pre.id = 'uk-smoke-result';
        pre.style.position = 'fixed';
        pre.style.bottom = '0';
        pre.style.left = '0';
        pre.style.margin = '0';
        pre.style.zIndex = '9999';
        document.body.appendChild(pre);
      }
      pre.textContent = verdict + '\n' + results.map(function (r) {
        return (r.ok ? 'ok   ' : 'FAIL ') + r.name + (r.detail ? ' - ' + r.detail : '');
      }).join('\n');
      document.title = verdict;
    }

    /* copy box: the permission-refused path selects the value and words it.
       Deterministic in a headless run: the deny attribute takes away
       navigator.clipboard, and a stubbed execCommand takes away the second
       chance, so the manual-selection fallback must appear. */
    var c = document.querySelector('sza-copy');
    var btn = c && c.querySelector ? c.querySelector('button') : null;
    if (btn) {
      var hadDeny = c.hasAttribute('data-deny');
      c.setAttribute('data-deny', '');
      var realExec = document.execCommand;
      document.execCommand = function () { return false; };
      btn.click();
      return new Promise(function (resolve) {
        window.setTimeout(function () {
          document.execCommand = realExec;
          if (hadDeny) { c.setAttribute('data-deny', ''); } else { c.removeAttribute('data-deny'); }
          var state = c.querySelector('.uk-copy-state');
          var text = state ? state.textContent : '';
          var worded = text.indexOf('Выделено') === 0 || text.indexOf('Selected') === 0;
          record('copy-fallback-worded', worded, text);
          record('copy-fallback-selected', !!(window.getSelection && window.getSelection().rangeCount > 0));
          finish();
          resolve(verdictOf(results));
        }, 80);
      });
    }
    finish();
    return Promise.resolve(verdictOf(results));

    function verdictOf(list) {
      var pass = list.filter(function (r) { return r.ok; }).length;
      return pass + '/' + list.length;
    }
  };

  var smoke = false;
  try {
    smoke = /[?&]smoke=1\b/.test(String(window.location.search || '') + '&' + String(window.location.hash || ''));
  } catch (err) { smoke = false; }
  if (smoke) {
    if (document.readyState === 'loading') {
      document.addEventListener('DOMContentLoaded', function () { api.selfTest(); });
    } else {
      api.selfTest();
    }
  }
})();
