/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Сводка на карточке блока: состав задаёт паспорт (поле card), значения берутся
   из scheme.json — то есть из фактических настроек экземпляра, а не из default
   паспорта. Здесь нет знания о конкретных блоках: только разбор строк. */
(function (FBD) {
  'use strict';

  // Три короткие строки влезают под порты и не ломают верх карточки.
  const MAX_LINES = 3;

  function trimNumber(value) {
    if (!Number.isFinite(value)) return '';
    return Number.isInteger(value) ? String(value) : String(Math.round(value * 1000) / 1000);
  }

  function paramText(raw) {
    if (typeof raw === 'boolean') return raw ? 'да' : 'нет';
    if (typeof raw === 'number') return trimNumber(raw);
    const text = String(raw);
    if (text === 'true') return 'да';
    if (text === 'false') return 'нет';
    return text;
  }

  function signedText(raw) {
    const number = Number(raw);
    if (!Number.isFinite(number)) return paramText(raw);
    const text = trimNumber(number);
    return number > 0 ? '+' + text : text;
  }

  /** Имя блока, чей провод приходит на этот вход; пусто — вход не подключён. */
  function sourceName(block, portId) {
    const wires = (FBD.state.scheme && FBD.state.scheme.wires) || [];
    const target = block.id + '.' + portId;
    const wire = wires.find((item) => item.to === target);
    if (!wire) return '';

    const fromId = String(wire.from || '').split('.')[0];
    const source = FBD.blockById(fromId);
    if (!source) return '';
    return instanceTitle(source) || fromId;
  }

  /**
   * Название экземпляра. Тип блока — «Веб-табло», а имя даёт человек:
   * у трёх табло в схеме должны быть разные понятные имена. Нет имени — показываем тип.
   */
  function instanceTitle(block) {
    const own = block && block.params ? String(block.params.title || '').trim() : '';
    if (own) return own;
    const passport = FBD.passportById ? FBD.passportById(String(block && block.passport || '')) : null;
    return String((passport && passport.name) || (block && block.passport) || '');
  }

  /** У блока есть своё название? Для веб-кубиков это требование, а не пожелание. */
  function hasOwnTitle(block) {
    return String(block && block.params ? block.params.title || '' : '').trim().length > 0;
  }

  /** Веб-кубик — тот, что связывается с панелью: префикс hmi.web_ или паспорт с binding. */
  function isWebCube(block) {
    const id = String(block && block.passport || '');
    if (id.indexOf('hmi.web_') === 0) return true;
    const passport = FBD.passportById ? FBD.passportById(id) : null;
    return !!(passport && passport.binding);
  }

  /** Служебная подсказка на карточке: блок без имени просит его дать. */
  function needsName(block) {
    return isWebCube(block) && !hasOwnTitle(block);
  }

  /**
   * Подстановки: {param} — значение экземпляра, {signed:param} — со знаком,
   * {source:port} — чем этот вход задан. Любая неразрешённая подстановка
   * отправляет строку в пропуск: пусть карточка промолчит, чем соврёт.
   */
  function expand(text, block) {
    let broken = false;
    const result = text.replace(/\{([a-zA-Z]+:)?([A-Za-z0-9_]+)\}/g, (match, mode, key) => {
      let value = '';

      if (key === 'title') {
        // Имя экземпляра: своё, иначе имя типа. Никогда не «ломается».
        value = instanceTitle(block);
      } else if (key === 'purpose') {
        const passport = FBD.passportById(String(block && block.passport || ''));
        value = String((passport && passport.purpose) || '');
      } else if (mode === 'source:') {
        value = sourceName(block, key);
      } else {
        const raw = block.params ? block.params[key] : undefined;
        if (raw === undefined || raw === null || raw === '') {
          broken = true;
          return '';
        }

        value = mode === 'signed:' ? signedText(raw) : paramText(raw);
      }

      if (!value) {
        broken = true;
        return '';
      }

      return value;
    });

    if (broken) return '';
    return result.replace(/\s+/g, ' ').trim();
  }

  /** Условия строки: wired:<порт> — вход подключён, nowired:<порт> — не подключён. */
  function conditionOk(condition, block) {
    if (!condition) return true;
    const parts = String(condition).split(':');
    if (parts.length < 2) return true;
    const wired = sourceName(block, parts[1]).length > 0;
    if (parts[0] === 'wired') return wired;
    if (parts[0] === 'nowired') return !wired;
    return true;
  }

  /** Строки сводки для карточки; пустой массив — паспорт сводку не задаёт. */
  function cardSummary(block) {
    if (!block || !block.id) return [];
    const passport = FBD.passportById(block.passport);
    const card = passport && passport.card;
    if (!card || !Array.isArray(card.lines)) return [];

    const lines = [];
    for (const item of card.lines) {
      if (lines.length >= MAX_LINES) break;
      const spec = typeof item === 'string' ? { text: item } : item;
      if (!spec || typeof spec.text !== 'string' || !spec.text.trim()) continue;
      if (!conditionOk(spec.if, block)) continue;
      const text = expand(spec.text, block);
      if (text) lines.push(text);
    }

    return lines;
  }

  FBD.cardSummary = cardSummary;
  FBD.instanceTitle = instanceTitle;
  FBD.hasOwnTitle = hasOwnTitle;
  FBD.isWebCube = isWebCube;
  FBD.needsName = needsName;

  /** Ключ веб-кубика: из params.key, у старых схем — умолчание из паспорта. */
  function linkKey(block) {
    if (!block) return '';
    const params = block.params || {};
    let key = String(params.key || '').trim();
    if (!key) {
      const passport = FBD.passportById ? FBD.passportById(String(block.passport || '')) : null;
      const def = passport && passport.parameters && passport.parameters.key;
      key = String((def && def.default) || '').trim();
    }
    return key;
  }

  /**
   * Связь кубика с панелью. Пока /api/panel-editor/links не ответил, состояние
   * неизвестно (а не «ноль»), поэтому индикатор не рисуем заранее.
   */
  function linkInfo(block) {
    const key = linkKey(block);
    if (!key) return null;
    const state = FBD.state || {};
    if (!state.panelLinksReady) return null;
    const links = state.panelLinks || {};
    const byKey = state.panelLinkNames || {};
    const byKeyWidgets = state.panelLinkWidgets || {};
    return {
      key: key,
      count: Number(links[key]) || 0,
      names: Array.isArray(byKey[key]) ? byKey[key].map(String) : [],
      widgets: Array.isArray(byKeyWidgets[key]) ? byKeyWidgets[key] : []
    };
  }

  function translate(key, vars) {
    if (window.SiaI18n && typeof window.SiaI18n.text === 'function') {
      return window.SiaI18n.text(key, vars);
    }
    return '';
  }

  /**
   * Строка виджета для подсказки: id отличает одинаково названные виджеты,
   * роль и технический тип говорят, что он делает (ползунок или показывает
   * значение). Неизвестный тип остаётся как есть и не ломает подсказку.
   */
  function widgetLine(widget) {
    const id = String(widget && widget.id || '').trim();
    const type = String(widget && widget.type || '').trim();
    const name = String(widget && (widget.name || widget.type) || '').trim();
    const role = type ? translate('linkBadge.role.' + type) : '';
    const kind = type ? (role ? role + ' [' + type + ']' : type) : '';
    const titled = name && name !== type && name !== id;
    const head = [id || '—', kind].filter(Boolean).join(' · ');
    return titled
      ? (translate('linkBadge.widget', { id: id || '—', kind: kind || '—', name: name }) || ('• ' + head + ' — «' + name + '»'))
      : '• ' + head;
  }

  /** Текст подсказки — только из lang/{ru,en,zh}.json (раздел strings). */
  function linkTipText(info) {
    if (!info) return '';
    if (info.count <= 0) return translate('linkBadge.tooltipZero');
    const lines = info.widgets && info.widgets.length
      ? info.widgets.map(widgetLine).join('\n')
      : info.names.join(', ');
    return translate('linkBadge.tooltip', { count: info.count, names: lines });
  }

  const SCREEN_ICON =
    '<svg class="link-badge-icon" viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" ' +
    'stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">' +
    '<rect x="3" y="4" width="18" height="13" rx="2"></rect><path d="M8 21h8M12 17v4"></path></svg>';

  /**
   * Компактный индикатор связи: экран + число виджетов панели.
   * Нет ключа — нет индикатора; ключ есть, а ссылок нет — предупреждающий ноль.
   */
  function linkBadge(block) {
    const info = linkInfo(block);
    if (!info) return '';
    const zero = info.count <= 0 ? ' is-zero' : '';
    return '<span class="link-badge' + zero + '" role="img" tabindex="0" data-no-i18n aria-label="' +
      FBD.html(linkTipText(info)) + '">' + SCREEN_ICON +
      '<span class="link-badge-count">' + info.count + '</span></span>';
  }

  // ── Темизированная всплывающая подсказка ───────────────────────────────
  // Системный title даёт белый прямоугольник мимо темы холста. Вместо него —
  // один слой на документ: текст из локализации, цвета и радиус из токенов темы.
  let linkTip = null;
  let linkTipOwner = null;

  function ensureLinkTip() {
    if (linkTip) return linkTip;
    linkTip = document.createElement('div');
    linkTip.className = 'link-tip';
    linkTip.id = 'linkTip';
    linkTip.setAttribute('role', 'tooltip');
    linkTip.setAttribute('data-no-i18n', '');
    linkTip.hidden = true;
    document.body.appendChild(linkTip);
    return linkTip;
  }

  function hideLinkTip() {
    if (linkTip) linkTip.hidden = true;
    if (linkTipOwner) linkTipOwner.removeAttribute('aria-describedby');
    linkTipOwner = null;
  }

  function placeLinkTip(badge) {
    if (!linkTip || linkTip.hidden) return;
    const rect = badge.getBoundingClientRect();
    const width = linkTip.offsetWidth;
    const height = linkTip.offsetHeight;
    const gap = 8;
    const margin = 8;
    let left = rect.left + rect.width / 2 - width / 2;
    left = Math.max(margin, Math.min(window.innerWidth - width - margin, left));
    let top = rect.top - height - gap;
    if (top < margin) top = rect.bottom + gap;
    if (top + height > window.innerHeight - margin) {
      top = Math.max(margin, window.innerHeight - height - margin);
    }
    linkTip.style.left = Math.round(left) + 'px';
    linkTip.style.top = Math.round(top) + 'px';
  }

  function showLinkTip(badge) {
    if (!badge || !badge.isConnected) return;
    const blockEl = badge.closest('.fbd-block');
    const block = blockEl && typeof FBD.blockById === 'function'
      ? FBD.blockById(blockEl.getAttribute('data-id')) : null;
    const info = linkInfo(block);
    if (!info) { hideLinkTip(); return; }
    const element = ensureLinkTip();
    linkTipOwner = badge;
    element.textContent = linkTipText(info);
    element.hidden = false;
    badge.setAttribute('aria-describedby', element.id);
    placeLinkTip(badge);
  }

  /** Перерисовали карточки — старую подсказку не оставляем висеть. */
  function refreshLinkTip() {
    if (!linkTipOwner) return;
    if (!linkTipOwner.isConnected) { hideLinkTip(); return; }
    showLinkTip(linkTipOwner);
  }

  function badgeFromEvent(event) {
    return event.target && event.target.closest ? event.target.closest('.link-badge') : null;
  }

  document.addEventListener('pointerover', (event) => {
    const badge = badgeFromEvent(event);
    if (badge) showLinkTip(badge);
  });

  document.addEventListener('pointerout', (event) => {
    const badge = badgeFromEvent(event);
    if (!badge || badge !== linkTipOwner) return;
    if (event.relatedTarget && badge.contains(event.relatedTarget)) return;
    hideLinkTip();
  });

  document.addEventListener('focusin', (event) => {
    const badge = badgeFromEvent(event);
    // После клика мышью :focus-visible ложный — подсказка не должна мешать перетаскиванию.
    if (badge && badge.matches(':focus-visible')) showLinkTip(badge);
  });

  document.addEventListener('focusout', (event) => {
    const badge = badgeFromEvent(event);
    if (badge && badge === linkTipOwner) hideLinkTip();
  });

  document.addEventListener('pointerdown', () => hideLinkTip());
  window.addEventListener('wheel', () => hideLinkTip(), true);
  window.addEventListener('blur', () => hideLinkTip());
  document.addEventListener('sia-language', () => {
    hideLinkTip();
    if (typeof FBD.renderBlocks === 'function') FBD.renderBlocks();
  });

  FBD.linkKey = linkKey;
  FBD.linkInfo = linkInfo;
  FBD.linkTipText = linkTipText;
  FBD.linkBadge = linkBadge;
  FBD.hideLinkTip = hideLinkTip;
  FBD.refreshLinkTip = refreshLinkTip;
})(window.FBD = window.FBD || {});
