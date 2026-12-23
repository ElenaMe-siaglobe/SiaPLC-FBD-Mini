/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Состояние, паспорта, схема и математика сетки. */
(function (FBD) {
  'use strict';


  const canvas = document.getElementById('canvas');

  const canvasWrap = document.getElementById('canvasWrap');

  const blocksEl = document.getElementById('blocks');

  const wiresSvg = document.getElementById('wires');

  const groupsEl = document.getElementById('groups');

  const propsEl = document.getElementById('props');

  const searchEl = document.getElementById('search');

  const portSel = document.getElementById('portSel');

  const serialPortLabel = document.getElementById('serialPortLabel');

  const portLabel = document.getElementById('portLabel');


  const serialLog = document.getElementById('serialLog');

  const serialState = document.getElementById('serialState');

  const serialBaud = document.getElementById('serialBaud');

  const serialToggle = document.getElementById('serialToggle');

  const serialAutoScroll = document.getElementById('serialAutoScroll');

  const projectName = document.getElementById('projectName');

  const ideaModal = document.getElementById('ideaModal');

  const ideaKind = document.getElementById('ideaKind');

  const ideaCategory = document.getElementById('ideaCategory');

  const ideaProject = document.getElementById('ideaProject');

  const ideaAuthor = document.getElementById('ideaAuthor');

  const ideaText = document.getElementById('ideaText');

  const ideaStatus = document.getElementById('ideaStatus');

  const ideaSend = document.getElementById('ideaSend');

  const ideaSendAnon = document.getElementById('ideaSendAnon');

  const ideaTabForm = document.getElementById('ideaTabForm');

  const ideaTabFeed = document.getElementById('ideaTabFeed');

  const ideaFormPane = document.getElementById('ideaFormPane');

  const ideaFeedPane = document.getElementById('ideaFeedPane');

  const ideaFeedFilters = document.getElementById('ideaFeedFilters');

  const ideaFeedList = document.getElementById('ideaFeedList');

  const ideaFeedStatus = document.getElementById('ideaFeedStatus');

  const statusEl = document.getElementById('status');

  const emptyHint = document.getElementById('emptyHint');


  const state = {
    palette: [],
    projects: [],
    currentProjectPath: '',
    readOnly: false,
    panelLinks: {},
    panelLinkNames: {},
    panelLinkWidgets: {},
    panelLinksReady: false,
    byId: new Map(),
    scheme: { format: 'siaplc/fbd-mini/1', board: 'esp32-s3-devkitc-1', blocks: [], wires: [], groups: [], ui: { pages: [{ id: 'page1', name: 'Страница 1', comment: '' }], activePageId: 'page1' } },
    selected: null,
    selection: [],
    drag: null,
    marquee: null,
    pan: null,
    wireDrag: null,
    zoom: 1,
    cameraX: 0,
    cameraY: 0
  };


  const studioParams = new URLSearchParams(location.search);

  const studioPassport = studioParams.get('studio') || '';

  const studioClean = studioParams.get('clean') === '1';

  FBD.studioActive = false;


  const numericTypes = new Set(['float', 'real', 'int', 'number', 'double']);

  // ── сетка холста ───────────────────────────────────────────────────────
  // Размер настраивается, блоки привязываются к узлам (Shift переворачивает режим),
  // провода идут по линиям сетки.
  const GRID = { size: 8, snap: true, min: 4, max: 96 };


  function loadGrid() {
    try {
      const size = Number(localStorage.getItem('fbd-grid-size'));
      if (Number.isFinite(size) && size >= GRID.min && size <= GRID.max) GRID.size = size;
      const snap = localStorage.getItem('fbd-grid-snap');
      if (snap !== null) GRID.snap = snap !== '0';
    } catch (_) { /* настройки не критичны */ }
  }


  function saveGrid() {
    try {
      localStorage.setItem('fbd-grid-size', String(GRID.size));
      localStorage.setItem('fbd-grid-snap', GRID.snap ? '1' : '0');
    } catch (_) { /* переживём */ }
  }


  // Фон холста: у всех глаза разные, и выбирать его должен человек, а не программа.
  // Пустая строка — фон по умолчанию, тот самый тёмный.
  const BG = { color: '' };


  function loadBg() {
    try {
      const color = localStorage.getItem('fbd-bg');
      if (color && /^#[0-9a-f]{6}$/i.test(color)) BG.color = color.toLowerCase();
    } catch (_) { /* фон не критичен */ }
  }


  function saveBg() {
    try {
      localStorage.setItem('fbd-bg', BG.color || '');
    } catch (_) { /* переживём */ }
  }


  // Сетка дышит вместе с фоном: на светлом холсте линии темнеют, иначе их просто нет.
  function applyBg() {
    const root = document.documentElement;
    const color = BG.color;
    if (!color) {
      root.style.removeProperty('--canvas-bg');
      root.style.removeProperty('--grid-line');
      return;
    }

    root.style.setProperty('--canvas-bg', color);
    const r = parseInt(color.slice(1, 3), 16);
    const g = parseInt(color.slice(3, 5), 16);
    const b = parseInt(color.slice(5, 7), 16);
    const light = 0.299 * r + 0.587 * g + 0.114 * b > 140;
    root.style.setProperty('--grid-line', light ? 'rgba(40, 70, 120, .22)' : 'rgba(79, 140, 255, .07)');
  }



  function applyGrid() {
    canvasWrap.style.setProperty('--grid-size', GRID.size + 'px');
    const select = document.getElementById('gridSize');
    if (select && [...select.options].some((option) => option.value === String(GRID.size))) {
      select.value = String(GRID.size);
    }
    const button = document.getElementById('snapBtn');
    if (button) {
      button.setAttribute('aria-pressed', GRID.snap ? 'true' : 'false');
      button.title = GRID.snap
        ? 'Привязка к сетке включена (Shift — тянуть свободно)'
        : 'Привязка к сетке выключена (Shift — тянуть по сетке)';
    }
  }


  // Шаг привязки: Shift временно включает обратный режим.
  function gridStep(event) {
    const on = GRID.snap !== !!(event && event.shiftKey);
    return on ? GRID.size : 1;
  }


  function snapTo(value, step) {
    const size = step || GRID.size;
    return Math.round(value / size) * size;
  }


  function gridUp(value) {
    return Math.ceil(value / GRID.size) * GRID.size;
  }


  function gridDown(value) {
    return Math.floor(value / GRID.size) * GRID.size;
  }


  const html = (value) => String(value == null ? '' : value)
    .replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;').replaceAll("'", '&#39;');


  function setStatus(text, isError) {
    statusEl.textContent = text;
    statusEl.title = text || '';
    statusEl.className = 'status' + (isError ? ' err' : '');
  }


  let toastTimer = 0;

  function toast(text, kind) {
    // Всплывашки внизу больше не рисуем: все сообщения показывает полоса
    // сообщений окна (Avalonia) под второй панелью — там же, где ход сборки.
    if (window.chrome && window.chrome.webview) {
      try {
        window.chrome.webview.postMessage({ type: 'ui:message', text: String(text), kind: kind || '' });
        return;
      } catch (error) {
        // мост не ответил — ниже старый путь, чтобы сообщение не потерялось
      }
    }

    let el = document.querySelector('.toast');
    if (!el) {
      el = document.createElement('div');
      el.className = 'toast';
      document.body.appendChild(el);
    }
    el.textContent = text;
    el.className = 'toast show' + (kind === 'err' ? ' err' : kind === 'ok' ? ' ok' : '');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => el.classList.remove('show'), 5200);
  }


  // Правая зона статус-бара: короткая надпись на пару секунд, потом гаснет.
  // Путь и имя схемы сюда не пишем — проект виден в заголовке окна.
  let footerTimer = 0;

  function flashFooter(text, ms) {
    const el = document.getElementById('footerRight');
    if (!el) return;
    el.textContent = text || '';
    clearTimeout(footerTimer);
    if (!text) return;
    footerTimer = setTimeout(() => { el.textContent = ''; }, ms || 2600);
  }


  // Левая зона статус-бара: постоянная надпись — масштаб холста.
  function setFooterLeft(text) {
    const el = document.getElementById('footerLeft');
    if (el) el.textContent = text || '';
  }


  function blockById(id) {
    return state.scheme.blocks.find((b) => b.id === id) || null;
  }


  function passportById(id) {
    return state.byId.get(id) || null;
  }


  // ── визуальные узлы (свёрнутые подсхемы) ───────────────────────────────
  // Узел — только вид: blocks и wires в scheme.json не меняются. Внутри узла
  // лежит список id, поэтому развернуть его можно в любой момент.
  function groupById(id) {
    return (state.scheme.groups || []).find((group) => group.id === id) || null;
  }


  function groupForBlock(blockId) {
    return (state.scheme.groups || []).find((group) =>
      group.collapsed !== false && group.blocks.indexOf(blockId) >= 0) || null;
  }


  function groupOfBlock(blockId) {
    return (state.scheme.groups || []).find((group) =>
      group.blocks.indexOf(blockId) >= 0) || null;
  }


  function newGroupId() {
    const used = new Set([
      ...state.scheme.blocks.map((block) => block.id),
      ...(state.scheme.groups || []).map((group) => group.id)
    ]);
    let number = 1;
    while (used.has('g' + number)) number++;
    return 'g' + number;
  }


  const VISUAL_MULTI = new Set(['ui.terminal', 'ui.optocoupler', 'ui.relay_out', 'ui.transistor_out']);


  function visualChannels(block) {
    const raw = Number(block && block.params ? block.params.channels : 1);
    return Math.max(1, Math.min(16, Math.round(raw) || 1));
  }


  function portsOf(block, direction) {
    const passport = passportById(block.passport);
    if (!passport) return [];
    if (VISUAL_MULTI.has(block.passport)) {
      const channels = visualChannels(block);
      if (channels > 1) {
        const prefix = direction === 'inputs' ? 'in' : 'out';
        return Array.from({ length: channels }, (_, index) => ({
          id: prefix + (index + 1),
          type: 'any',
          label: prefix + (index + 1)
        }));
      }
    }
    return Array.isArray(passport[direction]) ? passport[direction] : [];
  }


  function paramDefs(block) {
    const passport = passportById(block.passport);
    if (!passport || !passport.parameters || typeof passport.parameters !== 'object') {
      return [];
    }
    // Параметры блока описывает паспорт: страница ничего не добавляет по ID.
    // Явный order в паспорте задаёт порядок полей (например, имя сети раньше пароля).
    const entries = Object.entries(passport.parameters).map(([key, def]) => ({ key, def: def || {} }));
    entries.sort((a, b) => {
      // Название экземпляра — всегда первым полем: его и хочется заполнить в первую очередь.
      const va = a.key === 'title' ? -1 : (Number.isFinite(Number(a.def.order)) ? Number(a.def.order) : Number.MAX_SAFE_INTEGER);
      const vb = b.key === 'title' ? -1 : (Number.isFinite(Number(b.def.order)) ? Number(b.def.order) : Number.MAX_SAFE_INTEGER);
      return va - vb;
    });
    return entries;
  }


  function defaultParam(def) {
    if (def && Object.prototype.hasOwnProperty.call(def, 'default')) return def.default;
    if (def && def.type === 'select' && Array.isArray(def.options) && def.options.length) {
      const first = def.options[0];
      return first && typeof first === 'object' ? (first.value ?? first.id ?? '') : first;
    }
    if (def && def.type === 'bool') return false;
    if (def && (def.type === 'integer' || def.type === 'number' || def.type === 'float')) return 0;
    return '';
  }


  function newBlockId(passportId) {
    const tail = passportId.split('.').pop().replace(/[^a-z0-9_]/gi, '') || 'block';
    let n = 1;
    while (blockById(tail + n)) n++;
    return tail + n;
  }


  // Габариты нового блока — по паспорту, чтобы не ставить его впритык к соседям.
  function blockSizeEstimate(passportId) {
    if (passportId === 'ui.note') return { w: 360, h: 150 };
    if (passportId === 'ui.mcu_esp32s3') return { w: 380, h: 320 };
    if (passportId.startsWith('ui.')) return { w: 300, h: 280 };
    return { w: 250, h: 160 };
  }


  function deleteBlock(id) {
    state.scheme.blocks = state.scheme.blocks.filter((b) => b.id !== id);
    state.scheme.wires = state.scheme.wires.filter((w) => !w.from.startsWith(id + '.') && !w.to.startsWith(id + '.'));
    // Узел без двух участников перестаёт быть узлом: одиночку незачем прятать.
    if (Array.isArray(state.scheme.groups)) {
      state.scheme.groups = state.scheme.groups
        .map((group) => ({ ...group, blocks: group.blocks.filter((member) => member !== id) }))
        .filter((group) => group.blocks.length >= 2);
    }
    state.selection = state.selection.filter((selectedId) => selectedId !== id);
    if (state.selected && state.selected.id === id) {
      state.selected = state.selection.length
        ? { kind: 'block', id: state.selection[state.selection.length - 1] }
        : null;
    }
    FBD.renderAll();
  }


  function deleteWire(index) {
    state.scheme.wires.splice(index, 1);
    state.selected = null;
    FBD.renderAll();
  }


  // ── выделение ──────────────────────────────────────────────────────────
  // Рамкой выделяется несколько блоков и заметок. selected — «ведущий» объект
  // для панели свойств (это последний блок выделения или провод).
  function isBlockSelected(id) {
    return state.selection.indexOf(id) >= 0;
  }


  function setSelection(ids) {
    state.selection = (Array.isArray(ids) ? ids : []).filter(Boolean);
    const single = state.selection.length === 1 ? groupById(state.selection[0]) : null;
    state.selected = single
      ? { kind: 'group', id: single.id }
      : (state.selection.length
        ? { kind: 'block', id: state.selection[state.selection.length - 1] }
        : null);
  }


  function clearSelection() {
    state.selection = [];
    state.selected = null;
  }


  function typeCompatible(a, b) {
    if (!a || !b || a === 'any' || b === 'any') return true;
    if (a === b) return true;
    return numericTypes.has(a) && numericTypes.has(b);
  }


  function wireToInput(blockId, portId) {
    return state.scheme.wires.find((w) => w.to === blockId + '.' + portId) || null;
  }


  function makeWire(fromBlock, fromPort, toBlock, toPort) {
    const fromType = (portsOf(fromBlock, 'outputs').find((p) => p.id === fromPort) || {}).type;
    const toType = (portsOf(toBlock, 'inputs').find((p) => p.id === toPort) || {}).type;
    if (!typeCompatible(fromType, toType)) {
      toast('Нельзя соединить ' + fromType + ' с ' + toType, 'err');
      return false;
    }
    if (wireToInput(toBlock.id, toPort)) {
      toast('Вход ' + toBlock.id + '.' + toPort + ' уже занят', 'err');
      return false;
    }
    if (fromBlock.id === toBlock.id) {
      toast('Блок нельзя соединить сам с собой', 'err');
      return false;
    }
    state.scheme.wires.push({ from: fromBlock.id + '.' + fromPort, to: toBlock.id + '.' + toPort });
    return true;
  }


  // ── Страницы схемы (листы) ─────────────────────────────────────────────
  // Листы — только визуальный слой: blocks/wires остаются единым графом.
  function pageUi() {
    if (!state.scheme.ui || typeof state.scheme.ui !== 'object') state.scheme.ui = {};
    if (!Array.isArray(state.scheme.ui.pages) || !state.scheme.ui.pages.length) {
      state.scheme.ui.pages = [{ id: 'page1', name: 'Страница 1', comment: '' }];
    }
    if (!state.scheme.ui.pages.some((page) => page.id === state.scheme.ui.activePageId)) {
      state.scheme.ui.activePageId = state.scheme.ui.pages[0].id;
    }
    return state.scheme.ui;
  }

  function pages() {
    return pageUi().pages;
  }

  function activePageId() {
    return pageUi().activePageId;
  }

  function pageById(id) {
    return pages().find((page) => page.id === id) || null;
  }

  function pageIdOfBlock(block) {
    const raw = block && block.ui && typeof block.ui === 'object' ? block.ui.pageId : '';
    return raw && pageById(raw) ? raw : pages()[0].id;
  }

  function setActivePage(id) {
    if (!pageById(id)) return false;
    pageUi().activePageId = id;
    return true;
  }

  function newPageId() {
    let n = pages().length + 1;
    let id = 'page' + n;
    while (pageById(id)) { n += 1; id = 'page' + n; }
    return id;
  }

  function addPage(name, comment) {
    const ui = pageUi();
    const page = {
      id: newPageId(),
      name: String(name == null ? '' : name).trim() || ('Страница ' + (ui.pages.length + 1)),
      comment: String(comment == null ? '' : comment).trim()
    };
    ui.pages.push(page);
    return page;
  }

  function updatePage(id, name, comment) {
    const page = pageById(id);
    if (!page) return false;
    const nextName = String(name == null ? '' : name).trim();
    if (nextName) page.name = nextName;
    page.comment = String(comment == null ? '' : comment).trim();
    return true;
  }

  function deletePage(id) {
    const ui = pageUi();
    if (ui.pages.length <= 1) return false;
    const index = ui.pages.findIndex((page) => page.id === id);
    if (index < 0) return false;
    ui.pages.splice(index, 1);
    const fallback = ui.pages[0];
    state.scheme.blocks.forEach((block) => {
      if (block.ui && block.ui.pageId === id) {
        block.ui.pageId = fallback.id;
      }
    });
    if (ui.activePageId === id) ui.activePageId = fallback.id;
    return true;
  }

  function moveBlocksToPage(ids, pageId) {
    if (!pageById(pageId)) return 0;
    const selected = new Set(ids || []);
    let moved = 0;
    state.scheme.blocks.forEach((block) => {
      if (!selected.has(block.id)) return;
      if (!block.ui || typeof block.ui !== 'object' || Array.isArray(block.ui)) block.ui = {};
      block.ui.pageId = pageId;
      moved += 1;
    });
    return moved;
  }

  function endpointBlockId(endpoint) {
    const text = String(endpoint || '');
    const dot = text.indexOf('.');
    return dot > 0 ? text.slice(0, dot) : text;
  }

  function wirePageIds(wire) {
    const fromBlock = state.scheme.blocks.find((block) => block.id === endpointBlockId(wire.from));
    const toBlock = state.scheme.blocks.find((block) => block.id === endpointBlockId(wire.to));
    return {
      fromPageId: pageIdOfBlock(fromBlock),
      toPageId: pageIdOfBlock(toBlock)
    };
  }

  function wireCrossPage(wire) {
    const info = wirePageIds(wire);
    return info.fromPageId !== info.toPageId;
  }

  function wireAutoTerminalName(wire) {
    return wireCrossPage(wire) ? String(wire.from || '') : '';
  }

  function wireEffectiveTerminalName(wire) {
    return wireTerminalName(wire) || wireAutoTerminalName(wire);
  }

  function normalizeScheme(value) {
    const rawUi = value.ui && typeof value.ui === 'object' && !Array.isArray(value.ui) ? value.ui : {};
    const pages = [];
    const usedPageIds = new Set();
    (Array.isArray(rawUi.pages) ? rawUi.pages : []).forEach((page, index) => {
      if (!page || typeof page !== 'object') return;
      let id = String(page.id == null ? '' : page.id).trim();
      if (!id) id = 'page' + (index + 1);
      while (usedPageIds.has(id)) id += '_' + (index + 1);
      usedPageIds.add(id);
      pages.push({
        id,
        name: String(page.name == null ? '' : page.name).trim() || ('Страница ' + (pages.length + 1)),
        comment: String(page.comment == null ? '' : page.comment).trim()
      });
    });
    if (!pages.length) pages.push({ id: 'page1', name: 'Страница 1', comment: '' });
    let activePageId = String(rawUi.activePageId == null ? '' : rawUi.activePageId).trim();
    if (!pages.some((page) => page.id === activePageId)) activePageId = pages[0].id;
    const pageById = new Map(pages.map((page) => [page.id, page]));
    const ui = Object.assign({}, rawUi, { pages, activePageId });

    const scheme = {
      format: value.format || 'siaplc/fbd-mini/1',
      board: value.board || 'esp32-s3-devkitc-1',
      blocks: Array.isArray(value.blocks) ? value.blocks : [],
      wires: Array.isArray(value.wires) ? value.wires : [],
      groups: Array.isArray(value.groups) ? value.groups : [],
      ui
    };
    // Виджеты — принадлежность панели HMI, на холсте схемы им не место:
    // старую схему с блоками ui.widget чистим при загрузке вместе с их проводами.
    const widgetIds = new Set(scheme.blocks
      .filter((block) => block && String(block.passport) === 'ui.widget')
      .map((block) => String(block.id)));
    scheme.blocks = scheme.blocks
      .filter((block) => block && block.id && block.passport && !widgetIds.has(String(block.id)))
      .map((block) => {
        const blockUi = block.ui && typeof block.ui === 'object' && !Array.isArray(block.ui) ? Object.assign({}, block.ui) : {};
        const rawPageId = String(block.pageId || blockUi.pageId || '').trim();
        if (rawPageId && pageById.has(rawPageId)) blockUi.pageId = rawPageId;
        else delete blockUi.pageId;
        const mapped = {
          id: String(block.id),
          passport: String(block.passport),
          x: Number(block.x) || 0,
          y: Number(block.y) || 0,
          view: (block.view === 'symbol' || block.view === 'compact') ? 'compact' : 'text',
          params: block.params && typeof block.params === 'object' ? block.params : {}
        };
        if (Object.keys(blockUi).length) mapped.ui = blockUi;
        return mapped;
      });
    scheme.wires = scheme.wires
      .filter((wire) => wire && wire.from && wire.to)
      .filter((wire) => ![...widgetIds].some((id) =>
        String(wire.from).startsWith(id + '.') || String(wire.to).startsWith(id + '.')));

    // Узлы — визуальные оболочки. На диск идут вместе со схемой, но участники
    // обязаны существовать: осиротевший узел после удаления блока не нужен.
    const known = new Set(scheme.blocks.map((block) => block.id));
    const cleaned = scheme.groups
      .filter((group) => group && group.id && Array.isArray(group.blocks))
      .map((group) => ({
        id: String(group.id),
        title: String(group.title || 'Узел'),
        blocks: group.blocks.map(String).filter((id) => known.has(id)),
        x: Number(group.x) || 0,
        y: Number(group.y) || 0,
        collapsed: group.collapsed !== false
      }));
    // Один блок — один узел: вложенные оболочки не поддерживаются.
    const claimed = new Set();
    scheme.groups = [];
    for (const group of cleaned) {
      group.blocks = group.blocks.filter((id) => !claimed.has(id));
      if (group.blocks.length < 2) continue;
      group.blocks.forEach((id) => claimed.add(id));
      scheme.groups.push(group);
    }
    return scheme;
  }

  // ── Клеммы провода ──────────────────────────────────────────────────────
  // Это только оформление холста. Провод как был одним ребром from→to, так
  // им и остаётся; кодогенератор поле wire.ui не читает.
  function wireTerminalName(wire) {
    if (!wire || !wire.ui || typeof wire.ui !== 'object') return '';
    const raw = wire.ui.terminal;
    const name = typeof raw === 'string' ? raw : (raw && typeof raw === 'object' ? raw.name : '');
    return String(name == null ? '' : name).replace(/\s+/g, ' ').trim().slice(0, 64);
  }

  function setWireTerminal(index, name) {
    const wire = state.scheme.wires[index];
    if (!wire) return false;
    const clean = String(name == null ? '' : name).replace(/\s+/g, ' ').trim().slice(0, 64);
    if (!clean) return clearWireTerminal(index);
    if (!wire.ui || typeof wire.ui !== 'object' || Array.isArray(wire.ui)) wire.ui = {};
    const previous = wire.ui.terminal && typeof wire.ui.terminal === 'object' ? wire.ui.terminal : {};
    wire.ui.terminal = Object.assign({}, previous, { name: clean });
    return true;
  }

  function clearWireTerminal(index) {
    const wire = state.scheme.wires[index];
    if (!wire) return false;
    if (wire.ui && typeof wire.ui === 'object') {
      delete wire.ui.terminal;
      if (!Object.keys(wire.ui).length) delete wire.ui;
    }
    return true;
  }

  function wireTerminalOffset(wire, side) {
    if ((side !== 'source' && side !== 'receiver') || !wire || !wire.ui || typeof wire.ui !== 'object') {
      return { x: 0, y: 0 };
    }
    const terminal = wire.ui.terminal;
    const offset = terminal && typeof terminal === 'object' ? terminal[side] : null;
    const x = Number(offset && offset.x);
    const y = Number(offset && offset.y);
    return { x: Number.isFinite(x) ? x : 0, y: Number.isFinite(y) ? y : 0 };
  }

  function setWireTerminalOffset(index, side, x, y) {
    const wire = state.scheme.wires[index];
    if (!wire || !wire.ui || !wire.ui.terminal || typeof wire.ui.terminal !== 'object') return false;
    if (side !== 'source' && side !== 'receiver') return false;
    const nx = Math.round((Number(x) || 0) * 10) / 10;
    const ny = Math.round((Number(y) || 0) * 10) / 10;
    if (Math.abs(nx) < 0.05 && Math.abs(ny) < 0.05) delete wire.ui.terminal[side];
    else wire.ui.terminal[side] = { x: nx, y: ny };
    return true;
  }

  function resetWireTerminalOffsets(index) {
    const wire = state.scheme.wires[index];
    if (!wire || !wire.ui || !wire.ui.terminal || typeof wire.ui.terminal !== 'object') return false;
    delete wire.ui.terminal.source;
    delete wire.ui.terminal.receiver;
    return true;
  }


  FBD.el = {
    canvas, canvasWrap, blocksEl, wiresSvg, groupsEl, propsEl, searchEl, portSel, serialPortLabel, serialBaud, serialToggle, serialAutoScroll, portLabel, serialLog, serialState, projectName, ideaModal, ideaKind, ideaCategory, ideaProject, ideaAuthor, ideaText, ideaStatus, ideaSend, ideaSendAnon, ideaTabForm, ideaTabFeed, ideaFormPane, ideaFeedPane, ideaFeedFilters, ideaFeedList, ideaFeedStatus, statusEl, emptyHint
  };
  Object.assign(FBD, {
    canvas, canvasWrap, blocksEl, wiresSvg, groupsEl, propsEl, searchEl, portSel, serialPortLabel, serialBaud, serialToggle, serialAutoScroll, portLabel, serialLog, serialState, projectName, ideaModal, ideaKind, ideaCategory, ideaProject, ideaAuthor, ideaText, ideaStatus, ideaSend, ideaSendAnon, ideaTabForm, ideaTabFeed, ideaFormPane, ideaFeedPane, ideaFeedFilters, ideaFeedList, ideaFeedStatus, statusEl, emptyHint, state, studioParams, studioPassport, studioClean, numericTypes, GRID, loadGrid, saveGrid, applyGrid, BG, loadBg, saveBg, applyBg, gridStep, snapTo, gridUp, gridDown, html, setStatus, toastTimer, toast, flashFooter, setFooterLeft, blockById, passportById, groupById, groupForBlock, groupOfBlock, newGroupId, VISUAL_MULTI, visualChannels, portsOf, paramDefs, defaultParam, newBlockId, blockSizeEstimate, deleteBlock, deleteWire, isBlockSelected, setSelection, clearSelection, typeCompatible, wireToInput, makeWire, normalizeScheme, wireTerminalName, setWireTerminal, clearWireTerminal, wireTerminalOffset, setWireTerminalOffset, resetWireTerminalOffsets, pageUi, pages, activePageId, pageById, pageIdOfBlock, setActivePage, addPage, updatePage, deletePage, moveBlocksToPage, wirePageIds, wireCrossPage, wireAutoTerminalName, wireEffectiveTerminalName,
  });
})(window.FBD = window.FBD || {});
