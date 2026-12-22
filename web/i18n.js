/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* i18n.js — словари языков и мягкий перевод интерфейса.
   Строки не зашиты в код: язык — это JSON рядом с программой.
   Русский — эталон; нет перевода — остаётся русская строка. */
(function () {
  'use strict';

  var PACKS = ['ru', 'en', 'zh'];
  var current = 'ru';
  var phrases = {};
  var patterns = [];
  var textOriginals = new Map();
  var attrOriginals = new Map();
  var applying = false;
  var observer = null;
  var timer = 0;
  var strings = {};

  function packUrl(code) {
    return 'lang/' + code + '.json';
  }

  function trimParts(text) {
    var lead = (text.match(/^\s*/) || [''])[0];
    var trail = (text.match(/\s*$/) || [''])[0];
    var core = text.slice(lead.length, text.length - trail.length);
    return { lead: lead, trail: trail, core: core };
  }

  function translateCore(core) {
    if (!core) return core;
    if (Object.prototype.hasOwnProperty.call(phrases, core)) return phrases[core];
    for (var i = 0; i < patterns.length; i += 1) {
      var p = patterns[i];
      try {
        if (new RegExp(p.re).test(core)) return core.replace(new RegExp(p.re), p.repl);
      } catch (_) { /* битое правило — пропускаем */ }
    }
    return core;
  }

  function translateText(text) {
    var parts = trimParts(text);
    if (!parts.core) return text;
    var translated = translateCore(parts.core);
    return translated === parts.core ? text : parts.lead + translated + parts.trail;
  }

  /** Строка интерфейса по явному ключу из раздела strings языкового пакета. */
  function text(key, vars) {
    var template = Object.prototype.hasOwnProperty.call(strings, key) ? strings[key] : '';
    if (typeof template !== 'string') return '';
    if (!vars) return template;
    return template.replace(/\{([a-zA-Z0-9_]+)\}/g, function (match, name) {
      return Object.prototype.hasOwnProperty.call(vars, name) ? String(vars[name]) : match;
    });
  }

  function skipNode(node) {
    var el = node.nodeType === 1 ? node : node.parentElement;
    if (!el) return true;
    if (el.closest && el.closest('[data-no-i18n], script, style, code, pre, textarea')) return true;
    return false;
  }

  function walkText(root) {
    if (!root) return;
    var walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
      acceptNode: function (node) {
        if (!node.nodeValue || !node.nodeValue.trim()) return NodeFilter.FILTER_REJECT;
        if (skipNode(node)) return NodeFilter.FILTER_REJECT;
        return NodeFilter.FILTER_ACCEPT;
      }
    });
    var node;
    while ((node = walker.nextNode())) {
      if (!textOriginals.has(node)) textOriginals.set(node, node.nodeValue);
      var next = translateText(node.nodeValue);
      if (next !== node.nodeValue) node.nodeValue = next;
    }
  }

  function walkAttrs(root) {
    if (!root || !root.querySelectorAll) return;
    var nodes = root.querySelectorAll('[placeholder], [title], [aria-label], [alt]');
    for (var i = 0; i < nodes.length; i += 1) {
      var el = nodes[i];
      if (skipNode(el)) continue;
      ['placeholder', 'title', 'aria-label', 'alt'].forEach(function (name) {
        if (!el.hasAttribute(name)) return;
        var value = el.getAttribute(name);
        if (!value || !value.trim()) return;
        var key = el;
        if (!attrOriginals.has(key)) attrOriginals.set(key, {});
        var store = attrOriginals.get(key);
        if (!Object.prototype.hasOwnProperty.call(store, name)) store[name] = value;
        var next = translateText(value);
        if (next !== value) el.setAttribute(name, next);
      });
    }
  }

  function apply(root) {
    if (!root) return;
    applying = true;
    try {
      walkText(root);
      walkAttrs(root);
    } finally {
      applying = false;
    }
  }

  function restore() {
    textOriginals.forEach(function (value, node) {
      if (node && node.parentNode) node.nodeValue = value;
    });
    textOriginals.clear();
    attrOriginals.forEach(function (store, el) {
      if (!el) return;
      Object.keys(store).forEach(function (name) { el.setAttribute(name, store[name]); });
    });
    attrOriginals.clear();
  }

  function scheduleApply(root) {
    clearTimeout(timer);
    timer = setTimeout(function () {
      if (applying) return;
      // innerHTML добавляет в DOM сразу много узлов; observer присылает их
      // отдельными записями. Раньше таймер с одним root перезаписывался и
      // переводился только последний добавленный узел — панель «Свойства»
      // оставалась русской. Переводим весь документ одним проходом.
      apply(document.body);
    }, 40);
  }

  function startObserver() {
    if (observer || !document.body) return;
    observer = new MutationObserver(function (mutations) {
      if (applying) return;
      for (var i = 0; i < mutations.length; i += 1) {
        var m = mutations[i];
        if (m.type === 'childList') {
          for (var j = 0; j < m.addedNodes.length; j += 1) {
            var node = m.addedNodes[j];
            if (node.nodeType === 1) scheduleApply(node);
            else if (node.nodeType === 3) scheduleApply(node.parentElement);
          }
        } else if (m.type === 'characterData' && m.target && m.target.parentElement) {
          scheduleApply(m.target.parentElement);
        }
      }
    });
    observer.observe(document.body, { childList: true, subtree: true, characterData: true });
  }

  function set(code) {
    if (PACKS.indexOf(code) < 0) code = 'ru';
    if (code === current) return Promise.resolve();
    return fetch(packUrl(code), { cache: 'no-store' })
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (pack) {
        if (!pack) return;
        current = code;
        phrases = pack.phrases || {};
        patterns = Array.isArray(pack.patterns) ? pack.patterns : [];
        strings = pack.strings && typeof pack.strings === 'object' ? pack.strings : {};
        restore();
        apply(document.body);
        notify(code);
      })
      .catch(function () { /* нет пакета — остаёмся на русском */ });
  }

  function notify(code) {
    try {
      document.dispatchEvent(new CustomEvent('sia-language', { detail: { code: code } }));
    } catch (_) { /* старый движок — событие не критично */ }
  }

  function boot() {
    var code = window.SIA_LANG || 'ru';
    if (PACKS.indexOf(code) < 0) code = 'ru';
    fetch(packUrl(code), { cache: 'no-store' })
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (pack) {
        if (pack) {
          current = code;
          phrases = pack.phrases || {};
          patterns = Array.isArray(pack.patterns) ? pack.patterns : [];
          strings = pack.strings && typeof pack.strings === 'object' ? pack.strings : {};
        }
        apply(document.body);
        startObserver();
        notify(current);
        if (window.chrome && window.chrome.webview) {
          window.chrome.webview.addEventListener('message', function (event) {
            var message = event.data;
            if (message && message.type === 'cmd:language' && message.code) set(message.code);
          });
        }
      })
      .catch(function () { startObserver(); });
  }

  // translate() — тот же мягкий перевод, что применяется к узлам страницы.
  // Он нужен поиску палитры: искать надо по видимой подписи текущего языка.
  window.SiaI18n = { set: set, get: function () { return current; }, apply: apply, text: text, translate: translateText };

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot);
  else boot();
})();
