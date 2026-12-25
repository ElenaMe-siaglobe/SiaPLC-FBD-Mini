/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Палитра блоков и панель свойств. */
(function (FBD) {
  'use strict';

  // Общие данные из предыдущих модулей.
  const canvasWrap = FBD.el.canvasWrap;
  const groupsEl = FBD.el.groupsEl;
  const propsEl = FBD.el.propsEl;
  const searchEl = FBD.el.searchEl;
  const state = FBD.state;
  const GRID = FBD.GRID;
  const VISUAL_MULTI = FBD.VISUAL_MULTI;

  // Порядок групп палитры: от «что подаёт сигнал» к «что рисует схему».
  const groupOrder = [
    'Входы',
    'Датчики',
    'Дисплеи и индикация',
    'Исполнительные устройства',
    'Связь и сеть',
    'Логические операции',
    'Триггеры и счётчики',
    'Таймеры',
    'Математика',
    'Строки и данные',
    'Прикладные блоки',
    'Панель и управление',
    'Веб-кубики',
    'ПЛК (визуал)'
  ];

  // Длинное пояснение группы — в подсказке: заголовок остаётся коротким и не обрезается.
  const groupHints = {
    'ПЛК (визуал)': 'Аппаратура ПЛК (визуальная): блоки визуального слоя — на схеме и в плакате, код не генерируют',
    'Веб-кубики': 'Правильная веб-часть: один кубик — одно действие и явные пины. Эталон — проект «Web-Blocks-Standard»'
  };


  // Свободное место с запасом под провода: если точка занята, отходим по сетке.
  function freeSpotFor(passportId, x, y, sizeOverride) {
    const size = sizeOverride || FBD.blockSizeEstimate(passportId);
    const gap = GRID.size * 6;
    const rects = FBD.blockRects();
    const fits = (nx, ny) => !rects.some((rect) =>
      nx - gap < rect.x + rect.w && nx + size.w + gap > rect.x &&
      ny - gap < rect.y + rect.h && ny + size.h + gap > rect.y);
    let nx = FBD.snapTo(x);
    let ny = FBD.snapTo(y);
    const startX = nx;
    for (let guard = 0; guard < 80 && !fits(nx, ny); guard++) {
      nx += size.w + gap;
      if (nx > 2400) {
        nx = startX;
        ny += size.h + gap;
      }
    }
    return { x: nx, y: ny };
  }


  function addBlock(passportId, x, y, exact) {
    const passport = FBD.passportById(passportId);
    if (!passport) return;
    // При переносе из палитры блок становится верхним левым углом точно в точке
    // отпускания мыши: без сдвига на полразмера и без переезда в «свободное место».
    const spot = exact === true
      ? { x: Math.round(x), y: Math.round(y) }
      : freeSpotFor(passportId, x, y);
    const block = {
      id: FBD.newBlockId(passportId),
      passport: passportId,
      x: spot.x,
      y: spot.y,
      view: 'text',
      params: {}
    };
    if (passportId === 'ui.note') {
      Object.assign(block.params, {
        title: 'Пояснение',
        text: 'Текст заметки: что делает эта часть схемы.',
        width: 360,
        height: 150,
        fontSize: 13,
        textHidden: false,
        collapsed: false
      });
    }
    for (const { key, def } of FBD.paramDefs(block)) block.params[key] = FBD.defaultParam(def);
    state.scheme.blocks.push(block);
    FBD.setSelection([block.id]);
    FBD.renderAll();
    FBD.toast('Добавлен блок ' + (passport.name || passportId), 'ok');
  }


  // ── палитра: группы-«папки» ────────────────────────────────────────────
  // По умолчанию все группы свёрнуты. Раскрытые запоминаются в профиле WebView2,
  // при поиске группы с совпадениями раскрываются сами.
  const GROUPS_KEY = 'fbd-palette-groups';

  let expandedGroups = new Set();
  // На время поиска ветки раскрываются временно: сохранённое состояние
  // пользователя не меняется и возвращается при очистке.
  let searchCollapsedGroups = new Set();
  let searchTargets = new Map();

  const searchBox = searchEl ? searchEl.closest('.palette-search') : null;
  const searchFocusBtn = document.getElementById('paletteSearchFocus');
  const searchClearBtn = document.getElementById('paletteSearchClear');
  const searchMetaEl = document.getElementById('paletteSearchMeta');
  const searchEmptyEl = document.getElementById('paletteEmpty');
  const searchEmptyTitleEl = document.getElementById('paletteEmptyTitle');
  const searchEmptyHintEl = document.getElementById('paletteEmptyHint');
  const searchEmptyClearBtn = document.getElementById('paletteEmptyClear');
  const contourTabsEl = document.getElementById('paletteContours');
  const contourButtons = contourTabsEl
    ? Array.from(contourTabsEl.querySelectorAll('.palette-contour[data-contour]'))
    : [];
  const CONTOURS = ['standard', 'hmi', 'user', 'visual'];
  const CONTOUR_FALLBACK = {
    standard: ['Стандарт', 'Базовые блоки МЭК и периферия'],
    hmi: ['HMI', 'Веб-кубики и блоки панели оператора'],
    user: ['User', 'Прикладные и пользовательские блоки'],
    visual: ['Визуал', 'Монтажные и визуальные блоки платы и обвязки']
  };
  let activeContour = 'standard';

  try {
    const saved = JSON.parse(localStorage.getItem(GROUPS_KEY) || '[]');
    if (Array.isArray(saved)) expandedGroups = new Set(saved.map(String));
  } catch (_) { /* первый запуск — всё свёрнуто */ }


  function saveGroups() {
    try { localStorage.setItem(GROUPS_KEY, JSON.stringify([...expandedGroups])); } catch (_) { /* не критично */ }
  }


  function allGroupNames() {
    const names = new Set();
    contourItems(activeContour).forEach((item) => names.add(item.group || 'Логические операции'));
    return [...names];
  }


  // ── поиск по палитре ───────────────────────────────────────────────────
  function uiText(key, vars, fallback) {
    const i18n = window.SiaI18n;
    let value = '';
    if (i18n && typeof i18n.text === 'function') {
      try { value = i18n.text(key, vars); } catch (_) { value = ''; }
    }
    if (value) return value;
    return String(fallback || '').replace(/\{([a-zA-Z0-9_]+)\}/g, (match, name) =>
      vars && Object.prototype.hasOwnProperty.call(vars, name) ? String(vars[name]) : match);
  }


  // Контур приходит готовым из палитры: папка Visual → visual, USER-STANDART → user,
  // затем hmi.* → hmi, user.* → user, остальное → standard. Для старых снимков без
  // поля contour оставляем прежнее правило по префиксу.
  function contourOf(item) {
    const declared = String((item && item.contour) || '');
    if (CONTOURS.indexOf(declared) >= 0) return declared;
    const id = String((item && item.id) || '');
    if (id.indexOf('hmi.') === 0) return 'hmi';
    if (id.indexOf('user.') === 0) return 'user';
    return 'standard';
  }


  function contourItems(contour) {
    return state.palette.filter((item) => item && !item.hidden && contourOf(item) === contour);
  }


  function contourLabel(code) {
    const fb = CONTOUR_FALLBACK[code] || [code, ''];
    return uiText('palette.contour.' + code, null, fb[0]);
  }


  function updateContourTexts() {
    if (contourTabsEl) contourTabsEl.setAttribute('aria-label', uiText('palette.contour.label', null, 'Контур блоков'));
    for (const button of contourButtons) {
      const code = button.getAttribute('data-contour');
      const fb = CONTOUR_FALLBACK[code] || [code, ''];
      const label = contourLabel(code);
      const hint = uiText('palette.contour.' + code + '.hint', null, fb[1]);
      const on = code === activeContour;
      button.setAttribute('aria-pressed', on ? 'true' : 'false');
      button.classList.toggle('active', on);
      button.textContent = label;
      button.setAttribute('aria-label', label + ' — ' + hint);
      button.setAttribute('title', hint);
    }
  }


  function setPaletteContour(contour, announce) {
    if (CONTOURS.indexOf(contour) < 0 || contour === activeContour) return false;
    activeContour = contour;
    searchCollapsedGroups.clear();
    for (const button of contourButtons) {
      const on = button.getAttribute('data-contour') === activeContour;
      button.setAttribute('aria-pressed', on ? 'true' : 'false');
      button.classList.toggle('active', on);
    }
    renderPalette();
    if (groupsEl) groupsEl.scrollTop = 0;
    if (announce !== false) {
      const count = contourItems(activeContour).length;
      FBD.setStatus(uiText('palette.contour.status', { contour: contourLabel(activeContour), count }, 'Контур: {contour} · блоков: {count}'));
    }
    return true;
  }


  function normalizeSearch(value) {
    let text = value == null ? '' : String(value);
    try { if (typeof text.normalize === 'function') text = text.normalize('NFKC'); } catch (_) { /* старый движок */ }
    return text.toLowerCase().replace(/ё/g, 'е').replace(/\s+/g, ' ').trim();
  }


  function addSearchValue(parts, value) {
    if (typeof value !== 'string' && typeof value !== 'number') return;
    const text = String(value).trim();
    if (text) parts.push(text);
  }


  function addNamedSearchValues(parts, collection) {
    if (!collection) return;
    if (Array.isArray(collection)) {
      for (const entry of collection) {
        if (typeof entry === 'string' || typeof entry === 'number') {
          addSearchValue(parts, entry);
        } else if (entry && typeof entry === 'object') {
          for (const field of ['id', 'key', 'label', 'title', 'name', 'description', 'desc']) {
            addSearchValue(parts, entry[field]);
          }
        }
      }
      return;
    }
    if (typeof collection === 'object') {
      for (const key of Object.keys(collection)) {
        addSearchValue(parts, key);
        const entry = collection[key];
        if (typeof entry === 'string' || typeof entry === 'number') {
          addSearchValue(parts, entry);
        } else if (entry && typeof entry === 'object') {
          for (const field of ['id', 'key', 'label', 'title', 'name', 'description', 'desc', 'unit']) {
            addSearchValue(parts, entry[field]);
          }
        }
      }
    }
  }


  function buildSearchTargets() {
    searchTargets = new Map();
    const i18n = window.SiaI18n;
    const translate = i18n && typeof i18n.translate === 'function' ? i18n.translate : null;
    for (const item of contourItems(activeContour)) {
      const raw = [];
      addSearchValue(raw, item.name);
      addSearchValue(raw, item.id);
      addSearchValue(raw, item.group || 'Логические операции');
      for (const field of ['description', 'desc', 'purpose']) addSearchValue(raw, item[field]);
      const human = item.human && typeof item.human === 'object' ? item.human : {};
      for (const field of ['problem', 'how', 'tip', 'description', 'purpose']) addSearchValue(raw, human[field]);
      addNamedSearchValues(raw, item.inputs);
      addNamedSearchValues(raw, item.outputs);
      addNamedSearchValues(raw, item.parameters);

      // Подпись группы на странице переводит i18n; ищем и по сырым данным,
      // и по тому, что человек реально видит на текущем языке.
      const all = [];
      for (const value of raw) {
        all.push(value);
        if (translate) {
          let translated = '';
          try { translated = translate(value); } catch (_) { translated = ''; }
          if (translated && translated !== value) all.push(String(translated));
        }
      }
      searchTargets.set(String(item.id), normalizeSearch(all.join('\n')));
    }
  }


  function updateSearchTexts() {
    const label = uiText('palette.search.label', null, 'Поиск блоков');
    const placeholder = uiText('palette.search.placeholder', null, 'Поиск: имя, ID, описание…');
    const focusLabel = uiText('palette.search.focus', null, 'Перейти к поиску блоков');
    const clearLabel = uiText('palette.search.clear', null, 'Очистить поиск');
    searchEl.setAttribute('aria-label', label);
    searchEl.setAttribute('placeholder', placeholder);
    if (searchBox) searchBox.setAttribute('aria-label', label);
    if (searchFocusBtn) {
      searchFocusBtn.setAttribute('aria-label', focusLabel);
      searchFocusBtn.setAttribute('title', focusLabel);
    }
    if (searchClearBtn) {
      searchClearBtn.setAttribute('aria-label', clearLabel);
      searchClearBtn.setAttribute('title', clearLabel);
    }
    if (searchEmptyTitleEl) searchEmptyTitleEl.textContent = uiText('palette.search.empty', null, 'Ничего не найдено');
    if (searchEmptyHintEl) searchEmptyHintEl.textContent = uiText('palette.search.emptyHint', null, 'Измените запрос или очистите поиск.');
    if (searchEmptyClearBtn) searchEmptyClearBtn.textContent = clearLabel;
    updateContourTexts();
  }


  // Фильтр не перерисовывает разметку: строки и поле остаются теми же узлами,
  // поэтому фокус, каретка, выделение и активная строка переживают каждый ввод.
  function applyPaletteFilter() {
    const raw = searchEl.value || '';
    const normalized = normalizeSearch(raw);
    const tokens = normalized ? normalized.split(' ') : [];
    const searching = tokens.length > 0;
    if (searchBox) searchBox.classList.toggle('has-value', raw.length > 0);
    if (searchClearBtn) searchClearBtn.hidden = raw.length === 0;

    let total = 0;
    let found = 0;
    const sections = groupsEl.querySelectorAll('.group');
    for (const section of sections) {
      const group = section.getAttribute('data-group') || '';
      const rows = section.querySelectorAll('.palette-item');
      let groupTotal = 0;
      let groupFound = 0;
      for (const row of rows) {
        groupTotal += 1;
        total += 1;
        const target = searchTargets.get(row.getAttribute('data-passport')) || '';
        const matches = !searching || tokens.every((token) => target.includes(token));
        row.hidden = !matches;
        if (matches) groupFound += 1;
      }
      if (searching) found += groupFound;
      const visible = !searching || groupFound > 0;
      section.hidden = !visible;
      const open = searching ? visible && !searchCollapsedGroups.has(group) : expandedGroups.has(group);
      section.classList.toggle('open', open);
      const head = section.querySelector('.group-head');
      if (head) head.setAttribute('aria-expanded', String(open));
      const twist = section.querySelector('.group-tw');
      if (twist) twist.textContent = open ? '▾' : '▸';
      const count = section.querySelector('.group-count');
      if (count) count.textContent = String(searching ? groupFound : groupTotal);
    }
    if (!searching) found = total;

    const noResults = searching && found === 0;
    if (searchMetaEl) {
      searchMetaEl.hidden = !searching;
      searchMetaEl.textContent = searching
        ? uiText('palette.search.results', { found, total }, 'Найдено: {found} из {total}')
        : '';
    }
    groupsEl.hidden = noResults;
    if (searchEmptyEl) searchEmptyEl.hidden = !noResults;
    return { searching, found, total };
  }


  function focusPaletteSearch(selectAll) {
    const layout = document.querySelector('.layout');
    if (layout && layout.classList.contains('left-collapsed')) {
      const toggle = document.getElementById('toggleLeft');
      if (toggle) toggle.click();
    }
    try { searchEl.focus({ preventScroll: true }); } catch (_) { searchEl.focus(); }
    if (selectAll) {
      try { searchEl.select(); } catch (_) { /* не текстовый движок */ }
    } else if (document.activeElement === searchEl) {
      const end = searchEl.value.length;
      try { searchEl.setSelectionRange(end, end); } catch (_) { /* не текстовый движок */ }
    }
  }


  function clearPaletteSearch(focus) {
    if (searchEl.value) searchEl.value = '';
    searchCollapsedGroups.clear();
    applyPaletteFilter();
    if (focus) {
      try { searchEl.focus({ preventScroll: true }); } catch (_) { searchEl.focus(); }
      try { searchEl.setSelectionRange(0, 0); } catch (_) { /* не критично */ }
    }
  }


  function renderPalette() {
    const groups = new Map();
    for (const item of contourItems(activeContour)) {
      const group = item.group || 'Логические операции';
      if (!groups.has(group)) groups.set(group, []);
      groups.get(group).push(item);
    }
    const keys = [...groups.keys()].sort((a, b) => {
      const ia = groupOrder.indexOf(a);
      const ib = groupOrder.indexOf(b);
      return (ia < 0 ? 99 : ia) - (ib < 0 ? 99 : ib) || a.localeCompare(b);
    });
    groupsEl.innerHTML = keys.map((group) => {
      const items = groups.get(group).map((item) => {
        return '<div class="palette-item" draggable="true" data-passport="' + FBD.html(item.id) + '" title="' + FBD.html(item.id) + '">' +
          '<span class="ic">' + FBD.html(item.icon || '◈') + '</span>' +
          '<span class="nm">' + FBD.html(item.name || item.id) + '</span>' +
          '<span class="pid">' + FBD.html(item.id.split('.').pop()) + '</span>' +
        '</div>';
      }).join('');
      return '<section class="group" data-group="' + FBD.html(group) + '">' +
        '<button class="group-head" type="button" aria-expanded="false"' +
        ' title="' + FBD.html(groupHints[group] || group) + '">' +
          '<span class="group-tw">▸</span>' +
          '<span class="group-name">' + FBD.html(group) + '</span>' +
          '<span class="group-count">' + groups.get(group).length + '</span>' +
        '</button>' +
        '<div class="group-list">' + items + '</div>' +
      '</section>';
    }).join('');
    // Пакет языка мог смениться до прихода новой палитры: переводим весь
    // только что построенный список сразу, не дожидаясь debounce наблюдателя.
    if (window.SiaI18n && typeof window.SiaI18n.apply === 'function') {
      try { window.SiaI18n.apply(groupsEl); } catch (_) { /* перевод не критичен для поиска */ }
    }
    buildSearchTargets();
    applyPaletteFilter();
  }


  // Типы контактов на карточках блоков. В режиме «Понятно» это словарные
  // подписи из языкового пакета, в режиме «Код» — машинные типы паспорта.
  // Меняется только отображение; port.type в модели и .tpl-кодогенерации не трогаем.
  let portTypeMode = 'plain';
  const PORT_TYPE_FALLBACK = {
    bool: 'Да/Нет', int: 'Целое', integer: 'Целое',
    real: 'Дробное', float: 'Дробное', number: 'Дробное',
    string: 'Строка', any: 'Любой'
  };
  const PORT_TYPE_KEYS = {
    bool: 'portType.bool', int: 'portType.int', integer: 'portType.int',
    real: 'portType.real', float: 'portType.real', number: 'portType.real',
    string: 'portType.string', any: 'portType.any'
  };

  function normalizePortTypeMode(mode) {
    return String(mode || '').toLowerCase() === 'code' ? 'code' : 'plain';
  }

  function portTypeLabel(type) {
    const raw = String(type || 'any').toLowerCase();
    if (portTypeMode === 'code') {
      return raw === 'integer' ? 'int' : String(type || 'any');
    }
    const key = PORT_TYPE_KEYS[raw];
    if (key && window.SiaI18n && typeof window.SiaI18n.text === 'function') {
      const translated = window.SiaI18n.text(key);
      if (translated) return translated;
    }
    return PORT_TYPE_FALLBACK[raw] || String(type || 'any');
  }

  function setPortTypeMode(mode) {
    const next = normalizePortTypeMode(mode);
    if (next === portTypeMode) return false;
    portTypeMode = next;
    if (typeof FBD.renderAll === 'function' && state.scheme) FBD.renderAll();
    return true;
  }

  function portRow(block, port, dir, connected) {
    const type = port.type || 'any';
    // В карточке тип — подпись для человека: в режиме «Понятно» словарная
    // (Целое / Дробное / Да/Нет), в режиме «Код» — короткая машинная.
    const typeLabel = portTypeLabel(type);
    const label = port.label || port.id;
    return '<div class="port-row">' +
      '<span class="fbd-port t-' + FBD.html(type) + (connected ? ' connected' : '') + '" data-block="' + FBD.html(block.id) + '" data-port="' + FBD.html(port.id) + '" data-dir="' + dir + '" data-type="' + FBD.html(type) + '"></span>' +
      '<span class="plabel" title="' + FBD.html(label) + '">' + FBD.html(label) + '</span>' +
      '<span class="ptype" title="' + FBD.html(type) + '">' + FBD.html(typeLabel) + '</span>' +
    '</div>';
  }


  function visualGlyph(passportId) {
    const common = 'fill="none" stroke="var(--blue)" stroke-width="2" stroke-linecap="round"';
    if (passportId === 'ui.terminal') {
      return '<svg viewBox="0 0 150 52"><line x1="4" y1="26" x2="28" y2="26" ' + common + '/>' +
        '<rect x="28" y="14" width="94" height="24" rx="5" fill="var(--panel2)" stroke="var(--line-strong)"/>' +
        '<circle cx="45" cy="26" r="5" fill="var(--panel2)" stroke="var(--warn)" stroke-width="2"/>' +
        '<circle cx="75" cy="26" r="5" fill="var(--panel2)" stroke="var(--warn)" stroke-width="2"/>' +
        '<circle cx="105" cy="26" r="5" fill="var(--panel2)" stroke="var(--warn)" stroke-width="2"/>' +
        '<line x1="122" y1="26" x2="146" y2="26" ' + common + '/></svg>';
    }
    if (passportId === 'ui.optocoupler') {
      return '<svg viewBox="0 0 170 56"><line x1="4" y1="28" x2="38" y2="28" ' + common + '/>' +
        '<path d="M38 16 L38 40 L60 28 Z" fill="var(--warn)" opacity=".8"/>' +
        '<line x1="60" y1="28" x2="70" y2="28" stroke="var(--warn)" stroke-width="2"/>' +
        '<path d="M82 16 L82 40 M90 16 L90 40 M82 28 L100 20 M82 36 L100 28" stroke="var(--warn)" stroke-width="2"/>' +
        '<circle cx="112" cy="28" r="16" fill="var(--panel2)" stroke="var(--green)" stroke-width="2"/>' +
        '<line x1="128" y1="28" x2="166" y2="28" ' + common + '/></svg>';
    }
    if (passportId === 'ui.analog_front') {
      return '<svg viewBox="0 0 170 56"><line x1="4" y1="28" x2="30" y2="28" ' + common + '/>' +
        '<path d="M30 28 C40 8 50 48 60 28 C70 8 80 48 90 28" fill="none" stroke="var(--green)" stroke-width="2"/>' +
        '<line x1="90" y1="28" x2="108" y2="28" ' + common + '/>' +
        '<rect x="108" y="12" width="42" height="32" rx="5" fill="var(--panel2)" stroke="var(--line-strong)"/>' +
        '<text x="129" y="32" fill="var(--text)" font-size="10" text-anchor="middle">ADC</text>' +
        '<line x1="150" y1="28" x2="166" y2="28" ' + common + '/></svg>';
    }
    if (passportId === 'ui.relay_out') {
      return '<svg viewBox="0 0 170 56"><line x1="4" y1="28" x2="30" y2="28" ' + common + '/>' +
        '<rect x="30" y="14" width="48" height="28" rx="5" fill="var(--panel2)" stroke="var(--line-strong)"/>' +
        '<path d="M42 28 q12 -14 24 0 q-12 14 -24 0" fill="none" stroke="var(--warn)" stroke-width="2"/>' +
        '<line x1="78" y1="22" x2="112" y2="18" ' + common + '/>' +
        '<line x1="78" y1="34" x2="112" y2="38" ' + common + '/>' +
        '<circle cx="116" cy="18" r="3" fill="var(--blue)"/><circle cx="116" cy="38" r="3" fill="var(--blue)"/>' +
        '<line x1="120" y1="18" x2="166" y2="18" stroke="var(--blue)" stroke-width="2"/>' +
        '<line x1="120" y1="38" x2="166" y2="38" stroke="var(--blue)" stroke-width="2"/></svg>';
    }
    if (passportId === 'ui.transistor_out') {
      return '<svg viewBox="0 0 170 56"><line x1="4" y1="28" x2="30" y2="28" ' + common + '/>' +
        '<path d="M30 16 L30 40 L48 28 Z" fill="var(--warn)" opacity=".8"/>' +
        '<line x1="48" y1="28" x2="62" y2="28" stroke="var(--warn)" stroke-width="2"/>' +
        '<path d="M68 16 L68 40 M76 16 L76 40 M68 28 L88 20 M68 36 L88 28" stroke="var(--green)" stroke-width="2"/>' +
        '<rect x="88" y="14" width="42" height="28" rx="5" fill="var(--panel2)" stroke="var(--line-strong)"/>' +
        '<text x="109" y="32" fill="var(--text)" font-size="10" text-anchor="middle">MOSFET</text>' +
        '<line x1="130" y1="28" x2="166" y2="28" ' + common + '/></svg>';
    }
    if (passportId === 'ui.rs485') {
      return '<svg viewBox="0 0 170 56"><text x="8" y="20" fill="var(--green)" font-size="10">A</text>' +
        '<line x1="24" y1="16" x2="140" y2="16" stroke="var(--green)" stroke-width="2"/>' +
        '<text x="8" y="44" fill="var(--warn)" font-size="10">B</text>' +
        '<line x1="24" y1="40" x2="140" y2="40" stroke="var(--warn)" stroke-width="2"/>' +
        '<rect x="68" y="22" width="30" height="12" rx="3" fill="var(--panel2)" stroke="var(--line-strong)"/>' +
        '<text x="83" y="31" fill="var(--text)" font-size="8" text-anchor="middle">120Ω</text></svg>';
    }
    if (passportId === 'ui.mcu_esp32s3') {
      return '<svg viewBox="0 0 170 62"><rect x="48" y="8" width="74" height="46" rx="6" fill="var(--panel2)" stroke="var(--blue)" stroke-width="2"/>' +
        '<rect x="58" y="18" width="54" height="26" rx="3" fill="var(--panel2)" stroke="var(--line-strong)"/>' +
        '<text x="85" y="35" fill="var(--text)" font-size="10" text-anchor="middle">ESP32-S3</text>' +
        '<path d="M48 18 H30 M48 30 H30 M48 42 H30 M122 18 H140 M122 30 H140 M122 42 H140" stroke="var(--warn)" stroke-width="2"/>' +
        '<text x="85" y="60" fill="var(--muted)" font-size="8" text-anchor="middle">Dual-Core 240 MHz</text></svg>';
    }
    if (passportId === 'ui.power_rtc') {
      return '<svg viewBox="0 0 170 58"><line x1="4" y1="28" x2="26" y2="28" ' + common + '/>' +
        '<rect x="26" y="12" width="52" height="32" rx="5" fill="var(--panel2)" stroke="var(--line-strong)"/>' +
        '<text x="52" y="26" fill="var(--green)" font-size="8" text-anchor="middle">DC-DC</text>' +
        '<text x="52" y="38" fill="var(--text)" font-size="8" text-anchor="middle">24→3.3V</text>' +
        '<circle cx="102" cy="28" r="14" fill="var(--panel2)" stroke="var(--warn)" stroke-width="2"/>' +
        '<text x="102" y="32" fill="var(--warn)" font-size="8" text-anchor="middle">RTC</text>' +
        '<line x1="116" y1="28" x2="166" y2="28" ' + common + '/>' +
        '<text x="140" y="20" fill="var(--muted)" font-size="7" text-anchor="middle">CR1220</text></svg>';
    }
    if (passportId === 'ui.hmi_panel') {
      return '<svg viewBox="0 0 170 62"><rect x="28" y="6" width="114" height="34" rx="4" fill="var(--panel2)" stroke="var(--blue)" stroke-width="2"/>' +
        '<text x="85" y="27" fill="var(--green)" font-size="9" text-anchor="middle">LCD 128×64</text>' +
        '<circle cx="48" cy="52" r="5" fill="var(--panel2)" stroke="var(--warn)"/><circle cx="68" cy="52" r="5" fill="var(--panel2)" stroke="var(--warn)"/>' +
        '<circle cx="100" cy="52" r="5" fill="var(--panel2)" stroke="var(--warn)"/><circle cx="120" cy="52" r="5" fill="var(--panel2)" stroke="var(--warn)"/>' +
        '<text x="48" y="62" fill="var(--muted)" font-size="7" text-anchor="middle">Up</text>' +
        '<text x="68" y="62" fill="var(--muted)" font-size="7" text-anchor="middle">Dn</text>' +
        '<text x="100" y="62" fill="var(--muted)" font-size="7" text-anchor="middle">Ok</text>' +
        '<text x="120" y="62" fill="var(--muted)" font-size="7" text-anchor="middle">Back</text></svg>';
    }
    return '<svg viewBox="0 0 150 52"><line x1="6" y1="26" x2="144" y2="26" ' + common + '/></svg>';
  }


  function migrateVisualChannels(block, oldCount, newCount) {
    if (!VISUAL_MULTI.has(block.passport) || oldCount === newCount) return;
    const channelOf = (port) => {
      if (port === 'in' || port === 'out') return 1;
      const match = port.match(/(\d+)$/);
      return match ? Number(match[1]) : 1;
    };
    const endpoint = (value, dir, channel) => {
      const parts = value.split('.');
      const port = (newCount === 1 ? dir : dir + channel);
      return parts[0] + '.' + port;
    };
    state.scheme.wires = state.scheme.wires.filter((wire) => {
      const target = wire.to.split('.');
      const source = wire.from.split('.');
      if (target[0] === block.id) {
        const channel = channelOf(target[1]);
        if (channel > newCount) return false;
        wire.to = endpoint(wire.to, 'in', channel);
      }
      if (source[0] === block.id) {
        const channel = channelOf(source[1]);
        if (channel > newCount) return false;
        wire.from = endpoint(wire.from, 'out', channel);
      }
      return true;
    });
  }


  function renderProps() {
    const selected = state.selected;

    // Рамкой можно выделить несколько карточек: свойства показываем только для одной.
    if (state.selection.length > 1) {
      const names = state.selection
        .map((id) => {
          const block = FBD.blockById(id);
          const passport = block ? FBD.passportById(block.passport) : null;
          return FBD.html((passport && passport.name) || id) + ' <span class="pid">' + FBD.html(id) + '</span>';
        })
        .join('<br>');
      propsEl.innerHTML = '<h2>Выбрано: ' + state.selection.length + '</h2>' +
        '<div class="sub">' + names + '</div>' +
        '<button class="group-action" type="button" id="groupSelection">▣ Свернуть в блок</button>' +
        '<div class="hint">Соберите узел в один кубик: внешние связи останутся на его контактах, а внутренняя схема — в scheme.json. Тяните любую карточку группы — сдвинутся все. Delete удаляет выделенное.</div>';
      document.getElementById('groupSelection').addEventListener('click', () => FBD.groupSelection());
      return;
    }

    if (!selected) {
      propsEl.innerHTML = '<div class="props-empty">Выберите блок или провод</div>' +
        '<div class="hint">Клик по блоку — свойства. Протяните от выходного порта (справа) к входному (слева), чтобы сделать провод. Delete удаляет выбранное.</div>';
      return;
    }

    if (selected.kind === 'wire') {
      const wire = state.scheme.wires[selected.index];
      if (!wire) { state.selected = null; renderProps(); return; }
      const explicitTerminal = typeof FBD.wireTerminalName === 'function' ? FBD.wireTerminalName(wire) : '';
      const wirePages = typeof FBD.wirePageIds === 'function'
        ? FBD.wirePageIds(wire)
        : { fromPageId: '', toPageId: '' };
      const crossPage = wirePages.fromPageId !== wirePages.toPageId;
      const terminal = crossPage && typeof FBD.wireEffectiveTerminalName === 'function'
        ? FBD.wireEffectiveTerminalName(wire)
        : explicitTerminal;
      const fromPage = typeof FBD.pageById === 'function' ? FBD.pageById(wirePages.fromPageId) : null;
      const toPage = typeof FBD.pageById === 'function' ? FBD.pageById(wirePages.toPageId) : null;
      const crossInfo = crossPage
        ? '<div class="sub wire-cross-page">Межстраничная связь: «' + FBD.html(fromPage ? fromPage.name : wirePages.fromPageId) +
          '» → «' + FBD.html(toPage ? toPage.name : wirePages.toPageId) + '»</div>'
        : '';
      const suggested = 'Клемма ' + (selected.index + 1);
      const terminalState = terminal
        ? '<div class="sub wire-terminal-state">' +
            (crossPage
              ? 'На листе «' + FBD.html(fromPage ? fromPage.name : '') + '»: <b>' + FBD.html(terminal) + ' &gt;</b> &nbsp;·&nbsp; на листе «' + FBD.html(toPage ? toPage.name : '') + '»: <b>&gt; ' + FBD.html(terminal) + '</b>'
              : 'Парные клеммы: <b>' + FBD.html(terminal) + ' &gt;</b> у источника &nbsp;·&nbsp; <b>&gt; ' + FBD.html(terminal) + '</b> у приёмника') + '</div>'
        : '<div class="sub wire-terminal-state">Линия пока сплошная.</div>';
      const terminalMoved = terminal && ['source', 'receiver'].some((side) => {
        const offset = typeof FBD.wireTerminalOffset === 'function' ? FBD.wireTerminalOffset(wire, side) : { x: 0, y: 0 };
        return Math.abs(offset.x) + Math.abs(offset.y) > 0.05;
      });
      propsEl.innerHTML = '<h2>Провод</h2><div class="sub">' + FBD.html(wire.from) + ' → ' + FBD.html(wire.to) + '</div>' +
        crossInfo +
        '<div class="field"><label for="wireTerminalName">Клеммы</label>' +
          '<input id="wireTerminalName" type="text" maxlength="64" placeholder="' + FBD.html(suggested) + '" value="' + FBD.html(terminal) + '"></div>' +
        terminalState +
        '<button class="group-action" type="button" id="wireTerminalApply">' +
          (terminal ? 'Переименовать клеммы' : 'Разделить на клеммы') + '</button>' +
        (terminalMoved ? '<button class="group-action wire-terminal-clear" type="button" id="wireTerminalReset">Вернуть клеммы к портам</button>' : '') +
        (terminal && !crossPage ? '<button class="group-action wire-terminal-clear" type="button" id="wireTerminalClear">Вернуть сплошную линию</button>' : '') +
        '<button class="delete" type="button" id="delWire">Удалить провод</button>' +
        '<div class="hint">' +
          (crossPage
            ? 'Блоки находятся на разных листах, поэтому связь автоматически показана клеммами: на листе источника только «Имя &gt;», на листе приёмника только «&gt; Имя». Имя можно изменить здесь; вернуть сплошную линию нельзя, пока блоки находятся на разных листах. '
            : 'Клеммы — только визуальное оформление провода. Длинный центральный пролёт скрыт; по умолчанию ярлыки стоят у портов: «Имя &gt;» справа от выхода источника и «&gt; Имя» слева от входа приёмника, с коротким подводящим отрезком 22 px. ') +
          'Ярлыки можно перетаскивать мышью; имя и положение хранятся в scheme.json в <code>ui.terminal</code> провода (name, source, receiver). Подводящие сегменты строятся штатным ортогональным роутером. Логика, граф и C++ не меняются. При выборе провода обе клеммы подсвечиваются вместе.</div>';
      const applyTerminal = () => {
        const input = document.getElementById('wireTerminalName');
        const value = String((input && input.value) || '').trim() || terminal || suggested;
        if (!FBD.setWireTerminal(selected.index, value)) return;
        FBD.renderWires();
        renderProps();
        FBD.toast('Клеммы «' + value + '» готовы', 'ok');
      };
      document.getElementById('wireTerminalApply').addEventListener('click', applyTerminal);
      const terminalInput = document.getElementById('wireTerminalName');
      if (terminalInput) {
        terminalInput.addEventListener('keydown', (event) => {
          if (event.key !== 'Enter') return;
          event.preventDefault();
          applyTerminal();
        });
      }
      const clearTerminal = document.getElementById('wireTerminalClear');
      if (clearTerminal) {
        clearTerminal.addEventListener('click', () => {
          FBD.clearWireTerminal(selected.index);
          FBD.renderWires();
          renderProps();
          FBD.toast('Провод снова сплошной', 'ok');
        });
      }
      const resetTerminal = document.getElementById('wireTerminalReset');
      if (resetTerminal) {
        resetTerminal.addEventListener('click', () => {
          FBD.resetWireTerminalOffsets(selected.index);
          FBD.renderWires();
          renderProps();
          FBD.toast('Клеммы снова у портов', 'ok');
        });
      }
      document.getElementById('delWire').addEventListener('click', () => FBD.deleteWire(selected.index));
      return;
    }

    if (selected.kind === 'group') {
      const group = FBD.groupById(selected.id);
      if (!group) { state.selected = null; renderProps(); return; }
      const pins = FBD.groupPins(group);
      const collapsed = group.collapsed !== false;
      const count = group.blocks.length;
      const countText = count + ' ' + ((count % 10 === 1 && count % 100 !== 11) ? 'блок'
        : ((count % 10 >= 2 && count % 10 <= 4 && (count % 100 < 10 || count % 100 >= 20)) ? 'блока' : 'блоков'));
      const members = group.blocks
        .map((id) => {
          const block = FBD.blockById(id);
          const passport = block ? FBD.passportById(block.passport) : null;
          return FBD.html((passport && passport.name) || id) + ' <span class="pid">' + FBD.html(id) + '</span>';
        })
        .join('<br>');
      propsEl.innerHTML = '<h2>Узел: ' + FBD.html(group.title || 'Узел') + '</h2>' +
        '<div class="sub">' + countText + ' · входов: ' + pins.inputs.length + ' · выходов: ' + pins.outputs.length + '</div>' +
        '<div class="field"><label for="groupTitle">Название кубика</label>' +
          '<input id="groupTitle" type="text" value="' + FBD.html(group.title || 'Узел') + '"></div>' +
        '<div class="sub">' + members + '</div>' +
        '<button class="group-action" type="button" id="groupToggle">' +
          (collapsed ? 'Развернуть блоки' : 'Свернуть обратно') + '</button>' +
        '<button class="delete" type="button" id="groupUngroup">Разгруппировать</button>' +
        '<div class="hint">Логика не изменилась: блоки и провода остаются в scheme.json. Меняется только вид — свёрнутый узел показывает внешние контакты, внутренние связи возвращаются при развороте.</div>';
      document.getElementById('groupTitle').addEventListener('change', (event) => {
        group.title = event.target.value.trim() || 'Узел';
        FBD.renderBlocks();
        renderProps();
      });
      document.getElementById('groupToggle').addEventListener('click', () => {
        if (collapsed) FBD.expandGroup(group.id);
        else FBD.collapseGroup(group.id);
      });
      document.getElementById('groupUngroup').addEventListener('click', () => FBD.ungroupGroup(group.id));
      return;
    }

    const block = FBD.blockById(selected.id);
    if (!block) { state.selected = null; renderProps(); return; }
    const passport = FBD.passportById(block.passport) || { name: block.passport };
    if (block.passport === 'ui.note') {
      // Кегль текста — выбором, а не вольным числом: у заметки это смысл
      // («мелкая сноска» или «заголовок раздела»), а не тонкая настройка.
      const currentSize = String(Math.max(9, Math.min(48, Number(block.params.fontSize) || 13)));
      const sizeOptions = [
        ['11', 'Мелкий · 11'],
        ['13', 'Обычный · 13'],
        ['16', 'Крупный · 16'],
        ['20', 'Очень крупный · 20'],
        ['26', 'Заголовок · 26'],
        ['32', 'Плакат · 32']
      ].map(([value, label]) =>
        '<option value="' + value + '"' + (value === currentSize ? ' selected' : '') + '>' + label + '</option>'
      ).join('');
      propsEl.innerHTML = '<h2>Заметка</h2>' +
        '<div class="sub">' + FBD.html(block.id) + ' · ui.note</div>' +
        '<div class="field"><label for="note-title">Заголовок</label>' +
          '<input id="note-title" type="text" value="' + FBD.html(block.params.title || '') + '"></div>' +
        '<div class="field note-fields"><label for="note-text">Текст</label>' +
          '<textarea id="note-text">' + FBD.html(block.params.text || '') + '</textarea></div>' +
        '<div class="field"><label for="note-width">Ширина, px</label>' +
          '<input id="note-width" type="number" min="180" step="10" value="' + Number(block.params.width || 360) + '"></div>' +
        '<div class="field"><label for="note-height">Высота, px</label>' +
          '<input id="note-height" type="number" min="80" step="10" value="' + Number(block.params.height || 150) + '"></div>' +
        '<div class="field"><label for="note-size">Размер текста</label>' +
          '<select id="note-size">' + sizeOptions + '</select></div>' +
        '<button class="delete" type="button" id="delBlock">Удалить заметку</button>' +
        '<div class="hint">Заметка хранится в scheme.json и не попадает в прошивку.</div>';
      const applyNote = () => {
        block.params.title = document.getElementById('note-title').value;
        block.params.text = document.getElementById('note-text').value;
        block.params.width = Math.max(180, Number(document.getElementById('note-width').value) || 360);
        block.params.height = Math.max(80, Number(document.getElementById('note-height').value) || 150);
        block.params.fontSize = Math.max(9, Math.min(48, Number(document.getElementById('note-size').value) || 13));
        FBD.renderBlocks();
      };
      ['note-title', 'note-text', 'note-width', 'note-height', 'note-size'].forEach((id) => {
        document.getElementById(id).addEventListener('change', applyNote);
      });
      document.getElementById('delBlock').addEventListener('click', () => FBD.deleteBlock(block.id));
      return;
    }
    const human = passport.human && typeof passport.human === 'object' ? passport.human : {};
    const helpRows = [
      ['Зачем нужен', human.problem],
      ['Как работает', human.how],
      ['Подсказка', human.tip]
    ].filter(([, text]) => text).map(([title, text]) =>
      '<div class="block-help-row"><b>' + FBD.html(title) + '</b><p>' + FBD.html(text) + '</p></div>'
    ).join('');
    const help = helpRows
      ? '<section class="block-help" aria-label="Что делает блок">' +
          '<div class="block-help-head"><span class="block-help-icon">' + FBD.html(human.icon || passport.icon || '◈') + '</span>' +
            '<span>Что делает блок</span></div>' + helpRows + '</section>'
      : '';
    const canChip = passport.kind === 'logic' || passport.kind === 'hardware';
    const isCompact = block.view === 'compact' || block.view === 'symbol';
    const viewField = canChip
      ? '<div class="field view-field"><label>Вид блока</label><div class="view-switch">' +
        '<button type="button" class="view-option' + (isCompact ? '' : ' active') + '" data-block-view="text">Текст</button>' +
        '<button type="button" class="view-option' + (isCompact ? ' active' : '') + '" data-block-view="compact">Чип</button>' +
        '</div></div>'
      : '';
    const fields = FBD.paramDefs(block).map(({ key, def }) => {
      const value = block.params[key];
      const id = 'param-' + key;
      if (def.type === 'select' && Array.isArray(def.options)) {
        const options = def.options.map((option) => {
          const optionValue = option && typeof option === 'object' ? (option.value ?? option.id ?? '') : option;
          const optionLabel = option && typeof option === 'object' ? (option.label ?? optionValue) : option;
          return '<option value="' + FBD.html(optionValue) + '"' + (String(optionValue) === String(value) ? ' selected' : '') + '>' + FBD.html(optionLabel) + '</option>';
        }).join('');
        return '<div class="field"><label for="' + id + '">' + FBD.html(def.title || key) + '</label><select id="' + id + '" data-param="' + FBD.html(key) + '">' + options + '</select></div>';
      }
      if (def.type === 'bool') {
        return '<div class="field"><label for="' + id + '">' + FBD.html(def.title || key) + '</label>' +
          '<select id="' + id + '" data-param="' + FBD.html(key) + '"><option value="false"' + (!value ? ' selected' : '') + '>нет</option><option value="true"' + (value ? ' selected' : '') + '>да</option></select></div>';
      }
      const inputType = def.type === 'integer' || def.type === 'number' || def.type === 'float' ? 'number' : 'text';
      const extra = inputType === 'number' ? ' step="' + (def.step || (def.type === 'integer' ? '1' : 'any')) + '"' : '';
      return '<div class="field"><label for="' + id + '">' + FBD.html(def.title || key) + (def.unit ? ' · ' + FBD.html(def.unit) : '') + '</label>' +
        '<input id="' + id + '" data-param="' + FBD.html(key) + '" type="' + inputType + '"' + extra + ' value="' + FBD.html(value ?? '') + '"></div>';
    }).join('');

    const propTypeName = String(passport.name || '');
    const propTypePart = propTypeName && propTypeName !== block.passport
      ? ' — <span class="prop-type-name">' + FBD.html(propTypeName) + '</span>'
      : '';
    propsEl.innerHTML = '<h2>' + FBD.html(FBD.instanceTitle ? FBD.instanceTitle(block) : (passport.name || block.passport)) + '</h2>' +
      (FBD.needsName && FBD.needsName(block)
        ? '<div class="hint hint-name">У блока нет своего названия. Напишите, что он делает, — например «Веб-часы»: имя видно на карточке схемы и в списке источников панели.</div>'
        : '') +
      '<div class="sub">' + FBD.html(block.id) + ' · <span class="prop-type-code">' + FBD.html(block.passport) + '</span>' + propTypePart + '</div>' +
      viewField +
      help +
      (fields || '<div class="hint">У блока нет параметров.</div>') +
      '<button class="delete" type="button" id="delBlock">Удалить блок</button>' +
      '<div class="hint">Параметры пишутся в scheme.json вместе с блоком.</div>';

    propsEl.querySelectorAll('[data-param]').forEach((input) => {
      input.addEventListener('change', () => {
        const key = input.getAttribute('data-param');
        let value = input.value;
        if (input.type === 'number') value = value === '' ? 0 : Number(value);
        if (input.tagName === 'SELECT' && (value === 'true' || value === 'false')) value = value === 'true';
        const oldChannels = FBD.visualChannels(block);
        if (key === 'channels') value = Math.max(1, Math.min(16, Math.round(Number(value)) || 1));
        block.params[key] = value;
        if (key === 'channels') migrateVisualChannels(block, oldChannels, value);
        FBD.renderBlocks();
        renderProps();
      });
    });
    propsEl.querySelectorAll('[data-block-view]').forEach((button) => {
      button.addEventListener('click', () => {
        block.view = button.getAttribute('data-block-view');
        FBD.renderAll();
        renderProps();
        FBD.setStatus('вид блока ' + block.id + ': ' + (block.view === 'text' ? 'текст' : 'компакт'));
      });
    });
    document.getElementById('delBlock').addEventListener('click', () => FBD.deleteBlock(block.id));
  }


  // ── палитра: раскрытие групп, одиночный клик и перетаскивание ───────────
  groupsEl.addEventListener('click', (event) => {
    const head = event.target.closest('.group-head');
    if (head) {
      const section = head.closest('.group');
      const name = section ? section.getAttribute('data-group') : '';
      if (!name) return;
      // Во время поиска сворачиваем ветку только на время: сохранённое
      // состояние раскрытия вернётся, как только запрос очищен.
      if (normalizeSearch(searchEl.value)) {
        if (searchCollapsedGroups.has(name)) searchCollapsedGroups.delete(name);
        else searchCollapsedGroups.add(name);
        applyPaletteFilter();
        return;
      }
      if (expandedGroups.has(name)) expandedGroups.delete(name);
      else expandedGroups.add(name);
      saveGroups();
      renderPalette();
      return;
    }

    const item = event.target.closest('.palette-item');
    if (!item) return;

    // Одиночный клик блок на холст не бросает: только подсветка и подсказка.
    groupsEl.querySelectorAll('.palette-item.active').forEach((el) => el.classList.remove('active'));
    item.classList.add('active');
    const passportId = item.getAttribute('data-passport');
    const passport = FBD.passportById(passportId);
    FBD.setStatus('«' + ((passport && passport.name) || passportId) + '» — двойной клик или перетаскивание, чтобы поставить на холст');
  });


  // Двойной клик — осознанный способ поставить блок из палитры.
  groupsEl.addEventListener('dblclick', (event) => {
    const item = event.target.closest('.palette-item');
    if (!item) return;
    const wrapRect = canvasWrap.getBoundingClientRect();
    const point = FBD.canvasPoint(wrapRect.left + wrapRect.width / 2, wrapRect.top + wrapRect.height / 2);
    addBlock(item.getAttribute('data-passport'), Math.max(20, point.x - 115), Math.max(20, point.y - 40));
  });


  groupsEl.addEventListener('dragstart', (event) => {
    const item = event.target.closest('.palette-item');
    if (!item) return;
    event.dataTransfer.setData('text/plain', item.getAttribute('data-passport'));
    event.dataTransfer.effectAllowed = 'copy';
  });


  canvasWrap.addEventListener('dragover', (event) => {
    event.preventDefault();
    event.dataTransfer.dropEffect = 'copy';
  });


  canvasWrap.addEventListener('drop', (event) => {
    event.preventDefault();
    const point = FBD.canvasPoint(event.clientX, event.clientY);
    const passportId = event.dataTransfer.getData('text/plain');
    if (!passportId) return;
    addBlock(passportId, point.x, point.y, true);
  });


  // Ввод только переключает видимость уже построенных строк: никакого
  // innerHTML на каждый символ, поле и каретка остаются нетронутыми.
  searchEl.addEventListener('input', () => {
    searchCollapsedGroups.clear();
    applyPaletteFilter();
  });

  searchEl.addEventListener('keydown', (event) => {
    if (event.key !== 'Escape' || event.isComposing || event.keyCode === 229) return;
    if (!searchEl.value) return;
    event.preventDefault();
    event.stopPropagation();
    clearPaletteSearch(true);
  });

  function keepSearchFocusOnMouseDown(button) {
    if (!button) return;
    button.addEventListener('mousedown', (event) => event.preventDefault());
  }

  keepSearchFocusOnMouseDown(searchFocusBtn);
  keepSearchFocusOnMouseDown(searchClearBtn);

  if (searchFocusBtn) {
    searchFocusBtn.addEventListener('click', () => focusPaletteSearch(false));
  }

  if (searchClearBtn) {
    searchClearBtn.addEventListener('click', () => clearPaletteSearch(true));
  }

  if (searchEmptyClearBtn) {
    searchEmptyClearBtn.addEventListener('click', () => clearPaletteSearch(true));
  }


  // Ctrl+F / Cmd+F в фазе перехвата: палитра получает сочетание раньше
  // любых глобальных обработчиков и встроенного поиска WebView.
  window.addEventListener('keydown', (event) => {
    if (!(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey) return;
    const key = String(event.key || '').toLowerCase();
    if (key !== 'f' && event.code !== 'KeyF') return;
    event.preventDefault();
    event.stopPropagation();
    if (typeof event.stopImmediatePropagation === 'function') event.stopImmediatePropagation();
    focusPaletteSearch(true);
  }, true);


  document.addEventListener('sia-language', () => {
    updateContourTexts();
    updateSearchTexts();
    // Пересобираем подписи групп под новый пакет языка, затем применяем поиск.
    // Раньше уже созданные узлы полагались только на i18n-наблюдатель и могли
    // остаться на прежнем языке до следующего перерисовывания палитры.
    renderPalette();
    if (typeof FBD.renderAll === 'function' && state.scheme) FBD.renderAll();
  });


  function hasActiveSearch() {
    return normalizeSearch(searchEl.value).length > 0;
  }


  // Кнопки в шапке палитры: свернуть/развернуть все группы разом.
  const collapseAllBtn = document.getElementById('groupsCollapseAll');

  const expandAllBtn = document.getElementById('groupsExpandAll');

  if (collapseAllBtn) {
    collapseAllBtn.addEventListener('click', () => {
      if (hasActiveSearch()) {
        groupsEl.querySelectorAll('.group:not([hidden])').forEach((section) => {
          const name = section.getAttribute('data-group');
          if (name) searchCollapsedGroups.add(name);
        });
        applyPaletteFilter();
      } else {
        expandedGroups.clear();
        saveGroups();
        renderPalette();
      }
      FBD.setStatus('все группы палитры свёрнуты');
    });
  }

  if (expandAllBtn) {
    expandAllBtn.addEventListener('click', () => {
      if (hasActiveSearch()) {
        searchCollapsedGroups.clear();
        applyPaletteFilter();
      } else {
        allGroupNames().forEach((name) => expandedGroups.add(name));
        saveGroups();
        renderPalette();
      }
      FBD.setStatus('все группы палитры развёрнуты');
    });
  }

  if (contourTabsEl) {
    contourTabsEl.addEventListener('click', (event) => {
      const button = event.target.closest('.palette-contour[data-contour]');
      if (button && contourTabsEl.contains(button)) setPaletteContour(button.getAttribute('data-contour'));
    });
    contourTabsEl.addEventListener('keydown', (event) => {
      const button = event.target.closest('.palette-contour[data-contour]');
      if (!button) return;
      const current = CONTOURS.indexOf(button.getAttribute('data-contour'));
      if (current < 0) return;
      let next = current;
      if (event.key === 'ArrowRight' || event.key === 'ArrowDown') next = (current + 1) % CONTOURS.length;
      else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') next = (current + CONTOURS.length - 1) % CONTOURS.length;
      else if (event.key === 'Home') next = 0;
      else if (event.key === 'End') next = CONTOURS.length - 1;
      else return;
      event.preventDefault();
      const target = contourButtons.find((item) => item.getAttribute('data-contour') === CONTOURS[next]);
      if (target) {
        target.focus();
        setPaletteContour(CONTOURS[next]);
      }
    });
  }


  updateSearchTexts();
  buildSearchTargets();
  applyPaletteFilter();


Object.assign(FBD, {
groupOrder, freeSpotFor, addBlock, renderPalette, portRow, portTypeLabel, setPortTypeMode, visualGlyph, migrateVisualChannels, renderProps
});
})(window.FBD = window.FBD || {});
