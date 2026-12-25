/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Спецификация блоков схемы: единая таблица по всем листам, поиск, сортировка,
   переход к блоку и экспорт XLSX (OpenXML в ZIP) / TXT (UTF-8) без библиотек. */
(function (FBD) {
  'use strict';

  const state = FBD.state;
  const modal = document.getElementById('specModal');
  if (!modal) return;
  const titleEl = document.getElementById('specTitle');
  const leadEl = document.getElementById('specLead');
  const closeEl = document.getElementById('specClose');
  const searchEl = document.getElementById('specSearch');
  const pageEl = document.getElementById('specPage');
  const resetEl = document.getElementById('specReset');
  const countEl = document.getElementById('specCount');
  const exportXlsxEl = document.getElementById('specExportXlsx');
  const exportTxtEl = document.getElementById('specExportTxt');
  const tableEl = document.getElementById('specTable');
  const bodyEl = document.getElementById('specBody');
  const headEl = tableEl ? tableEl.querySelector('thead') : null;
  const emptyEl = document.getElementById('specEmpty');
  const statusEl = document.getElementById('specStatus');

  const COLUMNS = ['id', 'type', 'title', 'page', 'pins', 'key', 'hmi'];
  let isOpen = false;
  let modelRows = [];
  let visibleRows = [];
  let sortKey = 'id';
  let sortDir = 1;
  let pageFilter = '';

  function T(key, vars, fallback) {
    let value = '';
    const i18n = window.SiaI18n;
    if (i18n && typeof i18n.text === 'function') {
      try { value = i18n.text(key, vars); } catch (_) { value = ''; }
    }
    if (value) return value;
    return String(fallback || '').replace(/\{([a-zA-Z0-9_]+)\}/g, (match, name) =>
      vars && Object.prototype.hasOwnProperty.call(vars, name) ? String(vars[name]) : match);
  }

  function currentLanguage() {
    const i18n = window.SiaI18n;
    try { return i18n && typeof i18n.get === 'function' ? i18n.get() : 'ru'; } catch (_) { return 'ru'; }
  }

  function localeTag() {
    const code = currentLanguage();
    return code === 'en' ? 'en-US' : code === 'zh' ? 'zh-CN' : 'ru-RU';
  }

  function dash(value) {
    const text = String(value === undefined || value === null ? '' : value).trim();
    return text || '—';
  }

  function normalized(value) {
    return String(value === undefined || value === null ? '' : value).toLocaleLowerCase();
  }

  function localizedPassportName(passport) {
    const name = String((passport && passport.name) || (passport && passport.id) || '').trim();
    if (!name) return '';
    const i18n = window.SiaI18n;
    if (i18n && typeof i18n.translate === 'function') {
      try {
        const translated = i18n.translate(name);
        if (translated) return translated;
      } catch (_) { /* остаётся имя из паспорта */ }
    }
    return name;
  }

  function projectLabel() {
    const file = String(state.currentProjectPath || '');
    if (file) {
      const parts = file.split(/[\\/]/).filter(Boolean);
      if (parts.length >= 2) return parts[parts.length - 2];
    }
    const el = document.getElementById('projectName');
    return String(el && el.textContent || '').trim() || 'SiaPLC-FBD-Mini';
  }

  function pageInfo(block) {
    const id = FBD.pageIdOfBlock(block);
    const page = FBD.pageById(id);
    return { id: id, name: String((page && page.name) || id || '') };
  }

  function linkedWidgetNames(block, key) {
    if (!key) return [];
    const widgets = state.panelLinkWidgets && Array.isArray(state.panelLinkWidgets[key])
      ? state.panelLinkWidgets[key] : [];
    const names = [];
    const seen = new Set();
    for (const widget of widgets) {
      const name = String((widget && (widget.name || widget.type || widget.id)) || '').trim();
      if (!name || seen.has(name)) continue;
      seen.add(name);
      names.push(name);
    }
    return names;
  }

  function buildRows(blocks) {
    const list = Array.isArray(blocks)
      ? blocks
      : ((state.scheme && Array.isArray(state.scheme.blocks)) ? state.scheme.blocks : []);
    const pages = typeof FBD.pages === 'function' ? FBD.pages() : [];
    const pageOrder = new Map(pages.map((page, index) => [page.id, index]));
    const rows = list.map((block, index) => {
      const passport = FBD.passportById(String(block && block.passport || '')) || { id: block && block.passport, name: block && block.passport };
      const passportId = String(passport.id || (block && block.passport) || '');
      const page = pageInfo(block);
      const key = FBD.linkKey ? String(FBD.linkKey(block) || '').trim() : '';
      const hmiNames = linkedWidgetNames(block, key);
      return {
        rawId: String(block && block.id || ''),
        index: index,
        id: passportId + (FBD.instanceNumber ? FBD.instanceNumber(block) : ''),
        type: localizedPassportName(passport),
        title: String(block && block.params && block.params.title || '').trim(),
        pageId: page.id,
        pageName: page.name,
        pageOrder: pageOrder.has(page.id) ? pageOrder.get(page.id) : pages.length,
        pins: FBD.hardwareBinding ? FBD.hardwareBinding(block) : '',
        pinInfo: FBD.hardwarePins ? FBD.hardwarePins(block) : [],
        key: key,
        hmi: hmiNames.join(', '),
        conflictNumbers: [],
        conflictText: '',
        exportPins: ''
      };
    });

    // Один GPIO у разных блоков (или дважды у одного) — общий конфликт.
    const owners = new Map();
    rows.forEach((row) => {
      const seenInRow = new Map();
      row.pinInfo.forEach((pin) => {
        const number = Number(pin.number);
        if (!Number.isInteger(number)) return;
        seenInRow.set(number, (seenInRow.get(number) || 0) + 1);
      });
      seenInRow.forEach((uses, number) => {
        const entry = owners.get(number) || { rows: new Set(), uses: 0 };
        entry.rows.add(row.rawId);
        entry.uses += uses;
        owners.set(number, entry);
      });
    });
    rows.forEach((row) => {
      const bad = [];
      row.pinInfo.forEach((pin) => {
        const number = Number(pin.number);
        const entry = owners.get(number);
        if (!Number.isInteger(number) || !entry) return;
        if ((entry.rows.size > 1 || entry.uses > 1) && bad.indexOf(number) < 0) bad.push(number);
      });
      bad.sort((a, b) => a - b);
      row.conflictNumbers = bad;
      row.conflictText = bad.length
        ? T('spec.conflict', { numbers: bad.join(', ') }, 'конфликт GPIO ' + bad.join(', '))
        : '';
      row.exportPins = row.pins ? row.pins : '—';
      if (bad.length) row.exportPins += ' ⚠ ' + row.conflictText;
    });
    return rows;
  }

  function pageList() {
    const pages = typeof FBD.pages === 'function' ? FBD.pages() : [];
    return pages.length ? pages : [{ id: 'page1', name: 'Страница 1' }];
  }

  function refreshPageOptions() {
    if (!pageEl) return;
    const pages = pageList();
    pageEl.innerHTML = '<option value="">' + FBD.html(T('spec.allPages', null, 'Все страницы')) + '</option>' +
      pages.map((page) => '<option value="' + FBD.html(page.id) + '">' + FBD.html(page.name) + '</option>').join('');
    if (pageFilter && pages.some((page) => page.id === pageFilter)) pageEl.value = pageFilter;
    else { pageFilter = ''; pageEl.value = ''; }
  }

  function filteredRows() {
    const q = normalized(searchEl && searchEl.value || '').trim();
    const result = modelRows.filter((row) => {
      if (pageFilter && row.pageId !== pageFilter) return false;
      if (!q) return true;
      const haystack = normalized([
        row.id, row.rawId, row.type, row.title, row.pageName, row.pins, row.key, row.hmi
      ].join(' '));
      return haystack.indexOf(q) >= 0;
    });
    const collatorLocale = localeTag();
    const valueOf = (row) => {
      switch (sortKey) {
        case 'type': return row.type;
        case 'title': return row.title;
        case 'page': return String(row.pageOrder).padStart(6, '0') + ' ' + row.pageName;
        case 'pins': return row.pins;
        case 'key': return row.key;
        case 'hmi': return row.hmi;
        default: return row.id;
      }
    };
    result.sort((a, b) => {
      let resultCompare;
      try {
        resultCompare = String(valueOf(a)).localeCompare(String(valueOf(b)), collatorLocale, { numeric: true, sensitivity: 'base' });
      } catch (_) {
        resultCompare = String(valueOf(a)).localeCompare(String(valueOf(b)));
      }
      return (resultCompare * sortDir) || (a.index - b.index);
    });
    return result;
  }

  function applyStaticTexts() {
    modal.querySelectorAll('[data-spec-key]').forEach((el) => {
      const key = el.getAttribute('data-spec-key');
      if (!key) return;
      el.textContent = T(key, null, el.textContent);
    });
    if (searchEl) {
      searchEl.setAttribute('placeholder', T('spec.searchPlaceholder', null, searchEl.getAttribute('placeholder') || ''));
      searchEl.setAttribute('aria-label', T('spec.searchLabel', null, searchEl.getAttribute('aria-label') || ''));
    }
    if (closeEl) {
      const closeText = T('spec.close', null, 'Закрыть');
      closeEl.setAttribute('aria-label', closeText);
      closeEl.setAttribute('title', closeText);
    }
    if (resetEl) resetEl.setAttribute('title', T('spec.resetTitle', null, 'Очистить поиск и фильтр по странице'));
    [exportXlsxEl, exportTxtEl].forEach((button) => {
      if (button) button.setAttribute('title', T('spec.exportTitle', null, 'Экспортировать видимую таблицу'));
    });
    if (pageEl && pageEl.options.length) {
      pageEl.options[0].textContent = T('spec.allPages', null, 'Все страницы');
    }
    if (modal) modal.setAttribute('aria-label', T('spec.title', null, 'Спецификация блоков схемы'));
  }

  function updateSortUi() {
    if (!headEl) return;
    headEl.querySelectorAll('button[data-sort]').forEach((button) => {
      const key = button.getAttribute('data-sort');
      const th = button.closest('th');
      const arrow = button.querySelector('.spec-arrow');
      const isActive = key === sortKey;
      if (arrow) arrow.textContent = isActive ? (sortDir > 0 ? '▲' : '▼') : '↕';
      if (th) th.setAttribute('aria-sort', isActive ? (sortDir > 0 ? 'ascending' : 'descending') : 'none');
      const caption = button.querySelector('[data-spec-key]');
      const column = caption ? caption.textContent : key;
      button.setAttribute('aria-label', T('spec.sortBy', { column: column }, 'Сортировать по столбцу «' + column + '»'));
    });
  }

  function renderRows() {
    visibleRows = filteredRows();
    if (bodyEl) {
      bodyEl.innerHTML = visibleRows.map((row) => {
        const conflict = row.conflictNumbers.length > 0;
        const conflictTitle = conflict
          ? ' title="' + FBD.html(row.conflictText) + '"'
          : '';
        const pinContent = row.pins
          ? '<span class="spec-pin-text">' + FBD.html(row.pins) + '</span>' +
            (conflict ? ' <span class="spec-conflict-badge"' + conflictTitle + '>⚠ ' + FBD.html(row.conflictText) + '</span>' : '')
          : '<span class="spec-muted">—</span>';
        return '<tr class="spec-row' + (conflict ? ' has-conflict' : '') + '" data-spec-row="' + FBD.html(row.rawId) + '" tabindex="0">' +
          '<td class="spec-col-id"><code>' + FBD.html(row.id) + '</code></td>' +
          '<td>' + FBD.html(dash(row.type)) + '</td>' +
          '<td class="spec-title-cell">' + (row.title ? FBD.html(row.title) : '<span class="spec-muted">—</span>') + '</td>' +
          '<td>' + FBD.html(dash(row.pageName)) + '</td>' +
          '<td class="spec-pins' + (conflict ? ' has-conflict' : '') + '">' + pinContent + '</td>' +
          '<td>' + (row.key ? '<code>' + FBD.html(row.key) + '</code>' : '<span class="spec-muted">—</span>') + '</td>' +
          '<td>' + (row.hmi ? FBD.html(row.hmi) : '<span class="spec-muted">—</span>') + '</td>' +
          '</tr>';
      }).join('');
    }
    if (emptyEl) emptyEl.classList.toggle('hidden', visibleRows.length > 0);
    if (countEl) countEl.textContent = T('spec.count', { shown: visibleRows.length, total: modelRows.length }, 'Показано: ' + visibleRows.length + ' из ' + modelRows.length);
    updateSortUi();
  }

  function refresh() {
    applyStaticTexts();
    modelRows = buildRows();
    refreshPageOptions();
    renderRows();
  }

  function openSpecification() {
    if (!modal) return;
    if (typeof FBD.closeHotkeys === 'function') FBD.closeHotkeys();
    isOpen = true;
    if (statusEl) statusEl.textContent = '';
    modal.classList.remove('hidden');
    document.body.classList.add('spec-open');
    refresh();
    if (searchEl) {
      searchEl.value = '';
      try { searchEl.focus({ preventScroll: true }); } catch (_) { try { searchEl.focus(); } catch (__) {} }
    }
    if (window.chrome && window.chrome.webview && typeof FBD.post === 'function') {
      try { FBD.post({ type: 'panel-links', case: '' }); } catch (_) {}
    }
  }

  function closeSpecification() {
    if (!modal || !isOpen) return;
    isOpen = false;
    modal.classList.add('hidden');
    document.body.classList.remove('spec-open');
    if (statusEl) statusEl.textContent = '';
  }

  function revealRow(rawId) {
    const block = FBD.blockById(rawId);
    if (!block) return;
    closeSpecification();
    const pageId = FBD.pageIdOfBlock(block);
    const collapsed = typeof FBD.groupForBlock === 'function' ? FBD.groupForBlock(rawId) : null;
    if (collapsed) collapsed.collapsed = false;
    if (pageId && pageId !== FBD.activePageId()) FBD.setActivePage(pageId);
    FBD.setSelection([rawId]);
    FBD.renderAll();
    if (typeof FBD.cancelScheduledFit === 'function') FBD.cancelScheduledFit();

    const rec = FBD.cardEls ? FBD.cardEls.get(rawId) : null;
    const el = rec && rec.el;
    if (el && FBD.viewCenter && FBD.setCamera) {
      const zoom = Number(state.zoom) || 1;
      const center = FBD.viewCenter();
      const x = Number(block.x) || 0;
      const y = Number(block.y) || 0;
      const width = el.offsetWidth || 0;
      const height = el.offsetHeight || 0;
      FBD.setCamera(zoom, center.x - (x + width / 2) * zoom, center.y - (y + height / 2) * zoom);
    }
    const shownId = FBD.passportById ? (
      String((FBD.passportById(block.passport) || {}).id || block.passport || '') +
      (FBD.instanceNumber ? FBD.instanceNumber(block) : '')
    ) : rawId;
    FBD.setStatus(T('spec.selected', { id: shownId }, 'Выбран блок: ' + shownId));
  }

  function bindUi() {
    if (!modal) return;
    if (closeEl) closeEl.addEventListener('click', closeSpecification);
    if (searchEl) {
      searchEl.addEventListener('input', () => { renderRows(); });
      searchEl.addEventListener('keydown', (event) => {
        if (event.key === 'Escape' && searchEl.value) {
          event.preventDefault();
          event.stopPropagation();
          searchEl.value = '';
          renderRows();
        }
      });
    }
    if (pageEl) {
      pageEl.addEventListener('change', () => { pageFilter = pageEl.value; renderRows(); });
    }
    if (resetEl) {
      resetEl.addEventListener('click', () => {
        if (searchEl) searchEl.value = '';
        if (pageEl) pageEl.value = '';
        pageFilter = '';
        renderRows();
        if (searchEl) { try { searchEl.focus(); } catch (_) {} }
      });
    }
    if (headEl) {
      headEl.addEventListener('click', (event) => {
        const button = event.target.closest ? event.target.closest('button[data-sort]') : null;
        if (!button) return;
        const key = button.getAttribute('data-sort');
        if (sortKey === key) sortDir = -sortDir;
        else { sortKey = key; sortDir = 1; }
        renderRows();
      });
    }
    if (bodyEl) {
      bodyEl.addEventListener('click', (event) => {
        const tr = event.target.closest ? event.target.closest('tr[data-spec-row]') : null;
        if (tr) revealRow(tr.getAttribute('data-spec-row'));
      });
      bodyEl.addEventListener('keydown', (event) => {
        if (event.key !== 'Enter' && event.key !== ' ') return;
        const tr = event.target.closest ? event.target.closest('tr[data-spec-row]') : null;
        if (!tr) return;
        event.preventDefault();
        revealRow(tr.getAttribute('data-spec-row'));
      });
    }
    if (exportXlsxEl) exportXlsxEl.addEventListener('click', () => downloadExport('xlsx'));
    if (exportTxtEl) exportTxtEl.addEventListener('click', () => downloadExport('txt'));
    modal.addEventListener('click', (event) => {
      if (event.target === modal) closeSpecification();
    });
    modal.addEventListener('keydown', (event) => {
      if (event.key === 'Escape') {
        event.preventDefault();
        event.stopPropagation();
        closeSpecification();
      } else if (!(searchEl && event.target === searchEl && event.key === 'Escape')) {
        event.stopPropagation();
      }
    });
    document.addEventListener('sia-language', () => {
      if (!isOpen) return;
      refresh();
    });
  }

  // ── TXT: выровненная UTF-8-таблица с переносом длинных ячеек ──────────────
  function charWidth(cp) {
    if (!cp || cp < 32 || (cp >= 0x7f && cp < 0xa0)) return 0;
    if ((cp >= 0x0300 && cp <= 0x036f) || (cp >= 0x200b && cp <= 0x200f) || (cp >= 0xfe00 && cp <= 0xfe0f)) return 0;
    if ((cp >= 0x1100 && cp <= 0x115f) || (cp >= 0x2e80 && cp <= 0xa4cf)
      || (cp >= 0xac00 && cp <= 0xd7a3) || (cp >= 0xf900 && cp <= 0xfaff)
      || (cp >= 0xfe30 && cp <= 0xfe6f) || (cp >= 0xff00 && cp <= 0xff60)
      || (cp >= 0xffe0 && cp <= 0xffe6) || (cp >= 0x1f300 && cp <= 0x1faff)) return 2;
    return 1;
  }

  function displayWidth(text) {
    let width = 0;
    for (const ch of String(text === undefined || text === null ? '' : text)) width += charWidth(ch.codePointAt(0));
    return width;
  }

  function padDisplay(text, width) {
    return String(text || '') + ' '.repeat(Math.max(0, width - displayWidth(text)));
  }

  function splitLongWord(word, width) {
    const parts = [];
    let line = '';
    let lineWidth = 0;
    for (const ch of word) {
      const cw = charWidth(ch.codePointAt(0));
      if (line && lineWidth + cw > width) { parts.push(line); line = ''; lineWidth = 0; }
      line += ch;
      lineWidth += cw;
    }
    if (line) parts.push(line);
    return parts;
  }

  function wrapCell(text, width) {
    const words = String(text === undefined || text === null ? '' : text).replace(/\s+/g, ' ').trim().split(' ').filter(Boolean);
    if (!words.length) return [''];
    const lines = [];
    let line = '';
    let lineWidth = 0;
    function appendWord(word) {
      const ww = displayWidth(word);
      if (line && lineWidth + 1 + ww > width) { lines.push(line); line = ''; lineWidth = 0; }
      if (ww <= width) {
        if (line) { line += ' '; lineWidth++; }
        line += word;
        lineWidth += ww;
        return;
      }
      for (const part of splitLongWord(word, width)) {
        const pw = displayWidth(part);
        if (line && lineWidth + 1 + pw > width) { lines.push(line); line = ''; lineWidth = 0; }
        if (line) { line += ' '; lineWidth++; }
        line += part;
        lineWidth += pw;
        if (lineWidth >= width) { lines.push(line); line = ''; lineWidth = 0; }
      }
    }
    words.forEach(appendWord);
    if (line) lines.push(line);
    return lines.length ? lines : [''];
  }

  function formatDate() {
    try {
      return new Intl.DateTimeFormat(localeTag(), { year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' }).format(new Date());
    } catch (_) { return new Date().toISOString().slice(0, 16).replace('T', ' '); }
  }

  function txtCell(row, key) {
    switch (key) {
      case 'id': return row.id;
      case 'type': return dash(row.type);
      case 'title': return dash(row.title);
      case 'page': return dash(row.pageName);
      case 'pins': return row.exportPins || '—';
      case 'key': return dash(row.key);
      case 'hmi': return dash(row.hmi);
      default: return '';
    }
  }

  function buildTxt(rows) {
    const selected = Array.isArray(rows) ? rows : visibleRows;
    const columns = [
      { key: 'id', max: 30 }, { key: 'type', max: 24 }, { key: 'title', max: 26 },
      { key: 'page', max: 18 }, { key: 'pins', max: 34 }, { key: 'key', max: 18 }, { key: 'hmi', max: 30 }
    ].map((column) => Object.assign(column, { title: T('spec.col.' + column.key, null, column.key) }));
    const widths = columns.map((column) => {
      let width = displayWidth(column.title);
      selected.forEach((row) => { width = Math.max(width, displayWidth(txtCell(row, column.key))); });
      return Math.max(displayWidth(column.title), Math.min(column.max, width));
    });
    const separator = '+' + widths.map((width) => '-'.repeat(width + 2)).join('+') + '+';
    const rowLines = (cells) => {
      const wrapped = cells.map((value, index) => wrapCell(value, widths[index]));
      const height = Math.max.apply(null, wrapped.map((cell) => cell.length));
      const output = [];
      for (let lineIndex = 0; lineIndex < height; lineIndex++) {
        output.push('| ' + wrapped.map((cell, index) => padDisplay(cell[lineIndex] || '', widths[index])).join(' | ') + ' |');
      }
      return output;
    };
    const lines = [];
    lines.push(T('spec.title', null, 'Спецификация блоков схемы'));
    lines.push(T('spec.projectLine', { name: projectLabel() }, 'Проект: ' + projectLabel()));
    lines.push(T('spec.dateLine', { date: formatDate() }, 'Дата: ' + formatDate()));
    lines.push(T('spec.count', { shown: selected.length, total: modelRows.length }, 'Показано: ' + selected.length + ' из ' + modelRows.length));
    lines.push('');
    lines.push(separator);
    lines.push(...rowLines(columns.map((column) => column.title)));
    lines.push(separator);
    selected.forEach((row) => {
      lines.push(...rowLines(columns.map((column) => txtCell(row, column.key))));
      lines.push(separator);
    });
    return lines.join('\r\n') + '\r\n';
  }

  // ── XLSX: нативный OpenXML в стандартном ZIP (без сторонних библиотек) ─────
  const encoder = new TextEncoder();
  const CRC_TABLE = (() => {
    const table = new Uint32Array(256);
    for (let n = 0; n < 256; n++) {
      let value = n;
      for (let k = 0; k < 8; k++) value = (value & 1) ? (0xedb88320 ^ (value >>> 1)) : (value >>> 1);
      table[n] = value >>> 0;
    }
    return table;
  })();

  function crc32(bytes) {
    let crc = 0xffffffff;
    for (let i = 0; i < bytes.length; i++) crc = (crc >>> 8) ^ CRC_TABLE[(crc ^ bytes[i]) & 0xff];
    return (crc ^ 0xffffffff) >>> 0;
  }

  function xmlEscape(value) {
    return String(value === undefined || value === null ? '' : value)
      .replace(/[\u0000-\u0008\u000b\u000c\u000e-\u001f]/g, '')
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&apos;');
  }

  function zipStore(files) {
    const localParts = [];
    const centralParts = [];
    let offset = 0;
    const now = new Date();
    const dosTime = (now.getHours() << 11) | (now.getMinutes() << 5) | (now.getSeconds() >>> 1);
    const dosDate = ((Math.max(1980, now.getFullYear()) - 1980) << 9) | ((now.getMonth() + 1) << 5) | now.getDate();
    for (const file of files) {
      const name = encoder.encode(file.name);
      const data = file.data;
      const crc = crc32(data);
      const local = new Uint8Array(30 + name.length + data.length);
      const lv = new DataView(local.buffer);
      lv.setUint32(0, 0x04034b50, true);
      lv.setUint16(4, 20, true);
      lv.setUint16(6, 0x0800, true);
      lv.setUint16(8, 0, true);
      lv.setUint16(10, dosTime, true);
      lv.setUint16(12, dosDate, true);
      lv.setUint32(14, crc, true);
      lv.setUint32(18, data.length, true);
      lv.setUint32(22, data.length, true);
      lv.setUint16(26, name.length, true);
      lv.setUint16(28, 0, true);
      local.set(name, 30);
      local.set(data, 30 + name.length);
      localParts.push(local);

      const central = new Uint8Array(46 + name.length);
      const cv = new DataView(central.buffer);
      cv.setUint32(0, 0x02014b50, true);
      cv.setUint16(4, 20, true);
      cv.setUint16(6, 20, true);
      cv.setUint16(8, 0x0800, true);
      cv.setUint16(10, 0, true);
      cv.setUint16(12, dosTime, true);
      cv.setUint16(14, dosDate, true);
      cv.setUint32(16, crc, true);
      cv.setUint32(20, data.length, true);
      cv.setUint32(24, data.length, true);
      cv.setUint16(28, name.length, true);
      cv.setUint16(30, 0, true);
      cv.setUint16(32, 0, true);
      cv.setUint16(34, 0, true);
      cv.setUint16(36, 0, true);
      cv.setUint32(38, 0, true);
      cv.setUint32(42, offset, true);
      central.set(name, 46);
      centralParts.push(central);
      offset += local.length;
    }
    const centralSize = centralParts.reduce((sum, part) => sum + part.length, 0);
    const end = new Uint8Array(22);
    const ev = new DataView(end.buffer);
    ev.setUint32(0, 0x06054b50, true);
    ev.setUint16(4, 0, true);
    ev.setUint16(6, 0, true);
    ev.setUint16(8, files.length, true);
    ev.setUint16(10, files.length, true);
    ev.setUint32(12, centralSize, true);
    ev.setUint32(16, offset, true);
    ev.setUint16(20, 0, true);
    const result = new Uint8Array(offset + centralSize + end.length);
    let cursor = 0;
    localParts.concat(centralParts, [end]).forEach((part) => { result.set(part, cursor); cursor += part.length; });
    return result;
  }

  function xlsxCellValue(row, key) {
    switch (key) {
      case 'id': return row.id;
      case 'type': return dash(row.type);
      case 'title': return dash(row.title);
      case 'page': return dash(row.pageName);
      case 'pins': return row.exportPins || '—';
      case 'key': return dash(row.key);
      case 'hmi': return dash(row.hmi);
      default: return '';
    }
  }

  function stylesXml() {
    return '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
      '<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">' +
      '<fonts count="3">' +
        '<font><sz val="11"/><name val="Calibri"/><family val="2"/></font>' +
        '<font><b/><color rgb="FFFFFFFF"/><sz val="11"/><name val="Calibri"/><family val="2"/></font>' +
        '<font><b/><color rgb="FF9B1C1C"/><sz val="11"/><name val="Calibri"/><family val="2"/></font>' +
      '</fonts>' +
      '<fills count="4">' +
        '<fill><patternFill patternType="none"/></fill>' +
        '<fill><patternFill patternType="gray125"/></fill>' +
        '<fill><patternFill patternType="solid"><fgColor rgb="FF1F3A5F"/><bgColor indexed="64"/></patternFill></fill>' +
        '<fill><patternFill patternType="solid"><fgColor rgb="FFFDE2E2"/><bgColor indexed="64"/></patternFill></fill>' +
      '</fills>' +
      '<borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border>' +
        '<border><left style="thin"><color rgb="FFD1D5DB"/></left><right style="thin"><color rgb="FFD1D5DB"/></right>' +
        '<top style="thin"><color rgb="FFD1D5DB"/></top><bottom style="thin"><color rgb="FFD1D5DB"/></bottom><diagonal/></border></borders>' +
      '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>' +
      '<cellXfs count="4">' +
        '<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>' +
        '<xf numFmtId="0" fontId="1" fillId="2" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>' +
        '<xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf>' +
        '<xf numFmtId="0" fontId="2" fillId="3" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf>' +
      '</cellXfs>' +
      '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>' +
      '<dxfs count="0"/><tableStyles count="0" defaultTableStyle="TableStyleMedium2" defaultPivotStyle="PivotStyleLight16"/>' +
      '</styleSheet>';
  }

  function buildXlsx(rows) {
    const selected = Array.isArray(rows) ? rows : visibleRows;
    const columns = COLUMNS.map((key) => ({ key: key, title: T('spec.col.' + key, null, key) }));
    const colLetter = (index) => String.fromCharCode(65 + index);
    const sheetName = T('spec.sheetName', null, 'Спецификация');
    const inlineCell = (ref, value, style) =>
      '<c r="' + ref + '" s="' + style + '" t="inlineStr"><is><t xml:space="preserve">' + xmlEscape(value) + '</t></is></c>';
    const rowXml = (values, styleFor, rowNumber) =>
      '<row r="' + rowNumber + '">' + values.map((value, index) => inlineCell(colLetter(index) + rowNumber, value, styleFor(index))).join('') + '</row>';
    const sheetRows = [rowXml(columns.map((column) => column.title), () => 1, 1)];
    selected.forEach((row, rowIndex) => {
      sheetRows.push(rowXml(columns.map((column) => xlsxCellValue(row, column.key)),
        (columnIndex) => (columnIndex === 4 && row.conflictNumbers.length > 0) ? 3 : 2,
        rowIndex + 2));
    });
    const widths = [28, 24, 26, 18, 34, 20, 30];
    const sheetXml = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
      '<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">' +
      '<dimension ref="A1:G' + (selected.length + 1) + '"/>' +
      '<sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>' +
      '<sheetFormatPr defaultRowHeight="15"/>' +
      '<cols>' + widths.map((width, index) => '<col min="' + (index + 1) + '" max="' + (index + 1) + '" width="' + width + '" customWidth="1"/>').join('') + '</cols>' +
      '<sheetData>' + sheetRows.join('') + '</sheetData>' +
      '<autoFilter ref="A1:G' + (selected.length + 1) + '"/>' +
      '</worksheet>';
    const files = [
      { name: '[Content_Types].xml', text: '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
        '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">' +
        '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>' +
        '<Default Extension="xml" ContentType="application/xml"/>' +
        '<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>' +
        '<Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>' +
        '<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>' },
      { name: '_rels/.rels', text: '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
        '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' +
        '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>' },
      { name: 'xl/workbook.xml', text: '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
        '<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">' +
        '<sheets><sheet name="' + xmlEscape(sheetName) + '" sheetId="1" r:id="rId1"/></sheets></workbook>' },
      { name: 'xl/_rels/workbook.xml.rels', text: '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
        '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' +
        '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>' +
        '<Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>' },
      { name: 'xl/styles.xml', text: stylesXml() },
      { name: 'xl/worksheets/sheet1.xml', text: sheetXml }
    ].map((file) => ({ name: file.name, data: encoder.encode(file.text) }));
    return zipStore(files);
  }

  function safeFilePart(value) {
    return String(value || 'project').replace(/[<>:"/\\|?*\u0000-\u001f]/g, '_').replace(/[. ]+$/g, '') || 'project';
  }

  function exportFileName(extension) {
    const d = new Date();
    const p = (number) => String(number).padStart(2, '0');
    return safeFilePart(projectLabel()) + '_specification_' +
      d.getFullYear() + p(d.getMonth() + 1) + p(d.getDate()) + '-' + p(d.getHours()) + p(d.getMinutes()) +
      '.' + extension;
  }

  function downloadBytes(name, bytes, mime) {
    const blob = bytes instanceof Blob ? bytes : new Blob([bytes], { type: mime });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = name;
    anchor.style.display = 'none';
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
    setTimeout(() => { try { URL.revokeObjectURL(url); } catch (_) {} }, 2000);
  }

  function downloadExport(format) {
    try {
      const name = exportFileName(format);
      if (format === 'xlsx') {
        downloadBytes(name, buildXlsx(visibleRows), 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');
      } else {
        downloadBytes(name, new Blob([buildTxt(visibleRows)], { type: 'text/plain;charset=utf-8' }), 'text/plain;charset=utf-8');
      }
      if (statusEl) statusEl.textContent = T('spec.exported', { name: name }, 'Файл сформирован: ' + name);
    } catch (error) {
      if (statusEl) statusEl.textContent = T('spec.exportFailed', { error: String(error && error.message || error) }, 'Не удалось сформировать файл: ' + (error && error.message || error));
    }
  }

  bindUi();
  Object.assign(FBD, {
    openSpecification: openSpecification,
    closeSpecification: closeSpecification,
    refreshSpecification: refresh
  });
  FBD.specification = {
    open: openSpecification,
    close: closeSpecification,
    refresh: refresh,
    isEmpty: function () { return !isOpen; },
    buildRows: buildRows,
    visibleRows: function () { return visibleRows.slice(); },
    buildXlsx: buildXlsx,
    buildTxt: buildTxt,
    exportFileName: exportFileName
  };
})(window.FBD = window.FBD || {});
