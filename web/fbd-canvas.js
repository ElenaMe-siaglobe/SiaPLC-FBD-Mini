/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Холст: рендер блоков и проводов, перетаскивание, масштаб, панорама. */
(function (FBD) {
  'use strict';

  // Общие данные из предыдущих модулей.
  const canvas = FBD.el.canvas;
  const canvasWrap = FBD.el.canvasWrap;
  const blocksEl = FBD.el.blocksEl;
  const wiresSvg = FBD.el.wiresSvg;
  const overlapZonesEl = document.getElementById('overlapZones');
  const emptyHint = FBD.el.emptyHint;
  const state = FBD.state;
  const ROUTE = FBD.ROUTE;
  const WIRE_STROKE_WIDTH = 2.4;
  // Невидимая зона захвата провода на экране: допуск в px с каждой стороны.
  let wireHitTolerance = 5;
  let wireHoverIndex = -1;
  let fitExtraZoomPercent = 0;

  // ── карточки блоков ────────────────────────────────────────────────────
  // Карточка строится строкой, но ставится на холст по ключу (id блока):
  // у каждого блока свой элемент, а меняется только его содержимое.
  const cardEls = new Map();

  // Свёрнутые узлы: один макроблок вместо группы карточек. Внутренние блоки
  // остаются в схеме и в DOM — их только прячем, поэтому развернуть узел можно
  // без потери позиций и проводов.
  const groupEls = new Map();

  // Развёрнутый узел показываем пунктирной рамкой с кнопкой «свернуть».
  const frameEls = new Map();


  function blockKind(block) {
    if (block.passport === 'ui.note') return 'note';
    if (block.passport === 'ui.mcu_esp32s3') return 'mcu';
    if (block.passport.startsWith('ui.')) return 'visual';
    return 'plain';
  }


  // Заметка: шапка с кнопками «скрыть текст» / «свернуть» и сам текст.
  function noteCard(block, selected) {
    const textHidden = block.params.textHidden === true;
    const collapsed = block.params.collapsed === true;
    const className = 'fbd-block fbd-note' +
      (selected ? ' selected' : '') +
      (textHidden ? ' text-hidden' : '') +
      (collapsed ? ' collapsed' : '');
    const title = block.params.title || 'Заметка';
    // Кегль текста заметки — из свойств блока. Старые заметки без настройки
    // читаются как раньше, обычным размером.
    const fontPx = Math.max(9, Math.min(48, Number(block.params.fontSize) || 13));
    const html = '<div class="fbd-head">' +
      '<span class="ic" title="' + FBD.html(title) + '">📝</span>' +
      '<span class="nm" title="' + FBD.html(title) + '">' + FBD.html(title) + '</span>' +
      '<span class="pid">' + FBD.html(block.id) + '</span>' +
      '<button class="note-view" type="button" data-note-action="text" aria-pressed="' + String(textHidden) + '" title="' + (textHidden ? 'Показать текст заметки' : 'Скрыть текст заметки') + '" aria-label="' + (textHidden ? 'Показать текст заметки' : 'Скрыть текст заметки') + '">' +
        '<span class="glyph' + (textHidden ? '' : ' down') + '">' + (textHidden ? '□' : '◧') + '</span>' +
      '</button>' +
      '<button class="note-collapse" type="button" data-note-action="collapse" aria-pressed="' + String(collapsed) + '" title="' + (collapsed ? 'Развернуть всю заметку' : 'Свернуть всю заметку') + '" aria-label="' + (collapsed ? 'Развернуть всю заметку' : 'Свернуть всю заметку') + '">' +
        '<span class="glyph' + (collapsed ? '' : ' up') + '">' + (collapsed ? '▀' : '◧') + '</span>' +
      '</button>' +
      '</div>' +
      '<div class="fbd-note-text" style="font-size:' + fontPx + 'px">' + FBD.html(block.params.text || '') + '</div>';
    return { className: className, html: html };
  }


  function mcuCard(block, selected) {
    const passport = FBD.passportById(block.passport) || { name: block.passport, icon: '◈' };
    const ins = FBD.portsOf(block, 'inputs');
    const outs = FBD.portsOf(block, 'outputs');
    const dot = (port, dir) => {
      const connected = dir === 'in'
        ? !!FBD.wireToInput(block.id, port.id)
        : state.scheme.wires.some((w) => w.from === block.id + '.' + port.id);
      return '<span class="fbd-port t-' + FBD.html(port.type || 'any') + (connected ? ' connected' : '') + '" ' +
        'data-block="' + FBD.html(block.id) + '" data-port="' + FBD.html(port.id) + '" data-dir="' + dir + '" data-type="' + FBD.html(port.type || 'any') + '"></span>';
    };
    const row = (port, dir) => '<div class="mcu-port-row ' + dir + '">' +
      (dir === 'in' ? dot(port, dir) : '') +
      '<span>' + FBD.html(port.id) + '</span>' +
      (dir === 'out' ? dot(port, dir) : '') + '</div>';
    const className = 'fbd-block fbd-visual fbd-mcu' + (selected ? ' selected' : '');
    const html = '<div class="fbd-head"><span class="ic">' + FBD.html(passport.icon || '🧠') + '</span>' +
      '<span class="nm" title="' + FBD.html(passport.name || block.passport) + '">' + FBD.html(passport.name || block.passport) + '</span>' +
      '<span class="pid">' + FBD.html(block.id) + '</span>' +
      '</div>' +
      '<div class="mcu-body"><div class="mcu-left">' + ins.map((p) => row(p, 'in')).join('') + '</div>' +
        '<div class="mcu-core">' + FBD.visualGlyph(block.passport) + '</div>' +
        '<div class="mcu-right">' + outs.map((p) => row(p, 'out')).join('') + '</div></div>' +
      '<div class="visual-label">' + FBD.html(block.params.label || '') + '</div>' +
      '<div class="visual-note">' + FBD.html(block.params.note || '') + '</div>';
    return { className: className, html: html };
  }


  function visualCard(block, selected) {
    const passport = FBD.passportById(block.passport) || { name: block.passport, icon: '◈' };
    const channels = FBD.visualChannels(block);
    const inPorts = FBD.portsOf(block, 'inputs');
    const outPorts = FBD.portsOf(block, 'outputs');
    const dot = (port, dir) => {
      const connected = dir === 'in'
        ? !!FBD.wireToInput(block.id, port.id)
        : state.scheme.wires.some((w) => w.from === block.id + '.' + port.id);
      return '<span class="fbd-port t-' + FBD.html(port.type || 'any') + (connected ? ' connected' : '') + '" ' +
        'data-block="' + FBD.html(block.id) + '" data-port="' + FBD.html(port.id) + '" data-dir="' + dir + '" data-type="' + FBD.html(port.type || 'any') + '"></span>';
    };
    const label = block.params.label || '';
    const displayLabel = channels > 1
      ? label.replace(/\b([A-Za-zА-Яа-я]+)(\d+)\b/, (m, prefix, start) => {
          const first = Number(start);
          return prefix + first + '–' + prefix + (first + channels - 1);
        }) + ' · ' + channels + ' каналов'
      : label;
    const count = channels > 1 ? '<span class="visual-count">' + channels + '×</span>' : '';
    const flow = channels > 1
      ? '<div class="visual-art visual-art-small">' + FBD.visualGlyph(block.passport) + '</div>' +
        '<div class="visual-comb"><div class="visual-comb-head"><span>in</span><span>каналы</span><span>out</span></div>' +
        inPorts.map((port, index) => {
          const tail = outPorts[index];
          return '<div class="visual-comb-row">' +
            '<div class="visual-comb-side in">' + dot(port, 'in') + '<span>' + FBD.html(port.id) + '</span></div>' +
            '<span class="visual-comb-ch">CH' + (index + 1) + '</span>' +
            '<div class="visual-comb-side out"><span>' + FBD.html(tail ? tail.id : 'out') + '</span>' + (tail ? dot(tail, 'out') : '') + '</div>' +
          '</div>';
        }).join('') + '</div>'
      : '<div class="visual-flow">' +
          '<div class="visual-port">' + (inPorts[0] ? FBD.portRow(block, inPorts[0], 'in', !!FBD.wireToInput(block.id, inPorts[0].id)) : '') + '</div>' +
          '<div class="visual-art">' + FBD.visualGlyph(block.passport) + '</div>' +
          '<div class="visual-port">' + (outPorts[0] ? FBD.portRow(block, outPorts[0], 'out', state.scheme.wires.some((w) => w.from === block.id + '.' + outPorts[0].id)) : '') + '</div>' +
        '</div>';
    const className = 'fbd-block fbd-visual' + (selected ? ' selected' : '');
    const html = '<div class="fbd-head">' +
      '<span class="ic">' + FBD.html(passport.icon || '◈') + '</span>' +
      '<span class="nm" title="' + FBD.html(passport.name || block.passport) + '">' + FBD.html(passport.name || block.passport) + '</span>' +
      count +
      '<span class="pid">' + FBD.html(block.id) + '</span>' +
      '</div>' +
      flow +
      '<div class="visual-label">' + FBD.html(displayLabel) + '</div>' +
      '<div class="visual-note">' + FBD.html(block.params.note || '') + '</div>' +
      (FBD.linkBadge && FBD.linkBadge(block) ? '<div class="fbd-foot">' + FBD.linkBadge(block) + '</div>' : '');
    return { className: className, html: html };
  }


  /**
   * Пользовательское имя, достойное главного заголовка: непустое и отличное
   * от имени типа паспорта (сравнение без учёта регистра и лишних пробелов).
   * Пустая строка — показываем крупным тип, как раньше.
   */
  function instancePriorityTitle(block, passport) {
    const own = String(block && block.params ? block.params.title || '' : '').trim();
    if (!own) return '';
    const type = String((passport && passport.name) || (block && block.passport) || '').trim();
    const norm = (value) => String(value || '').replace(/\s+/g, ' ').trim().toLocaleLowerCase();
    return norm(own) === norm(type) ? '' : own;
  }


  function plainCard(block, selected, conflicts) {
    const passport = FBD.passportById(block.passport) || { name: block.passport, icon: '◈' };
    const inputs = FBD.portsOf(block, 'inputs');
    const outputs = FBD.portsOf(block, 'outputs');
    const inRows = inputs.map((p) => FBD.portRow(block, p, 'in', !!FBD.wireToInput(block.id, p.id))).join('');
    const outRows = outputs.map((p) => FBD.portRow(block, p, 'out',
      state.scheme.wires.some((w) => w.from === block.id + '.' + p.id))).join('');
    const conflict = conflicts.has(block.id);
    const warn = FBD.needsName ? FBD.needsName(block) : false;
    // Шапка: при своём имени оно — крупный контрастный заголовок, тип ниже
    // спокойным подзаголовком, полный id[N] справа. Без своего имени крупным
    // остаётся локализованный тип паспорта, как раньше.
    const ownTitle = instancePriorityTitle(block, passport);
    const typeName = String(passport.name || block.passport || 'Блок');
    const passportId = String(passport.id || block.passport || '');
    const instanceLabel = passportId + instanceNumber(block);
    // Сводка настроек внизу карточки: её состав задан паспортом (поле card).
    const summary = FBD.cardSummary ? FBD.cardSummary(block) : [];
    const binding = FBD.hardwareBinding ? FBD.hardwareBinding(block) : '';
    const bindingParts = binding && FBD.hardwareBindingTokens ? FBD.hardwareBindingTokens(block) : [];
    const bindingHtml = binding
      ? '<span class="fbd-binding" title="' + FBD.html(binding) + '">' + bindingParts.map((part, index) =>
          '<span class="fbd-bind-token">' + FBD.html(part) + (index < bindingParts.length - 1 ? ' · ' : '') + '</span>').join('') + '</span>'
      : '';
    const summaryHtml = (summary.length || binding)
      ? '<div class="fbd-card">' + summary.map((line) =>
          '<span title="' + FBD.html(line) + '">' + FBD.html(line) + '</span>').join('') +
          bindingHtml +
        '</div>'
      : '';
    const className = 'fbd-block' + (selected ? ' selected' : '') + (conflict ? ' pin-conflict' : '') +
      (warn ? ' needs-name' : '') + (ownTitle ? ' has-instance-title' : '');
    const nameBadge = warn
      ? '<span class="name-need" title="' + FBD.html('У блока нет своего названия. Откройте свойства и напишите, что он делает, — например «Веб-часы».') + '">назовите блок</span>'
      : '';
    const footBadges = (FBD.linkBadge ? FBD.linkBadge(block) : '') + nameBadge;
    const iconHtml = '<span class="ic">' + FBD.html(passport.icon || '◈') + '</span>';
    const idHtml = '<span class="pid" title="Полный ID экземпляра: паспорт и порядковый номер">' + FBD.html(instanceLabel) + '</span>';
    const headerHtml = ownTitle
      ? '<div class="fbd-head fbd-head-typed fbd-has-instance-title">' + iconHtml +
          '<div class="fbd-head-copy">' +
            '<span class="fbd-instance-name" title="' + FBD.html(ownTitle) + '">' + FBD.html(ownTitle) + '</span>' +
            '<div class="fbd-type-row">' +
              '<span class="fbd-type-subtitle" title="' + FBD.html(typeName) + '">' + FBD.html(typeName) + '</span>' +
              idHtml +
            '</div>' +
          '</div>' +
        '</div>'
      : '<div class="fbd-head fbd-head-typed">' + iconHtml +
          '<div class="fbd-head-copy">' +
            '<div class="fbd-type-row">' +
              '<span class="nm fbd-type-name" title="' + FBD.html(typeName + (instanceLabel ? ' · ' + instanceLabel : '')) + '">' + FBD.html(typeName) + '</span>' +
            '</div>' +
          '</div>' +
          idHtml +
        '</div>';
    const html = headerHtml +
      '<div class="fbd-body">' +
        '<div class="port-col in">' + inRows + '</div>' +
        '<div class="port-col out">' + outRows + '</div>' +
      '</div>' +
      summaryHtml +
      (footBadges ? '<div class="fbd-foot">' + footBadges + '</div>' : '');
    return { className: className, html: html };
  }


  // Компактный вид «чип»: заголовок ТИП[номер], входы слева, выходы справа.
  // Круги остаются теми же элементами .fbd-port с data-block/data-port —
  // провода находят их по ним и пересчитываются после переключения вида.
  function shortTitle(passport) {
    if (passport && passport.short) return String(passport.short);
    const tail = String(passport && passport.id || '').split('.').pop() || '';
    return tail.toUpperCase().slice(0, 12) || 'БЛОК';
  }

  function instanceNumber(block) {
    const id = String(block && block.id || '');
    const match = id.match(/(\d+)$/);
    if (match) return '[' + match[1] + ']';
    // Старые и именованные экземпляры (andHeat, webStart) не имеют цифр в id.
    // Даём им детерминированный порядковый номер внутри того же паспорта:
    // сначала учитываем уже занятые числовые суффиксы, затем порядок в схеме.
    const passportId = String(block && block.passport || '');
    const siblings = (state.scheme.blocks || []).filter((item) => item && String(item.passport || '') === passportId);
    const used = new Set();
    for (const item of siblings) {
      const m = String(item.id || '').match(/(\d+)$/);
      if (m) used.add(Number(m[1]));
    }
    let ordinal = 1;
    for (const item of siblings) {
      if (/(\d+)$/.test(String(item.id || ''))) continue;
      while (used.has(ordinal)) ordinal++;
      if (item.id === id) return '[' + ordinal + ']';
      used.add(ordinal);
      ordinal++;
    }
    return '';
  }

  function portLabel(id) {
    const key = String(id || '');
    const labels = {
      q: 'Q', out: 'Q', output: 'Q', in: 'In', in1: 'I1', in2: 'I2',
      set: 'S', reset: 'R', set1: 'S1', reset1: 'R1',
      cu: 'C+', cd: 'C−', cv: 'CV', qu: 'QU', qd: 'QD',
      pt: 'PT', et: 'ET', a: 'A', b: 'B', sel: 'SEL', cond: 'C', load: 'LD',
      enable: 'EN', pulse: 'P', temperature: 'T', target: 'SP', heat: 'Q',
      hz: 'Hz', rpm: 'RPM', periodMs: 'ms', top: 'Top', v16: 'v16'
    };
    if (labels[key]) return labels[key];
    return key.length > 7 ? key.slice(0, 7) : key;
  }


  // ── свёрнутый узел: внешние контакты и карточка ────────────────────────
  // Контакты макроблока считаются по проводам, которые пересекают его границу.
  // Внутренние провода не рисуются: они остаются в схеме и вернутся при развороте.
  function splitEndpoint(value) {
    const text = String(value || '');
    const index = text.lastIndexOf('.');
    if (index <= 0) return ['', ''];
    return [text.slice(0, index), text.slice(index + 1)];
  }


  function groupPins(group) {
    const members = new Set(group.blocks);
    const inputs = new Map();
    const outputs = new Map();
    for (const wire of state.scheme.wires) {
      const [fromBlock, fromPort] = splitEndpoint(wire.from);
      const [toBlock, toPort] = splitEndpoint(wire.to);
      if (!fromBlock || !toBlock) continue;
      if (members.has(fromBlock) && !members.has(toBlock)) {
        const key = 'out:' + fromBlock + '.' + fromPort;
        if (!outputs.has(key)) outputs.set(key, { key, blockId: fromBlock, portId: fromPort, dir: 'out' });
      }
      if (members.has(toBlock) && !members.has(fromBlock)) {
        const key = 'in:' + toBlock + '.' + toPort;
        if (!inputs.has(key)) inputs.set(key, { key, blockId: toBlock, portId: toPort, dir: 'in' });
      }
    }

    const order = new Map(group.blocks.map((id, index) => [id, index]));
    const portOrder = (pin) => {
      const block = FBD.blockById(pin.blockId);
      const list = block ? FBD.portsOf(block, pin.dir === 'in' ? 'inputs' : 'outputs') : [];
      const index = list.findIndex((port) => port.id === pin.portId);
      return index < 0 ? 99 : index;
    };
    const sort = (a, b) =>
      (order.get(a.blockId) - order.get(b.blockId)) || (portOrder(a) - portOrder(b));
    return {
      inputs: [...inputs.values()].sort(sort),
      outputs: [...outputs.values()].sort(sort)
    };
  }


  function groupPinType(pin) {
    const block = FBD.blockById(pin.blockId);
    if (!block) return 'any';
    const list = FBD.portsOf(block, pin.dir === 'in' ? 'inputs' : 'outputs');
    return (list.find((port) => port.id === pin.portId) || {}).type || 'any';
  }


  function groupPinLabel(pin) {
    const block = FBD.blockById(pin.blockId);
    const passport = block ? FBD.passportById(block.passport) : null;
    return shortTitle(passport || { id: pin.blockId }) + '·' + portLabel(pin.portId);
  }


  function groupMembersLabel(group) {
    return group.blocks
      .map((id) => {
        const block = FBD.blockById(id);
        const passport = block ? FBD.passportById(block.passport) : null;
        return passport ? shortTitle(passport) + instanceNumber(block) : id;
      })
      .join(' · ');
  }


  function groupCard(group, selected) {
    const pins = groupPins(group);
    const row = (pin) => {
      const type = FBD.html(groupPinType(pin));
      const dot = '<span class="fbd-port t-' + type + ' connected" ' +
        'data-block="' + FBD.html(group.id) + '" data-port="' + FBD.html(pin.key) + '" ' +
        'data-dir="' + pin.dir + '" data-type="' + type + '"></span>';
      return '<div class="group-port ' + pin.dir + '">' +
        (pin.dir === 'in' ? dot : '') +
        '<span class="group-pin" title="' + FBD.html(groupPinLabel(pin)) + '">' + FBD.html(groupPinLabel(pin)) + '</span>' +
        (pin.dir === 'out' ? dot : '') + '</div>';
    };
    const column = (list, dir) => '<div class="group-col ' + dir + '">' +
      (list.length ? list.map(row).join('') : '<span class="group-empty">нет связей</span>') +
      '</div>';
    const title = group.title || 'Узел';
    const members = groupMembersLabel(group);
    const className = 'fbd-block fbd-group' + (selected ? ' selected' : '');
    const html = '<div class="fbd-head fbd-group-head">' +
      '<span class="ic">▣</span>' +
      '<span class="nm" title="' + FBD.html(title) + '">' + FBD.html(title) + '</span>' +
      '<span class="pid">' + group.blocks.length + ' бл.</span>' +
      '</div>' +
      '<div class="fbd-group-members" title="' + FBD.html(members) + '">' + FBD.html(members) + '</div>' +
      '<div class="fbd-group-ports">' +
        column(pins.inputs, 'in') +
        column(pins.outputs, 'out') +
      '</div>' +
      '<div class="fbd-group-foot">свёрнуто · схема внутри сохранена</div>';
    return { className: className, html: html };
  }


  function groupFrameRect(group) {
    const ids = new Set(group.blocks);
    const rects = FBD.blockRects().filter((rect) => ids.has(rect.id));
    if (!rects.length) return null;
    const left = Math.min(...rects.map((rect) => rect.x));
    const top = Math.min(...rects.map((rect) => rect.y));
    const right = Math.max(...rects.map((rect) => rect.x + rect.w));
    const bottom = Math.max(...rects.map((rect) => rect.y + rect.h));
    return { x: left, y: top, w: right - left, h: bottom - top };
  }


  // Рамка развёрнутого узла должна ехать за участниками и при обычном перетаскивании.
  function refreshGroupFrames() {
    for (const group of state.scheme.groups || []) {
      if (group.collapsed !== false) continue;
      const frame = frameEls.get(group.id);
      const rect = groupFrameRect(group);
      if (!frame || !rect) continue;
      frame.el.style.left = (rect.x - 14) + 'px';
      frame.el.style.top = (rect.y - 42) + 'px';
      frame.el.style.width = (rect.w + 28) + 'px';
      frame.el.style.height = (rect.h + 56) + 'px';
    }
  }


  function renderGroups() {
    const aliveGroups = new Set();
    const aliveFrames = new Set();
    const selectedGroup = state.selected && state.selected.kind === 'group' ? state.selected.id : '';

    for (const group of state.scheme.groups || []) {
      if (group.collapsed !== false) {
        aliveGroups.add(group.id);
        const staleFrame = frameEls.get(group.id);
        if (staleFrame) {
          staleFrame.el.remove();
          frameEls.delete(group.id);
        }
        let rec = groupEls.get(group.id);
        if (!rec) {
          const el = document.createElement('div');
          blocksEl.appendChild(el);
          rec = { el: el, html: '', className: '' };
          groupEls.set(group.id, rec);
        }
        const card = groupCard(group, selectedGroup === group.id);
        if (rec.html !== card.html) {
          rec.el.innerHTML = card.html;
          rec.html = card.html;
        }
        if (rec.className !== card.className) {
          rec.el.className = card.className;
          rec.className = card.className;
        }
        rec.el.setAttribute('data-id', group.id);
        rec.el.style.left = Number(group.x || 0) + 'px';
        rec.el.style.top = Number(group.y || 0) + 'px';
        rec.el.style.zIndex = '60';
        rec.el.style.display = group.blocks.some((id) => {
          const member = FBD.blockById(id);
          return member && typeof FBD.pageIdOfBlock === 'function' && FBD.pageIdOfBlock(member) === FBD.activePageId();
        }) ? '' : 'none';
      } else {
        const staleCard = groupEls.get(group.id);
        if (staleCard) {
          staleCard.el.remove();
          groupEls.delete(group.id);
        }
        const rect = groupFrameRect(group);
        if (!rect) continue;
        aliveFrames.add(group.id);
        let frame = frameEls.get(group.id);
        if (!frame) {
          const el = document.createElement('div');
          el.className = 'fbd-group-frame';
          blocksEl.appendChild(el);
          frame = { el: el };
          frameEls.set(group.id, frame);
        }
        frame.el.setAttribute('data-group', group.id);
        frame.el.style.left = (rect.x - 14) + 'px';
        frame.el.style.top = (rect.y - 42) + 'px';
        frame.el.style.width = (rect.w + 28) + 'px';
        frame.el.style.height = (rect.h + 56) + 'px';
        frame.el.style.display = '';
        frame.el.innerHTML = '<button type="button" class="group-frame-btn" data-group-action="collapse" ' +
          'data-group="' + FBD.html(group.id) + '" title="Свернуть участников обратно в один блок">' +
          '▣ ' + FBD.html(group.title || 'Узел') + ' · свернуть</button>';
      }
    }

    for (const [id, rec] of [...groupEls]) {
      if (aliveGroups.has(id)) continue;
      rec.el.remove();
      groupEls.delete(id);
    }
    for (const [id, frame] of [...frameEls]) {
      if (aliveFrames.has(id)) continue;
      frame.el.remove();
      frameEls.delete(id);
    }
  }


  function suggestGroupTitle(ids) {
    const passports = ids.map((id) => {
      const block = FBD.blockById(id);
      return block ? block.passport : '';
    });
    if (passports.some((id) => id === 'logic.pid') && passports.some((id) => id.startsWith('sensor.'))) {
      return 'Контур регулирования';
    }
    if (passports.some((id) => id === 'logic.program')) return 'Рецепт';
    if (passports.some((id) => id === 'logic.modbus_slave')) return 'Узел связи';
    return 'Узел ' + ((state.scheme.groups || []).length + 1);
  }


  function groupSelection() {
    const ids = state.selection.filter((id) => FBD.blockById(id));
    if (ids.length < 2) {
      FBD.toast('Выберите рамкой хотя бы два блока', 'err');
      return;
    }
    if (ids.some((id) => FBD.groupOfBlock(id))) {
      FBD.toast('Эти блоки уже входят в узел — сначала разверните его', 'err');
      return;
    }
    const group = {
      id: FBD.newGroupId(),
      title: suggestGroupTitle(ids),
      blocks: ids.slice(),
      x: Math.min(...ids.map((id) => Number(FBD.blockById(id).x) || 0)),
      y: Math.min(...ids.map((id) => Number(FBD.blockById(id).y) || 0)),
      collapsed: true
    };
    state.scheme.groups = state.scheme.groups || [];
    state.scheme.groups.push(group);
    FBD.setSelection([group.id]);
    renderAll();
    FBD.toast('Свёрнуто в блок: ' + group.title, 'ok');
  }


  function selectGroup(id) {
    const group = FBD.groupById(id);
    if (!group) return;
    FBD.setSelection([group.id]);
    renderAll();
  }


  function collapseGroup(id) {
    const group = FBD.groupById(id);
    if (!group) return;
    const blocks = group.blocks.map((blockId) => FBD.blockById(blockId)).filter(Boolean);
    if (blocks.length) {
      group.x = Math.min(...blocks.map((block) => Number(block.x) || 0));
      group.y = Math.min(...blocks.map((block) => Number(block.y) || 0));
    }
    group.collapsed = true;
    FBD.setSelection([group.id]);
    renderAll();
  }


  function expandGroup(id) {
    const group = FBD.groupById(id);
    if (!group) return;
    group.collapsed = false;
    FBD.setSelection([group.id]);
    renderAll();
  }


  function ungroupGroup(id) {
    state.scheme.groups = (state.scheme.groups || []).filter((group) => group.id !== id);
    FBD.clearSelection();
    renderAll();
    FBD.toast('Узел разгруппирован: блоки и провода на месте', 'ok');
  }

  function chipWidth(passport, title, inputs, outputs, meta) {
    const custom = Number(passport && passport.compactWidth);
    if (custom > 0) return Math.round(custom);
    const titleWidth = meta
      ? Math.ceil(proportionalTextWidth(title, 13, 800)) + 22
      : String(title).length * 7.2 + 24;
    // Тело чипа — та же двухколоночная сетка, что и у обычной карточки:
    // слева/справа по 9 px padding, круг 12 px и gap 6 px. Скрытый .ptype
    // больше не освобождает место, поэтому ширину задаём по самому длинному
    // видимому имени пина, чтобы подписи не превращались в «i…».
    const labels = (inputs || []).concat(outputs || []).map((p) => String(p.label || p.id || ''));
    const longest = labels.reduce((max, label) => Math.max(max, monoTextWidth(label, 11)), 0);
    const portsWidth = longest * 2 + 78;
    const metaWidth = meta
      ? Math.ceil(proportionalTextWidth(meta.subtitle, 9.5, 600) + 8 + monoTextWidth(meta.idLabel, 9)) + 22
      : 0;
    const limit = meta ? 320 : 240;
    return Math.max(108, Math.min(limit, Math.ceil(Math.max(titleWidth, metaWidth, portsWidth))));
  }

  // Ширина обычной карточки по фактическому содержимому колонок портов.
  // По умолчанию карточка остаётся 250 px: старые схемы не должны разъезжаться
  // из-за пересчёта ширины. Паспорт с длинными именами включает "autoWidth": true
  // и получает ширину под самые длинные строки. Для остальных длинный label
  // аккуратно подрезается многоточием (полное имя — в title), а тип показывается
  // коротко: integer → int.
  let measureContext = null;
  const measureCache = new Map();
  function monoTextWidth(text, size) {
    const family = getComputedStyle(document.documentElement).getPropertyValue('--mono').trim() || 'monospace';
    const key = size + '|' + family + '|' + text;
    if (measureCache.has(key)) return measureCache.get(key);
    let width = String(text).length * size * 0.62;
    try {
      if (!measureContext) measureContext = document.createElement('canvas').getContext('2d');
      if (measureContext) {
        measureContext.font = size + 'px ' + family;
        width = measureContext.measureText(String(text)).width;
      }
    } catch (_) { /* без canvas остаётся запас по длине строки */ }
    measureCache.set(key, width);
    return width;
  }

  function proportionalTextWidth(text, size, weight) {
    const family = getComputedStyle(document.documentElement).getPropertyValue('--font').trim() || 'Segoe UI, sans-serif';
    const key = 'ui|' + weight + '|' + size + '|' + family + '|' + text;
    if (measureCache.has(key)) return measureCache.get(key);
    let width = String(text).length * size * 0.58;
    try {
      if (!measureContext) measureContext = document.createElement('canvas').getContext('2d');
      if (measureContext) {
        measureContext.font = weight + ' ' + size + 'px ' + family;
        width = measureContext.measureText(String(text)).width;
      }
    } catch (_) { /* без canvas остаётся запас по длине строки */ }
    measureCache.set(key, width);
    return width;
  }

  function plainWidth(inputs, outputs) {
    const listWidth = (list) => list.reduce((max, p) => {
      const label = String(p.label || p.id);
      const type = String(p.type || 'any');
      const typeLabel = typeof FBD.portTypeLabel === 'function'
        ? FBD.portTypeLabel(type)
        : (type === 'integer' ? 'int' : type);
      // padding 9+9, точка 12, два промежутка по 6, имя 11 px, тип 9 px.
      const row = 42 + monoTextWidth(label, 11) + monoTextWidth(typeLabel, 9);
      return Math.max(max, row);
    }, 0);
    const column = Math.max(listWidth(inputs), listWidth(outputs));
    // Две равные колонки, зазор 4, две рамки и небольшой запас на отрисовку шрифта.
    return Math.min(560, Math.ceil(Math.max(250, column * 2 + 16)));
  }

  // Своё имя в обычной карточке — главный заголовок, но и тип под ним
  // должен читаться целиком. После первой раскладки измеряем реальную нехватку
  // места у заголовка/подзаголовка и расширяем только эту карточку, не более 560 px.
  // Карточки без своего имени и чипы этот запас не получают.
  function fitPlainTitleHeader(rec) {
    const el = rec && rec.el;
    if (!el || !el.offsetWidth) return;
    const title = el.querySelector('.fbd-instance-name');
    if (!title) return;
    const parts = [title, el.querySelector('.fbd-type-subtitle'), el.querySelector('.pid')].filter(Boolean);
    const deficit = parts.reduce((max, node) =>
      Math.max(max, Math.max(0, node.scrollWidth - node.clientWidth)), 0);
    if (deficit <= 0) return;
    const width = Math.min(560, el.offsetWidth + deficit + 2);
    el.style.setProperty('--block-w', width + 'px');
  }


  function chipCard(block, selected) {
    const passport = FBD.passportById(block.passport) || { id: block.passport, name: block.passport };
    const inputs = FBD.portsOf(block, 'inputs');
    const outputs = FBD.portsOf(block, 'outputs');
    // Без своего имени компактный заголовок хранит ТИП[номер], как раньше.
    // Со своим именем оно становится главным, тип — подзаголовком, id[N] справа.
    const ownTitle = instancePriorityTitle(block, passport);
    const title = shortTitle(passport) + instanceNumber(block);
    const typeName = String(passport.name || block.passport || 'Блок');
    const instanceLabel = String(passport.id || block.passport || '') + instanceNumber(block);
    const warn = FBD.needsName ? FBD.needsName(block) : false;
    // Тело «Чипа» — те же port-row / port-col / fbd-body, что и у обычной карточки.
    // Скрывается только .ptype (текст типа); шаг строк, кружки, отступы и координаты
    // пинов остаются общими, поэтому провода не сдвигаются при смене вида.
    const inRows = inputs.map((p) => FBD.portRow(block, p, 'in', !!FBD.wireToInput(block.id, p.id))).join('');
    const outRows = outputs.map((p) => FBD.portRow(block, p, 'out',
      state.scheme.wires.some((w) => w.from === block.id + '.' + p.id))).join('');
    const className = 'fbd-block fbd-chip' + (selected ? ' selected' : '') + (warn ? ' needs-name' : '') +
      (ownTitle ? ' has-instance-title' : '');
    const headerHtml = ownTitle
      ? '<div class="fbd-head fbd-chip-head fbd-has-instance-title">' +
          '<div class="fbd-head-copy fbd-chip-copy">' +
            '<span class="fbd-instance-name" title="' + FBD.html(ownTitle) + '">' + FBD.html(ownTitle) + '</span>' +
            '<div class="fbd-type-row">' +
              '<span class="fbd-type-subtitle" title="' + FBD.html(typeName) + '">' + FBD.html(typeName) + '</span>' +
              '<span class="pid" title="Полный ID экземпляра: паспорт и порядковый номер">' + FBD.html(instanceLabel) + '</span>' +
            '</div>' +
          '</div>' +
        '</div>'
      : '<div class="fbd-head fbd-chip-head">' +
          '<span class="chip-title" title="' + FBD.html(warn ? 'Без названия — напишите, что делает блок' : (passport.name || block.passport)) + '">' + FBD.html(title) + '</span>' +
        '</div>';
    const html = headerHtml +
      '<div class="fbd-body fbd-chip-body">' +
        '<div class="port-col in">' + inRows + '</div>' +
        '<div class="port-col out">' + outRows + '</div>' +
      '</div>';
    return { className: className, html: html };
  }


  function buildCard(block, kind, conflicts) {
    const selected = FBD.isBlockSelected(block.id);
    if (kind === 'note') return noteCard(block, selected);
    if (kind === 'plain') {
      const passport = FBD.passportById(block.passport);
      if (block.view !== 'text' && passport) return chipCard(block, selected);
    }
    if (kind === 'mcu') return mcuCard(block, selected);
    if (kind === 'visual') return visualCard(block, selected);
    return plainCard(block, selected, conflicts);
  }


  // Размеры карточки: заметка живёт со своими шириной и высотой,
  // обычные блоки — как их нарисовал CSS по содержимому.
  function applyCardBox(rec, block, kind) {
    const el = rec.el;
    if (kind === 'note') {
      const textHidden = block.params.textHidden === true;
      const collapsed = block.params.collapsed === true;
      const width = collapsed ? 96 : Math.max(180, Number(block.params.width) || 360);
      const height = collapsed ? 44 : textHidden ? 0 : Math.max(80, Number(block.params.height) || 150);
      el.style.width = width + 'px';
      el.style.minHeight = height + 'px';
      el.style.height = '';
      return;
    }
    el.style.width = '';
    el.style.height = '';
    el.style.minHeight = '';
  }


  function renderBlocks() {
    const pinOwners = new Map();
    for (const block of state.scheme.blocks) {
      const pin = block.params && block.params.pin;
      if (pin === undefined || pin === null || pin === '') continue;
      const key = String(pin);
      if (!pinOwners.has(key)) pinOwners.set(key, []);
      pinOwners.get(key).push(block.id);
    }
    const conflicts = new Set();
    for (const ids of pinOwners.values()) {
      if (ids.length > 1) ids.forEach((id) => conflicts.add(id));
    }

    const alive = new Set();
    state.scheme.blocks.forEach((block, index) => {
      alive.add(block.id);
      const kind = blockKind(block);
      let rec = cardEls.get(block.id);
      if (rec && rec.kind !== kind) {
        rec.el.remove();
        cardEls.delete(block.id);
        rec = null;
      }
      if (!rec) {
        const el = document.createElement('div');
        blocksEl.appendChild(el);
        rec = { el: el, kind: kind, html: '', className: '' };
        cardEls.set(block.id, rec);
      }
      const card = buildCard(block, kind, conflicts);
      if (rec.html !== card.html) {
        rec.el.innerHTML = card.html;
        rec.html = card.html;
      }
      if (rec.className !== card.className) {
        rec.el.className = card.className;
        rec.className = card.className;
      }
      rec.el.setAttribute('data-id', block.id);
      rec.el.style.left = Number(block.x || 0) + 'px';
      rec.el.style.top = Number(block.y || 0) + 'px';
      // Участник свёрнутого узла живёт в схеме, но на холсте его заменяет макроблок.
      // Блоки других листов остаются в том же графе, но не рисуются на активном.
      const onActivePage = typeof FBD.pageIdOfBlock === 'function'
        ? FBD.pageIdOfBlock(block) === FBD.activePageId()
        : true;
      rec.el.style.display = (FBD.groupForBlock(block.id) || !onActivePage) ? 'none' : '';
      // Порядок в DOM не переставляем: слои держит z-index.
      rec.el.style.zIndex = String(10 + index);
      applyCardBox(rec, block, kind);
      if (kind === 'plain' && block.view !== 'text') {
        const passport = FBD.passportById(block.passport) || {};
        const ownTitle = instancePriorityTitle(block, passport);
        const title = ownTitle || (shortTitle(passport) + instanceNumber(block));
        const meta = ownTitle ? {
          subtitle: String(passport.name || block.passport || 'Блок'),
          idLabel: String(passport.id || block.passport || '') + instanceNumber(block)
        } : null;
        const width = chipWidth(passport, title, FBD.portsOf(block, 'inputs'), FBD.portsOf(block, 'outputs'), meta);
        rec.el.style.setProperty('--chip-w', width + 'px');
        rec.el.style.removeProperty('--block-w');
      } else if (kind === 'plain') {
        const passport = FBD.passportById(block.passport) || {};
        const ownTitle = instancePriorityTitle(block, passport);
        const autoWidth = passport.autoWidth === true;
        rec.el.style.removeProperty('--chip-w');
        if (autoWidth || ownTitle) {
          const width = autoWidth
            ? plainWidth(FBD.portsOf(block, 'inputs'), FBD.portsOf(block, 'outputs'))
            : 250;
          rec.el.style.setProperty('--block-w', width + 'px');
          if (ownTitle) fitPlainTitleHeader(rec);
        } else {
          rec.el.style.removeProperty('--block-w');
        }
      } else {
        rec.el.style.removeProperty('--chip-w');
        rec.el.style.removeProperty('--block-w');
      }
    });

    for (const [id, rec] of [...cardEls]) {
      if (alive.has(id)) continue;
      rec.el.remove();
      cardEls.delete(id);
    }

    renderGroups();

    const pageBlockCount = typeof FBD.pageIdOfBlock === 'function'
      ? state.scheme.blocks.filter((block) => FBD.pageIdOfBlock(block) === FBD.activePageId()).length
      : state.scheme.blocks.length;
    emptyHint.style.display = pageBlockCount ? 'none' : 'flex';
    renderWires();
    renderPinStatus(conflicts);
    FBD.applyShowState();
    if (typeof FBD.refreshLinkTip === 'function') FBD.refreshLinkTip();
    updateOverlaps();
    scheduleOverlapRefresh();
  }


  // Размеры карточек меняются уже после первой отрисовки: подгружаются шрифты,
  // переносится текст в сводке. Поэтому пересчитываем наложения ещё раз чуть позже.
  let overlapSoonTimer = 0;
  let overlapLaterTimer = 0;

  function scheduleOverlapRefresh() {
    clearTimeout(overlapSoonTimer);
    clearTimeout(overlapLaterTimer);
    overlapSoonTimer = setTimeout(updateOverlaps, 150);
    overlapLaterTimer = setTimeout(updateOverlaps, 700);
  }

  if (document.fonts && document.fonts.ready) {
    document.fonts.ready.then(() => updateOverlaps()).catch(() => {});
  }

  window.addEventListener('resize', () => scheduleOverlapRefresh());


  // ── наложение карточек ─────────────────────────────────────────────────
  // Считаем по фактическим размерам карточек (blockRects читает offsetWidth/Height),
  // поэтому заметки и блоки разной высоты учитываются как есть. Касание границ
  // наложением не считается: нужен положительный общий участок по обеим осям.
  function overlapPairsFrom(rects) {
    const ids = new Set();
    const zones = [];
    for (let i = 0; i < rects.length; i++) {
      for (let j = i + 1; j < rects.length; j++) {
        const a = rects[i];
        const b = rects[j];
        const left = Math.max(a.x, b.x);
        const top = Math.max(a.y, b.y);
        const dx = Math.min(a.x + a.w, b.x + b.w) - left;
        const dy = Math.min(a.y + a.h, b.y + b.h) - top;
        if (dx > 0 && dy > 0) {
          ids.add(a.id);
          ids.add(b.id);
          // Точный прямоугольник пересечения пары карточек — его подсвечиваем
          // поверх обоих блоков в светлых темах, чтобы был виден сам захлёст.
          zones.push({ x: left, y: top, w: dx, h: dy, pair: [a.id, b.id] });
        }
      }
    }
    return { ids: [...ids], zones: zones };
  }

  function overlapIdsFrom(rects) {
    return overlapPairsFrom(rects).ids;
  }

  let lastOverlapZoneKey = '';
  function renderOverlapZones(zones) {
    if (!overlapZonesEl) return;
    const key = zones.map((z) => [z.x, z.y, z.w, z.h, z.pair.join('~')].join(':')).join('|');
    if (key === lastOverlapZoneKey) return;
    lastOverlapZoneKey = key;
    const fragment = document.createDocumentFragment();
    zones.forEach((z) => {
      const area = document.createElement('div');
      area.className = 'overlap-zone';
      area.dataset.pair = z.pair.join('|');
      area.style.left = z.x + 'px';
      area.style.top = z.y + 'px';
      area.style.width = z.w + 'px';
      area.style.height = z.h + 'px';
      fragment.appendChild(area);
    });
    overlapZonesEl.replaceChildren(fragment);
  }


  function overlapIds() {
    return overlapIdsFrom(FBD.blockRects());
  }


  // Последний набор ID, отправленный в оболочку (null — ещё не отправляли).
  let lastOverlapKey = null;


  /** Подсветить обе карточки и показать предупреждение; вернуть id наложений. */
  function updateOverlaps() {
    const rects = FBD.blockRects();
    // Разметка ещё не получила размеры (страница только открылась) — не снимаем
    // подсветку по пустым прямоугольникам, иначе она гаснет после перезагрузки.
    if (!rects.length && state.scheme.blocks.length) {
      return null;
    }

    const overlap = overlapPairsFrom(rects);
    const ids = overlap.ids;
    renderOverlapZones(overlap.zones);
    const marked = new Set(ids);
    blocksEl.querySelectorAll('.fbd-block.overlap').forEach((el) => {
      if (!marked.has(el.getAttribute('data-id'))) el.classList.remove('overlap');
    });
    ids.forEach((id) => {
      const el = blockElById(id);
      if (el) el.classList.add('overlap');
    });

    // В оболочке предупреждение показывает строка MainWindow (центр), поэтому
    // HTML-плашка остаётся только для самостоятельного режима — без дублей.
    const shell = !!(window.chrome && window.chrome.webview);
    const chip = document.getElementById('overlapWarn');
    if (chip) {
      if (shell) {
        chip.hidden = true;
        chip.textContent = '';
        chip.title = '';
      } else {
        chip.hidden = !ids.length;
        chip.textContent = ids.length
          ? '⚠ Есть наложения блоков: ' + (ids.length <= 3 ? ids.join(', ') : ids.length + ' шт.')
          : '';
        chip.title = ids.length
          ? 'Перекрываются карточки: ' + ids.join(', ') + '. Сдвиньте их, чтобы открыть контакты и провода.'
          : '';
      }
    }

    // В оболочку отправляем только изменение набора ID: C# держит последнее
    // известное состояние и не мигает на каждом движении мыши.
    const key = ids.slice().sort().join(',');
    // post появляется вместе с fbd-bridge.js, который грузится после холста:
    // на самой первой отрисовке его может ещё не быть — тогда отправим позже.
    if (key !== lastOverlapKey && shell && typeof FBD.post === 'function') {
      lastOverlapKey = key;
      FBD.post({ type: 'ui:overlaps', ids: ids });
    }

    return ids;
  }


  function canvasPoint(clientX, clientY) {
    const rect = canvas.getBoundingClientRect();
    return { x: (clientX - rect.left) / state.zoom, y: (clientY - rect.top) / state.zoom };
  }


  function applyCamera() {
    const zoom = state.zoom || 1;
    canvas.style.transform = 'translate3d(' + state.cameraX + 'px,' + state.cameraY + 'px,0) scale(' + zoom + ')';
    const gridSize = Math.max(1, (Number(FBD.GRID && FBD.GRID.size) || 8) * zoom);
    const mod = (value) => ((value % gridSize) + gridSize) % gridSize;
    canvasWrap.style.setProperty('--grid-screen-size', gridSize + 'px');
    canvasWrap.style.setProperty('--grid-offset-x', mod(state.cameraX) + 'px');
    canvasWrap.style.setProperty('--grid-offset-y', mod(state.cameraY) + 'px');
    updateWireHitAreas();
  }


  function setCamera(zoom, x, y) {
    state.zoom = Math.max(MIN_ZOOM, Math.min(MAX_ZOOM, Number(zoom) || 1));
    state.cameraX = Number(x) || 0;
    state.cameraY = Number(y) || 0;
    applyCamera();
  }


  function visibleViewport() {
    const wrapRect = canvasWrap.getBoundingClientRect();
    let left = wrapRect.left + canvasWrap.clientLeft;
    let top = wrapRect.top + canvasWrap.clientTop;
    let right = left + canvasWrap.clientWidth;
    let bottom = top + canvasWrap.clientHeight;
    const leftPanel = document.querySelector('.layout .palette');
    const rightPanel = document.querySelector('.layout .props');
    const visible = (el) => !!el && el.getClientRects().length > 0 && getComputedStyle(el).display !== 'none';

    if (visible(leftPanel)) {
      const rect = leftPanel.getBoundingClientRect();
      if (rect.left < right && rect.right > left) left = Math.max(left, Math.min(right, rect.right));
    }
    if (visible(rightPanel)) {
      const rect = rightPanel.getBoundingClientRect();
      if (rect.left < right && rect.right > left) right = Math.min(right, Math.max(left, rect.left));
    }

    const originX = wrapRect.left + canvasWrap.clientLeft;
    const originY = wrapRect.top + canvasWrap.clientTop;
    return {
      left: left - originX,
      top: top - originY,
      width: Math.max(0, right - left),
      height: Math.max(0, bottom - top),
      centerX: (left + right) / 2 - originX,
      centerY: (top + bottom) / 2 - originY
    };
  }


  function viewCenter() {
    const viewport = visibleViewport();
    return { x: viewport.centerX, y: viewport.centerY };
  }


  applyCamera();


  let wireFocus = '';


  function applyWireFocus() {
    const focusGroup = wireFocus && typeof FBD.groupById === 'function' ? FBD.groupById(wireFocus) : null;
    const focusMembers = focusGroup ? new Set(focusGroup.blocks) : null;
    wiresSvg.querySelectorAll('path.wire-visual[data-wire], .wire-terminal-tag[data-wire], .wire-terminal-link[data-terminal-wire]').forEach((path) => {
      const index = Number(path.getAttribute('data-wire') || path.getAttribute('data-terminal-wire'));
      const wire = state.scheme.wires[index];
      const related = !!wireFocus && !!wire && (focusMembers
        ? focusMembers.has(splitEndpoint(wire.from)[0]) || focusMembers.has(splitEndpoint(wire.to)[0])
        : wire.from.startsWith(wireFocus + '.') || wire.to.startsWith(wireFocus + '.'));
      path.classList.toggle('hot', related);
      path.classList.toggle('dimmed', !!wireFocus && !related && !path.classList.contains('selected'));
    });
  }


  function focusWires(blockId) {
    const next = blockId || '';
    if (next === wireFocus) return;
    wireFocus = next;
    applyWireFocus();
  }

  // Ширина невидимой полосы захвата в мировых единицах: 2.4 — сама линия,
  // плюс допуск с каждой стороны. Допуск задан в экранных px, поэтому при
  // масштабе холста делим его на zoom — визуальная толщина линии не меняется.
  function normalizedWireHitTolerance() {
    const value = Number(wireHitTolerance);
    return Number.isFinite(value) ? Math.max(0, Math.min(10, Math.round(value))) : 0;
  }

  function wireHitWidth() {
    const zoom = state.zoom || 1;
    return WIRE_STROKE_WIDTH + (2 * normalizedWireHitTolerance()) / zoom;
  }

  function updateWireHitAreas() {
    const width = wireHitWidth().toFixed(2) + 'px';
    wiresSvg.querySelectorAll('path.wire-hit[data-wire-hit]').forEach((path) => {
      path.style.strokeWidth = width;
    });
  }

  function setWireHitTolerance(value) {
    const next = Number(value);
    wireHitTolerance = Number.isFinite(next) ? Math.max(0, Math.min(10, Math.round(next))) : 0;
    updateWireHitAreas();
  }

  function setFitExtraZoomPercent(value) {
    const next = Number(value);
    fitExtraZoomPercent = Number.isFinite(next) ? Math.max(0, Math.min(10, Math.round(next))) : 0;
  }

  function applyWireHover() {
    wiresSvg.querySelectorAll('path.wire-visual.hover').forEach((path) => path.classList.remove('hover'));
    if (wireHoverIndex < 0) return;
    const path = wiresSvg.querySelector('path.wire-visual[data-wire="' + wireHoverIndex + '"]');
    if (path) path.classList.add('hover');
  }

  function setWireHover(index) {
    const next = Number.isFinite(Number(index)) && Number(index) >= 0 ? Number(index) : -1;
    if (next === wireHoverIndex) return;
    wireHoverIndex = next;
    applyWireHover();
  }


  function renderWires() {
    const rects = FBD.blockRects();
    const rectById = new Map(rects.map((rect) => [rect.id, rect]));
    FBD.resetLanes();
    const parts = [];
    const activePage = typeof FBD.activePageId === 'function' ? FBD.activePageId() : '';
    state.scheme.wires.forEach((wire, index) => {
      const [fromBlockId, fromPort] = splitEndpoint(wire.from);
      const [toBlockId, toPort] = splitEndpoint(wire.to);
      const pageInfo = typeof FBD.wirePageIds === 'function'
        ? FBD.wirePageIds(wire)
        : { fromPageId: activePage, toPageId: activePage };
      const crossPage = pageInfo.fromPageId !== pageInfo.toPageId;
      // На листе рисуем только провода этого листа. Межстраничные связи
      // показываются парными клеммами на каждом из двух листов ниже.
      if (crossPage || (activePage && pageInfo.fromPageId !== activePage)) return;
      const fromGroup = FBD.groupForBlock(fromBlockId);
      const toGroup = FBD.groupForBlock(toBlockId);
      // Оба конца внутри одного свёрнутого узла — провод внутренний, снаружи не рисуется.
      if (fromGroup && toGroup && fromGroup.id === toGroup.id) return;
      const a = FBD.portCenter(fromBlockId, fromPort, 'out');
      const b = FBD.portCenter(toBlockId, toPort, 'in');
      if (!a || !b) return;
      const skip = new Set([fromBlockId, toBlockId]);
      if (fromGroup) skip.add(fromGroup.id);
      if (toGroup) skip.add(toGroup.id);
      const fromRect = rectById.get(fromGroup ? fromGroup.id : fromBlockId);
      const toRect = rectById.get(toGroup ? toGroup.id : toBlockId);
      const d = FBD.orthPath(FBD.routePoints(a, b, fromRect, toRect, rects, skip), ROUTE.radius);
      if (!d) return;
      const fromBlock = FBD.blockById(fromBlockId);
      const type = fromBlock ? (FBD.portsOf(fromBlock, 'outputs').find((p) => p.id === fromPort) || {}).type : '';
      const selected = state.selected && state.selected.kind === 'wire' && state.selected.index === index;
      parts.push('<path class="wire-visual' + (selected ? ' selected' : '') + '" data-wire="' + index +
        '" d="' + d + '" stroke="' + FBD.wireColor(type) + '"></path>');
      parts.push('<path class="wire-hit" data-wire-hit="' + index + '" d="' + d + '" style="stroke-width:' +
        wireHitWidth().toFixed(2) + 'px"></path>');
    });
    if (state.wireDrag) {
      const { from, x, y } = state.wireDrag;
      const ghost = FBD.orthPath([[from.x, from.y], [from.x + ROUTE.stub, from.y], [from.x + ROUTE.stub, y], [x, y]], ROUTE.radius);
      parts.push('<path class="ghost" d="' + ghost + '" stroke="var(--blue)" stroke-dasharray="6 5"></path>');
    }
    wiresSvg.innerHTML = parts.join('');
    renderWireTerminals();
    applyWireFocus();
    applyWireHover();
  }


  // Клеммы рисуются поверх провода: длинный центральный пролёт скрыт,
  // у портов остаются короткие подводящие отрезки по 22 px, а ярлыки
  // стоят рядом со своими портами и перетаскиваются мышкой.
  const SVG_NS = 'http://www.w3.org/2000/svg';
  const TERMINAL_LEAD = 22;
  let terminalDrag = null;

  function renderWireTerminals() {
    const rects = FBD.blockRects();
    const rectById = new Map(rects.map((rect) => [rect.id, rect]));
    const activePage = typeof FBD.activePageId === 'function' ? FBD.activePageId() : '';
    state.scheme.wires.forEach((wire, index) => {
      const explicit = typeof FBD.wireTerminalName === 'function' ? FBD.wireTerminalName(wire) : '';
      const pageInfo = typeof FBD.wirePageIds === 'function'
        ? FBD.wirePageIds(wire)
        : { fromPageId: activePage, toPageId: activePage };
      const crossPage = pageInfo.fromPageId !== pageInfo.toPageId;
      const name = crossPage
        ? (typeof FBD.wireEffectiveTerminalName === 'function' ? FBD.wireEffectiveTerminalName(wire) : (explicit || String(wire.from || '')))
        : explicit;
      if (!name) return;
      if (crossPage) {
        if (activePage && activePage !== pageInfo.fromPageId && activePage !== pageInfo.toPageId) return;
      } else if (activePage && activePage !== pageInfo.fromPageId) {
        return;
      }

      const path = crossPage ? null : wiresSvg.querySelector('path[data-wire="' + index + '"]');
      let start = null;
      let end = null;
      if (!crossPage) {
        if (!path) return;
        let length = 0;
        try { length = path.getTotalLength(); } catch (e) { return; }
        if (!length || length < 8) return;
        // Длинный центральный пролёт маршрута полностью скрыт. Короткие
        // подводящие отрезки — отдельные динамические сегменты, которые
        // считаются от живых координат порта и края плашки при каждом рендере.
        path.style.opacity = '0';
        path.style.pointerEvents = 'none';
        start = path.getPointAtLength(0);
        end = path.getPointAtLength(length);
      }
      const selected = !!state.selected && state.selected.kind === 'wire' && state.selected.index === index;
      const [fromBlockId, fromPort] = splitEndpoint(wire.from);
      const [toBlockId, toPort] = splitEndpoint(wire.to);
      const fromGroup = FBD.groupForBlock(fromBlockId);
      const toGroup = FBD.groupForBlock(toBlockId);
      const sourceCardId = fromGroup ? fromGroup.id : fromBlockId;
      const receiverCardId = toGroup ? toGroup.id : toBlockId;
      const showSource = !crossPage || activePage === pageInfo.fromPageId;
      const showReceiver = !crossPage || activePage === pageInfo.toPageId;
      if (crossPage) {
        if (showSource) start = FBD.portCenter(fromBlockId, fromPort, 'out');
        if (showReceiver) end = FBD.portCenter(toBlockId, toPort, 'in');
      }
      if ((showSource && !start) || (showReceiver && !end)) return;
      const fromBlock = FBD.blockById(fromBlockId);
      const type = fromBlock ? (FBD.portsOf(fromBlock, 'outputs').find((port) => port.id === fromPort) || {}).type : '';
      const color = FBD.wireColor(type) || 'var(--blue)';

      const makeTag = (kind, text, x, y) => {
        const group = document.createElementNS(SVG_NS, 'g');
        group.setAttribute('class', 'wire-terminal-tag ' + kind + (selected ? ' selected' : ''));
        group.setAttribute('data-wire', String(index));
        group.setAttribute('data-terminal', kind);

        const box = document.createElementNS(SVG_NS, 'rect');
        box.setAttribute('x', String(x));
        box.setAttribute('y', String(y));
        box.setAttribute('width', String(Math.max(42, 16 + text.length * 6.3)));
        box.setAttribute('height', '20');
        box.setAttribute('rx', '7');
        const caption = document.createElementNS(SVG_NS, 'text');
        caption.setAttribute('x', String(x + 8));
        caption.setAttribute('y', String(y + 14));
        caption.setAttribute('text-anchor', 'start');
        caption.textContent = text;
        group.appendChild(box);
        group.appendChild(caption);
        wiresSvg.appendChild(group);
      };

      const sourceText = name + ' >';
      const receiverText = '> ' + name;
      const sourceWidth = Math.max(42, 16 + sourceText.length * 6.3);
      const receiverWidth = Math.max(42, 16 + receiverText.length * 6.3);
      const sourceOffset = typeof FBD.wireTerminalOffset === 'function' ? FBD.wireTerminalOffset(wire, 'source') : { x: 0, y: 0 };
      const receiverOffset = typeof FBD.wireTerminalOffset === 'function' ? FBD.wireTerminalOffset(wire, 'receiver') : { x: 0, y: 0 };
      const sourceX = showSource && start ? start.x + TERMINAL_LEAD + sourceOffset.x : 0;
      const sourceY = showSource && start ? start.y - 10 + sourceOffset.y : 0;
      const receiverX = showReceiver && end ? end.x - TERMINAL_LEAD - receiverWidth + receiverOffset.x : 0;
      const receiverY = showReceiver && end ? end.y - 10 + receiverOffset.y : 0;

      const addLink = (kind, d) => {
        const link = document.createElementNS(SVG_NS, 'path');
        link.setAttribute('class', 'wire-terminal-link ' + kind + (selected ? ' selected' : ''));
        link.setAttribute('d', d);
        link.setAttribute('data-terminal-wire', String(index));
        link.setAttribute('stroke', color);
        wiresSvg.appendChild(link);
      };
      // Обе короткие линии ведём штатным ортогональным роутером с обходом
      // карточек. Прямой горизонтальный подвод (обычно 22 px) — частный
      // случай того же orthPath; остальное — routePoints с препятствиями.
      const routeLead = (a, b, fromRect, toRect, skip) => {
        if (Math.abs(a.y - b.y) < 1 && b.x >= a.x &&
            FBD.hFree(FBD.obstacles(rects, skip, FBD.ROUTE.clear), a.x, b.x, a.y)) {
          return FBD.orthPath([[a.x, a.y], [b.x, b.y]], FBD.ROUTE.radius);
        }
        return FBD.orthPath(
          FBD.routePoints(a, b, fromRect, toRect, rects, skip), FBD.ROUTE.radius);
      };
      if (showSource && start) {
        // Выходной порт → левый край исходящей клеммы.
        addLink('source', routeLead(start, { x: sourceX, y: sourceY + 10 },
          rectById.get(sourceCardId) || null, null, new Set([sourceCardId])));
        makeTag('source', sourceText, sourceX, sourceY);
      }
      if (showReceiver && end) {
        // Правый край принимающей клеммы → входной порт.
        addLink('receiver', routeLead({ x: receiverX + receiverWidth, y: receiverY + 10 }, end,
          null, rectById.get(receiverCardId) || null, new Set([receiverCardId])));
        makeTag('receiver', receiverText, receiverX, receiverY);
      }
    });
  }

  function onWireTerminalMove(event) {
    if (!terminalDrag) return;
    const point = canvasPoint(event.clientX, event.clientY);
    const dx = point.x - terminalDrag.start.x;
    const dy = point.y - terminalDrag.start.y;
    if (Math.abs(dx) + Math.abs(dy) > 1) terminalDrag.moved = true;
    if (FBD.setWireTerminalOffset(terminalDrag.index, terminalDrag.side,
        terminalDrag.base.x + dx, terminalDrag.base.y + dy)) {
      renderWires();
    }
  }

  function endWireTerminalDrag(event) {
    if (!terminalDrag) return;
    const drag = terminalDrag;
    terminalDrag = null;
    window.removeEventListener('pointermove', onWireTerminalMove);
    window.removeEventListener('pointerup', endWireTerminalDrag);
    window.removeEventListener('pointercancel', endWireTerminalDrag);
    if (event && event.type === 'pointercancel') {
      FBD.setWireTerminalOffset(drag.index, drag.side, drag.base.x, drag.base.y);
      renderWires();
      return;
    }
    if (drag.moved) {
      FBD.toast('Положение клеммы сохранено', 'ok');
      FBD.renderProps();
    }
  }

  function beginWireTerminalDrag(event, tag) {
    if (event.button !== 0) return;
    const index = Number(tag.getAttribute('data-wire'));
    const side = tag.getAttribute('data-terminal');
    const wire = state.scheme.wires[index];
    if (!wire || (side !== 'source' && side !== 'receiver')) return;
    event.preventDefault();
    event.stopPropagation();
    FBD.clearSelection();
    state.selected = { kind: 'wire', index };
    renderAll();
    terminalDrag = {
      index, side,
      start: canvasPoint(event.clientX, event.clientY),
      base: typeof FBD.wireTerminalOffset === 'function' ? FBD.wireTerminalOffset(wire, side) : { x: 0, y: 0 },
      moved: false
    };
    window.addEventListener('pointermove', onWireTerminalMove);
    window.addEventListener('pointerup', endWireTerminalDrag);
    window.addEventListener('pointercancel', endWireTerminalDrag);
  }


  function renderPinStatus(conflicts) {
    if (!conflicts || !conflicts.size) return;
    const ids = [...conflicts].join(', ');
    FBD.setStatus('Конфликт GPIO: ' + ids, true);
  }


  function renderAll() {
    renderBlocks();
    FBD.renderProps();
    if (typeof FBD.syncPagesUi === 'function') FBD.syncPagesUi();
  }


  function selectBlock(id) {
    FBD.setSelection([id]);
    renderAll();
  }


  // ── мышь: рамка выделения, групповое перетаскивание ────────────────────
  function blockElById(id) {
    return blocksEl.querySelector('.fbd-block[data-id="' + CSS.escape(id) + '"]');
  }


  function groupElById(id) {
    return blocksEl.querySelector('.fbd-group[data-id="' + CSS.escape(id) + '"]');
  }


  // Исходные координаты выделенных блоков: групповой сдвиг считается от них.
  function dragOrigins(ids) {
    const origins = new Map();
    ids.forEach((id) => {
      const block = FBD.blockById(id);
      if (block) origins.set(id, { x: block.x, y: block.y });
    });
    return origins;
  }


  blocksEl.addEventListener('pointerdown', (event) => {
    cancelScheduledFit();
    // Кнопка на пунктирной рамке развёрнутого узла: свернуть участников обратно.
    const groupAction = event.target.closest('[data-group-action]');
    if (groupAction) {
      event.preventDefault();
      event.stopPropagation();
      const groupId = groupAction.getAttribute('data-group');
      if (groupAction.getAttribute('data-group-action') === 'collapse') collapseGroup(groupId);
      return;
    }

    // Макроблок: тянется целиком и уносит с собой всех участников.
    const groupEl = event.target.closest('.fbd-group');
    if (groupEl) {
      event.preventDefault();
      event.stopPropagation();
      const group = FBD.groupById(groupEl.getAttribute('data-id'));
      if (!group) return;
      if (!(state.selected && state.selected.kind === 'group' && state.selected.id === group.id)) {
        FBD.setSelection([group.id]);
        renderAll();
      }
      // Контакты макроблока — витрина внешних связей, новый провод с них не тянем.
      if (event.target.closest('.fbd-port')) return;
      const point = canvasPoint(event.clientX, event.clientY);
      state.drag = {
        id: group.id,
        group: group.id,
        ids: group.blocks.slice(),
        origins: dragOrigins(group.blocks),
        groupOrigin: { x: Number(group.x) || 0, y: Number(group.y) || 0 },
        dx: point.x - (Number(group.x) || 0),
        dy: point.y - (Number(group.y) || 0),
        moved: false
      };
      const liveGroup = groupElById(group.id);
      if (liveGroup) liveGroup.classList.add('dragging');
      return;
    }

    const noteAction = event.target.closest('[data-note-action]');
    if (noteAction) {
      event.preventDefault();
      event.stopPropagation();
      const note = event.target.closest('.fbd-block');
      const block = note ? FBD.blockById(note.getAttribute('data-id')) : null;
      if (!block) return;
      const action = noteAction.getAttribute('data-note-action');
      if (action === 'text') block.params.textHidden = block.params.textHidden !== true;
      if (action === 'collapse') block.params.collapsed = block.params.collapsed !== true;
      renderBlocks();
      FBD.renderProps();
      return;
    }

    // Свёрнутая заметка: обычный клик по плашке разворачивает её, перетаскивание — двигает.
    const foldedNote = event.target.closest('.fbd-note.collapsed');
    if (foldedNote) state.foldClick = foldedNote.getAttribute('data-id');

    const port = event.target.closest('.fbd-port');
    if (port) {
      event.preventDefault();
      event.stopPropagation();
      if (port.getAttribute('data-dir') !== 'out') return;
      const blockId = port.getAttribute('data-block');
      const portId = port.getAttribute('data-port');
      const from = FBD.portCenter(blockId, portId, 'out');
      if (!from) return;
      state.wireDrag = { fromBlock: blockId, fromPort: portId, from, x: from.x, y: from.y };
      renderWires();
      return;
    }

    // Тянем за любую часть карточки: рамкой собираем группу и двигаем её целиком.
    const blockEl = event.target.closest('.fbd-block');
    if (!blockEl) return;
    const block = FBD.blockById(blockEl.getAttribute('data-id'));
    if (!block) return;

    if (!FBD.isBlockSelected(block.id)) {
      FBD.setSelection([block.id]);
      renderAll();
    }

    const point = canvasPoint(event.clientX, event.clientY);
    const ids = state.selection.length ? state.selection.slice() : [block.id];
    state.drag = {
      id: block.id,
      ids,
      origins: dragOrigins(ids),
      dx: point.x - block.x,
      dy: point.y - block.y,
      moved: false
    };
    const live = blockElById(block.id);
    if (live) live.classList.add('dragging');
    event.preventDefault();
  });


  window.addEventListener('pointermove', (event) => {
    if (state.pan) {
      const dx = event.clientX - state.pan.x;
      const dy = event.clientY - state.pan.y;
      setCamera(state.zoom, state.pan.cameraX + dx, state.pan.cameraY + dy);
      return;
    }

    if (state.marquee) {
      const point = canvasPoint(event.clientX, event.clientY);
      state.marquee.x1 = point.x;
      state.marquee.y1 = point.y;
      paintMarquee();
      return;
    }

    if (state.drag) {
      const drag = state.drag;
      const point = canvasPoint(event.clientX, event.clientY);
      const step = FBD.gridStep(event);

      if (drag.group) {
        const group = FBD.groupById(drag.group);
        if (!group) return;
        const nextX = FBD.snapTo(point.x - drag.dx, step);
        const nextY = FBD.snapTo(point.y - drag.dy, step);
        const shiftX = nextX - drag.groupOrigin.x;
        const shiftY = nextY - drag.groupOrigin.y;
        if (!shiftX && !shiftY) return;
        drag.moved = true;
        group.x = nextX;
        group.y = nextY;
        drag.ids.forEach((id) => {
          const item = FBD.blockById(id);
          const origin = drag.origins.get(id);
          if (!item || !origin) return;
          item.x = origin.x + shiftX;
          item.y = origin.y + shiftY;
        });
        const liveGroup = groupElById(group.id);
        if (liveGroup) {
          liveGroup.style.left = group.x + 'px';
          liveGroup.style.top = group.y + 'px';
        }
        renderWires();
        updateOverlaps();
        return;
      }

      const block = FBD.blockById(drag.id);
      if (!block) return;
      const nextX = FBD.snapTo(point.x - drag.dx, step);
      const nextY = FBD.snapTo(point.y - drag.dy, step);
      const grabbed = drag.origins.get(drag.id);
      const shiftX = nextX - (grabbed ? grabbed.x : block.x);
      const shiftY = nextY - (grabbed ? grabbed.y : block.y);
      if (!shiftX && !shiftY) return;
      drag.moved = true;
      drag.ids.forEach((id) => {
        const item = FBD.blockById(id);
        const origin = drag.origins.get(id);
        if (!item || !origin) return;
        item.x = origin.x + shiftX;
        item.y = origin.y + shiftY;
        const el = blockElById(id);
        if (el) {
          el.style.left = item.x + 'px';
          el.style.top = item.y + 'px';
        }
      });
      renderWires();
      updateOverlaps();
      refreshGroupFrames();
      return;
    }

    if (state.wireDrag) {
      const point = canvasPoint(event.clientX, event.clientY);
      state.wireDrag.x = point.x;
      state.wireDrag.y = point.y;
      renderWires();
    }
  });


  window.addEventListener('pointerup', (event) => {
    if (state.pan) {
      state.pan = null;
      canvasWrap.classList.remove('panning');
      return;
    }

    if (state.marquee) {
      finishMarquee();
      return;
    }

    if (state.drag) {
      const drag = state.drag;
      state.drag = null;
      const grabbed = drag.group ? groupElById(drag.id) : blockElById(drag.id);
      if (grabbed) grabbed.classList.remove('dragging');

      if (!drag.moved) {
        if (state.foldClick === drag.id) {
          const folded = FBD.blockById(drag.id);
          if (folded) {
            folded.params.collapsed = false;
            renderBlocks();
            FBD.renderProps();
          }
        } else if (state.selection.length > 1) {
          // Клик по блоку внутри группы оставляет выделенным только его.
          FBD.setSelection([drag.id]);
          renderAll();
        }
      }
      renderWires();
    }
    state.foldClick = null;

    if (!state.wireDrag) return;
    const wireDrag = state.wireDrag;
    state.wireDrag = null;
    const target = document.elementFromPoint(event.clientX, event.clientY);
    const port = target && target.closest ? target.closest('.fbd-port') : null;
    if (!port || port.getAttribute('data-dir') !== 'in') {
      renderWires();
      return;
    }
    const toBlock = FBD.blockById(port.getAttribute('data-block'));
    const fromBlock = FBD.blockById(wireDrag.fromBlock);
    if (!toBlock || !fromBlock) { renderWires(); return; }
    if (FBD.makeWire(fromBlock, wireDrag.fromPort, toBlock, port.getAttribute('data-port'))) {
      renderAll();
      FBD.toast('Провод добавлен', 'ok');
    } else {
      renderWires();
    }
  });


  // ── панорамирование холста ─────────────────────────────────────────────
  // Стрелка выбирает и двигает объекты; холст перемещается только средней кнопкой.
  canvasWrap.addEventListener('pointerdown', (event) => {
    if (event.button !== 1) return;
    cancelScheduledFit();
    event.preventDefault();
    event.stopPropagation();
    canvasWrap.classList.add('panning');
    state.pan = {
      x: event.clientX,
      y: event.clientY,
      cameraX: state.cameraX,
      cameraY: state.cameraY
    };
  }, true);


  // Средняя кнопка в Chromium включает автопрокрутку — гасим её на холсте.
  canvasWrap.addEventListener('mousedown', (event) => {
    if (event.button === 1) event.preventDefault();
  });


  // ── рамка выделения ────────────────────────────────────────────────────
  const marqueeEl = document.createElement('div');
  marqueeEl.className = 'marquee';
  marqueeEl.style.display = 'none';
  canvas.appendChild(marqueeEl);


  function marqueeRect() {
    const m = state.marquee;
    if (!m) return null;
    return {
      x: Math.min(m.x0, m.x1),
      y: Math.min(m.y0, m.y1),
      w: Math.abs(m.x1 - m.x0),
      h: Math.abs(m.y1 - m.y0)
    };
  }


  // Правило попадания — по пересечению: рамка коснулась карточки — объект в выделении.
  function hitsIn(rect) {
    return FBD.blockRects()
      .filter((r) => r.x < rect.x + rect.w && r.x + r.w > rect.x && r.y < rect.y + rect.h && r.y + r.h > rect.y)
      .map((r) => r.id);
  }


  function paintMarquee() {
    const rect = marqueeRect();
    if (!rect) return;
    marqueeEl.style.display = 'block';
    marqueeEl.style.left = rect.x + 'px';
    marqueeEl.style.top = rect.y + 'px';
    marqueeEl.style.width = rect.w + 'px';
    marqueeEl.style.height = rect.h + 'px';

    // Живая подсветка: что попадёт в выделение, если отпустить кнопку сейчас.
    const inside = new Set(hitsIn(rect));
    blocksEl.querySelectorAll('.fbd-block').forEach((el) => {
      el.classList.toggle('selected', inside.has(el.getAttribute('data-id')));
    });
  }


  function finishMarquee() {
    const rect = marqueeRect();
    state.marquee = null;
    marqueeEl.style.display = 'none';
    if (!rect) return;
    const ids = hitsIn(rect);
    FBD.setSelection(ids);
    FBD.renderAll();
    if (ids.length) FBD.setStatus('выделено объектов: ' + ids.length);
  }


  // ── выбор провода ──────────────────────────────────────────────────────
  wiresSvg.addEventListener('pointerdown', (event) => {
    const target = event.target instanceof Element ? event.target : null;
    const tag = target ? target.closest('.wire-terminal-tag') : null;
    if (tag) { beginWireTerminalDrag(event, tag); return; }
    const link = target ? target.closest('.wire-terminal-link[data-terminal-wire]') : null;
    if (link) {
      FBD.clearSelection();
      state.selected = { kind: 'wire', index: Number(link.getAttribute('data-terminal-wire')) };
      renderAll();
      event.stopPropagation();
      return;
    }
    const windex = target ? target.closest('path.wire-visual[data-wire], path.wire-hit[data-wire-hit]') : null;
    if (!windex) return;
    FBD.clearSelection();
    state.selected = {
      kind: 'wire',
      index: Number(windex.getAttribute('data-wire-hit') ?? windex.getAttribute('data-wire'))
    };
    renderAll();
    event.stopPropagation();
  });

  // Наведение на провод: подсвечиваем видимую линию, если курсор попал в её
  // невидимую зону захвата (в том числе за пределами 2.4-px штриха).
  wiresSvg.addEventListener('pointerover', (event) => {
    const target = event.target instanceof Element ? event.target : null;
    const path = target ? target.closest('path.wire-visual[data-wire], path.wire-hit[data-wire-hit]') : null;
    if (!path) return;
    setWireHover(Number(path.getAttribute('data-wire-hit') ?? path.getAttribute('data-wire')));
  });

  wiresSvg.addEventListener('pointerout', (event) => {
    const next = event.relatedTarget instanceof Node ? event.relatedTarget : null;
    if (next && wiresSvg.contains(next)) return;
    setWireHover(-1);
  });


  canvasWrap.addEventListener('pointerdown', (event) => {
    if (event.button !== 0) return;
    const target = event.target instanceof Element ? event.target : null;
    if (target && target.closest('.fbd-block, [data-wire], [data-wire-hit], .wire-terminal-link')) return;

    cancelScheduledFit();
    // Стрелка: протяжка по пустому месту — рамка выделения, как в обычном
    // редакторе. Никаких Ctrl/Shift: они не нужны для обычного выделения.
    if (state.selection.length || state.selected) {
      FBD.clearSelection();
      renderAll();
    }
    const point = canvasPoint(event.clientX, event.clientY);
    state.marquee = { x0: point.x, y0: point.y, x1: point.x, y1: point.y };
    paintMarquee();
    event.preventDefault();
  });


  // ── подсветка проводов при наведении на блок или порт ──────────────────
  canvasWrap.addEventListener('pointerover', (event) => {
    const blockEl = event.target.closest ? event.target.closest('.fbd-block') : null;
    focusWires(blockEl ? blockEl.getAttribute('data-id') : '');
  });

  canvasWrap.addEventListener('pointerleave', () => focusWires(''));


  canvasWrap.addEventListener('wheel', (event) => {
    event.preventDefault();
    cancelScheduledFit();

    const wrapRect = canvasWrap.getBoundingClientRect();
    if (event.ctrlKey) {
      setCamera(state.zoom, state.cameraX - (event.deltaX || 0), state.cameraY - (event.deltaY || 0));
      return;
    }

    // Масштабируем вокруг курсора: выбранная точка схемы остаётся под ним.
    const before = canvasPoint(event.clientX, event.clientY);
    const step = event.deltaY >= 0 && state.zoom <= 0.6 ? 1.25 : 1.12;
    const factor = event.deltaY < 0 ? step : 1 / step;
    const next = Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, state.zoom * factor));
    if (Math.abs(next - state.zoom) < 0.001) return;
    const localX = event.clientX - wrapRect.left - canvasWrap.clientLeft;
    const localY = event.clientY - wrapRect.top - canvasWrap.clientTop;
    setCamera(next, localX - before.x * next, localY - before.y * next);
    FBD.setFooterLeft('масштаб: ' + Math.round(next * 100) + '%');
    FBD.post({ type: 'ui:zoom', value: next });
  }, { passive: false });


  // Пределы масштаба холста: одинаковые для колеса и для «Вписать».
  // Нижний предел 10 %: на большом проекте нужно увидеть всю схему целиком,
  // 25 % для этого не хватало. Верхний предел прежний.
  const MIN_ZOOM = 0.1;
  const MAX_ZOOM = 2.5;

  // Поле вокруг чертежа при вписывании, px экрана. Прежние 10 px не спасали:
  // длинные обходные трассы уходили за край, особенно при открытой панели свойств.
  const FIT_EDGE = 36;

  // Потолок для «Вписать» ниже, чем у колеса: иначе схема из двух блоков
  // растягивается на весь экран.
  const FIT_MAX_ZOOM = 2.0;

  // Линия тонкая, но подсветка и наконечники добавляют толщину — берём запас.
  const WIRE_MARGIN = 3;

  /**
   * Габариты схемы в мировых координатах: карточки, провода и плашки монитора.
   * Камера задаёт общий translate/scale, поэтому экранные прямоугольники
   * переводятся обратно относительно точки привязки мира.
   */
  function drawingBounds() {
    const canvasRect = canvas.getBoundingClientRect();
    const zoom = state.zoom || 1;
    let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;

    const include = (rect, margin) => {
      if (!rect || (!rect.width && !rect.height)) return;
      const pad = margin || 0;
      const left = (rect.left - canvasRect.left) / zoom - pad;
      const top = (rect.top - canvasRect.top) / zoom - pad;
      const right = (rect.right - canvasRect.left) / zoom + pad;
      const bottom = (rect.bottom - canvasRect.top) / zoom + pad;
      if (right <= left || bottom <= top) return;
      minX = Math.min(minX, left);
      minY = Math.min(minY, top);
      maxX = Math.max(maxX, right);
      maxY = Math.max(maxY, bottom);
    };

    blocksEl.querySelectorAll('.fbd-block').forEach((el) => include(el.getBoundingClientRect(), 0));
    wiresSvg.querySelectorAll('path[data-wire], .wire-terminal-tag, .wire-terminal-link').forEach((path) => include(path.getBoundingClientRect(), WIRE_MARGIN));

    // Плашки монитора — часть чертежа: без них «Вписать» их подрезает.
    const layer = document.getElementById('monitorLayer');
    if (layer) {
      Array.from(layer.children).forEach((badge) => include(badge.getBoundingClientRect(), WIRE_MARGIN));
    }
    // Наружные плашки чипов и границ узлов — тоже часть чертежа: «Вписать»
    // должен видеть их целиком, хотя в ширину карточки они не входят.
    const extLayer = document.getElementById('monitorExt');
    if (extLayer) {
      Array.from(extLayer.children).forEach((badge) => include(badge.getBoundingClientRect(), WIRE_MARGIN));
    }

    if (!Number.isFinite(minX) || !Number.isFinite(maxX) || maxX <= minX) return null;
    return { minX, minY, maxX, maxY };
  }

  function fitToWindow(quiet = false) {
    cancelScheduledFit();
    const viewport = visibleViewport();
    if (viewport.width < 200 || viewport.height < 150) return false;

    if (!state.scheme.blocks.length) {
      setCamera(state.zoom, viewport.centerX, viewport.centerY);
      if (!quiet) FBD.toast('В проекте нет блоков', 'err');
      return true;
    }

    const bounds = drawingBounds();
    if (!bounds) return false;

    const bw = Math.max(1, bounds.maxX - bounds.minX);
    const bh = Math.max(1, bounds.maxY - bounds.minY);
    const padX = Math.min(FIT_EDGE, Math.round(viewport.width * 0.1));
    const padY = Math.min(FIT_EDGE, Math.round(viewport.height * 0.1));
    const usableWidth = Math.max(160, viewport.width - padX * 2);
    const usableHeight = Math.max(120, viewport.height - padY * 2);
    const baseZoom = Math.max(MIN_ZOOM, Math.min(FIT_MAX_ZOOM, Math.min(usableWidth / bw, usableHeight / bh)));
    // «Вписать» считает базовый масштаб как раньше; дополнительный процент
    // приближает результат вокруг того же центра экрана — centerWorld остаётся в центре.
    const zoom = Math.max(MIN_ZOOM, Math.min(MAX_ZOOM,
      baseZoom * (1 + Math.max(0, Math.min(10, fitExtraZoomPercent)) / 100)));
    const centerWorldX = (bounds.minX + bounds.maxX) / 2;
    const centerWorldY = (bounds.minY + bounds.maxY) / 2;
    setCamera(zoom, viewport.centerX - centerWorldX * zoom, viewport.centerY - centerWorldY * zoom);
    FBD.setFooterLeft('масштаб: ' + Math.round(zoom * 100) + '%');
    FBD.post({ type: 'ui:zoom', value: zoom });
    return true;
  }


  // Автовписывание при открытии проекта и после завершения изменений раскладки.
  // Во время ручного жеста камера не должна самопроизвольно перескакивать.
  let autoFitTimer = 0;
  let autoFitAttempts = 0;
  let layoutFitTimer = 0;

  function cancelScheduledFit() {
    clearTimeout(layoutFitTimer);
    layoutFitTimer = 0;
  }

  function scheduleFit(delay = 350) {
    if (FBD.studioActive) return;
    clearTimeout(layoutFitTimer);
    layoutFitTimer = setTimeout(() => {
      layoutFitTimer = 0;
      if (document.visibilityState === 'hidden') return;
      if (state.pan || state.drag || state.marquee || state.wireDrag) {
        scheduleFit(delay);
        return;
      }
      fitToWindow(true);
    }, delay);
  }

  if (typeof ResizeObserver === 'function') {
    const resizeObserver = new ResizeObserver(() => scheduleFit(350));
    resizeObserver.observe(canvasWrap);
  }

  window.addEventListener('resize', () => scheduleFit(350));
  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible') scheduleFit(180);
  });

  function autoFitAfterOpen() {
    cancelScheduledFit();
    clearTimeout(autoFitTimer);
    autoFitAttempts = 0;
    const attempt = () => {
      autoFitAttempts += 1;
      const fitted = fitToWindow(true);
      if (!fitted && autoFitAttempts < 8) autoFitTimer = setTimeout(attempt, 80);
    };
    // Даём WebView разложить схему и боковые панели после открытия.
    autoFitTimer = setTimeout(attempt, 80);
  }


  document.addEventListener('keydown', (event) => {
    if (event.key !== 'Delete') return;
    if (event.target && /INPUT|SELECT|TEXTAREA/.test(event.target.tagName)) return;

    // Узел удаляется как оболочка: блоки и провода остаются на месте.
    if (state.selected && state.selected.kind === 'group') {
      ungroupGroup(state.selected.id);
      return;
    }

    // Сначала удаляем выделенную группу, потом — одиночный провод.
    if (state.selection.length) {
      const ids = state.selection.slice();
      FBD.clearSelection();
      ids.forEach((id) => FBD.deleteBlock(id));
      FBD.renderAll();
      return;
    }
    if (!state.selected) return;
    if (state.selected.kind === 'wire') FBD.deleteWire(state.selected.index);
  });



  Object.assign(FBD, {
    renderBlocks, canvasPoint, applyCamera, setCamera, viewCenter, wireFocus, applyWireFocus, focusWires, renderWires, renderPinStatus, renderAll, selectBlock, drawingBounds, fitToWindow, scheduleFit, cancelScheduledFit, autoFitTimer, autoFitAttempts, autoFitAfterOpen, overlapIds, updateOverlaps, cardEls, groupEls, frameEls, groupPins, groupSelection, collapseGroup, expandGroup, ungroupGroup, selectGroup, setWireHitTolerance, setFitExtraZoomPercent, instanceNumber
  });
})(window.FBD = window.FBD || {});
