/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Живой монитор схемы: значения выходов блоков с платы прямо на холсте —
   включённый провод горит, выключенный гаснет, числовой получает плашку значения.
   Страница живёт на https://fbd.local/, где /api/* отдан файлам, поэтому данные
   ходят сообщениями через программу: board-poll → board-signals.
   Включает и выключает монитор программа: cmd:monitor {on}. */
(function (FBD) {
  'use strict';

  const POLL_MS = 400;
  const REPLY_MS = 2000;
  const SVG_NS = 'http://www.w3.org/2000/svg';

  let enabled = false;
  let host = '';
  let timer = 0;
  let busy = false;
  let commandBusy = false;
  let commandTimer = 0;
  let watchdog = 0;
  let downPoint = null;

  function $(id) {
    return document.getElementById(id);
  }

  // Статус монитора живёт в панели команд программы (рядом с кнопкой ▶), а не на
  // холсте: плашка статуса перекрывала провода. Отправляем state/host/count/text.
  function report(state, text, count) {
    FBD.post({
      type: 'ui:monitor',
      state: state,
      host: host || '',
      count: typeof count === 'number' ? count : 0,
      text: text || ''
    });
  }

  // ── опрос платы ────────────────────────────────────────────────────────
  function start() {
    if (enabled) return;
    enabled = true;
    document.body.classList.add('sim-mode');
    if (FBD.state) FBD.state.sim = true;
    markSwitchBlocks(true);
    report('connecting');
    schedule(0);
  }

  function stop() {
    enabled = false;
    clearTimeout(timer);
    clearTimeout(watchdog);
    clearTimeout(commandTimer);
    timer = 0;
    watchdog = 0;
    commandTimer = 0;
    busy = false;
    commandBusy = false;
    clearOverlay();
    clearSimOverlays();
    markSwitchBlocks(false);
    document.body.classList.remove('sim-mode');
    if (FBD.state) FBD.state.sim = false;
    report('off');
  }

  function schedule(delay) {
    clearTimeout(timer);
    if (!enabled) return;
    timer = setTimeout(poll, delay == null ? POLL_MS : delay);
  }

  function poll() {
    if (!enabled || busy) return;
    // Пока команда в пути, плату не дёргаем: она обслуживает один запрос за раз.
    if (commandBusy) {
      schedule(120);
      return;
    }
    busy = true;
    // Программа заберёт значения у платы и ответит сообщением board-signals.
    FBD.post({ type: 'board-poll' });
    clearTimeout(watchdog);
    watchdog = setTimeout(() => {
      if (!busy) return;
      busy = false;
      fail('программа не ответила');
      schedule();
    }, REPLY_MS);
  }

  /** Ответ программы: {type:'board-signals', ok, host, signals}. */
  function onState(answer) {
    if (!enabled) return;
    clearTimeout(watchdog);
    busy = false;
    if (answer && answer.ok && answer.signals) {
      host = answer.host || host;
      render(answer.signals);
    } else {
      fail((answer && answer.error) || 'плата не ответила');
    }
    schedule();
  }

  /** Ответ на команду с холста: {type:'board-result', ok, error}. */
  function onResult(answer) {
    if (!enabled) return;
    commandBusy = false;
    clearTimeout(commandTimer);
    if (answer && answer.ok) {
      FBD.toast('плата: команда принята', 'ok');
      schedule(0);
    } else {
      fail((answer && answer.error) || 'команда не принята');
    }
  }

  function fail(message) {
    clearOverlay();
    report('error', message);
  }

  // ── отрисовка на холсте ────────────────────────────────────────────────
  function portType(blockId, portId) {
    const block = FBD.blockById(blockId);
    if (!block) return '';
    const port = (FBD.portsOf(block, 'outputs') || []).find((item) => item.id === portId);
    return port ? String(port.type || '') : '';
  }

  function isBoolValue(type, value) {
    if (type === 'bool') return true;
    if (typeof value === 'boolean') return true;
    return type === '' && (value === 0 || value === 1);
  }

  function format(value) {
    if (typeof value === 'number') {
      // Один знак после точки: у температуры десятые — это суть (гистерезис ±1 °C).
      return Math.abs(value - Math.round(value)) < 0.001 ? String(Math.round(value)) : value.toFixed(1);
    }
    return String(value);
  }

  // ── прозрачность: значения пинов и телеметрия карточек ──────────────────
  function has(signals, key) {
    return Object.prototype.hasOwnProperty.call(signals, key);
  }

  function portDefault(type) {
    if (type === 'bool') return false;
    if (type === 'string') return '';
    if (type === 'real' || type === 'float' || type === 'int' || type === 'integer' || type === 'number') return 0;
    return '';
  }

  /** Значение входа по полному адресу «блок.порт»: с провода, иначе типовой ноль. */
  function wireInputValue(target, type, signals, wires) {
    const wire = wires.find((item) => item.to === target);
    if (wire && has(signals, wire.from)) {
      return { known: true, value: signals[wire.from] };
    }
    if (wire) {
      return { known: false, value: null };
    }
    return { known: true, value: portDefault(type), fallback: true };
  }

  /** Значение входа: с провода — сигнал источника, без провода — типовой ноль. */
  function inputValue(blockId, portId, type, signals, wires) {
    return wireInputValue(blockId + '.' + portId, type, signals, wires);
  }

  function pinText(type, value) {
    if (type === 'bool' || typeof value === 'boolean') {
      const on = value === true || value === 1 || value === '1';
      return { text: on ? '1' : '0', on: on };
    }
    if (value === null || value === undefined) return { text: '—', on: null };
    if (typeof value === 'string' && value.length > 14) {
      return { text: value.slice(0, 13) + '…', on: null };
    }
    return { text: format(value), on: null };
  }

  /** Верхний HTML-слой для значений у чипа и границы свёрнутого узла.
   *  Он лежит внутри .canvas (едет и масштабируется с блоком), но выше .wires (z 2):
   *  иначе линии проводов рисовались бы поверх наружных пилюль. */
  function monitorExtLayer() {
    let host = document.getElementById('monitorExt');
    if (!host) {
      host = document.createElement('div');
      host.id = 'monitorExt';
      host.className = 'monitor-ext-layer';
      FBD.el.canvas.appendChild(host);
    }
    return host;
  }

  /** Поставить наружную пилюлю у левого/правого контакта блока в мировых координатах. */
  function placeExternalPin(label, dot, blockEl, dir) {
    const canvasRect = FBD.el.canvas.getBoundingClientRect();
    const blockRect = blockEl.getBoundingClientRect();
    const dotRect = dot.getBoundingClientRect();
    const zoom = FBD.state.zoom || 1;
    const top = (dotRect.top + dotRect.height / 2 - canvasRect.top) / zoom;
    let left;
    if (dir === 'out') {
      left = (blockRect.right - canvasRect.left) / zoom + 4;
      label.style.transform = 'translateY(-50%)';
    } else {
      left = (blockRect.left - canvasRect.left) / zoom - 4;
      label.style.transform = 'translate(-100%, -50%)';
    }
    label.style.left = left + 'px';
    label.style.top = top + 'px';
  }

  function renderPins(signals, wires) {
    const extHost = monitorExtLayer();
    document.querySelectorAll('.fbd-port').forEach((dot) => {
      const blockId = dot.getAttribute('data-block');
      const portId = dot.getAttribute('data-port');
      const dir = dot.getAttribute('data-dir');
      const type = dot.getAttribute('data-type') || '';
      const block = FBD.blockById(blockId);
      const group = block ? null : (typeof FBD.groupById === 'function' ? FBD.groupById(blockId) : null);
      // Свёрнутый узел — тоже карточка: его контакты ведут к реальным точкам схемы.
      // Показываем на границе то же значение, что у внутреннего порта: вход — с провода,
      // выход — из сигналов внутреннего источника. Внутренние блоки здесь не видны.
      if (!block && (!group || group.collapsed === false)) return;

      let result;
      if (group) {
        const raw = String(portId || '');
        const split = raw.indexOf(':');
        const realKey = split >= 0 ? raw.slice(split + 1) : '';
        if (!realKey) return;
        if (dir === 'out') {
          result = has(signals, realKey) ? { known: true, value: signals[realKey] } : { known: false, value: null };
        } else {
          result = wireInputValue(realKey, type, signals, wires);
        }
      } else if (dir === 'out') {
        const key = blockId + '.' + portId;
        result = has(signals, key) ? { known: true, value: signals[key] } : { known: false, value: null };
      } else {
        result = inputValue(blockId, portId, type, signals, wires);
      }

      const rawType = String(type || '').toLowerCase().replace(/[^a-z0-9_-]+/g, '');
      const typeClass = rawType ? ' t-' + rawType : '';
      let text = '—';
      let cls = 'mon-pin' + typeClass;
      let title = group ? 'значение на границе узла' : 'живое значение';
      if (!result.known) {
        cls += ' unknown';
      } else {
        const shown = pinText(type, result.value);
        text = shown.text;
        if (shown.on === true) cls += ' on';
        else if (shown.on === false) cls += ' off';
        else if (shown.text === '—') cls += ' unknown';
        if (result.fallback) title = 'вход не подключён — значение по умолчанию';
        if (text !== '—' && (type === 'string' || typeof result.value === 'string')) title += ' · ' + result.value;
      }

      const chip = dot.closest('.fbd-chip');
      const groupRow = dot.closest('.group-port');
      const owner = chip || (groupRow ? groupRow.closest('.fbd-group') : null);
      let label;
      if (owner) {
        // Чип и свёрнутый узел не растягиваем: значение — отдельная плашка сверху
        // у контакта, вне потока карточки.
        label = document.createElement('span');
        label.className = cls + ' mon-ext';
        extHost.appendChild(label);
        placeExternalPin(label, dot, owner, dir);
      } else {
        const row = dot.closest('.port-row') || dot.parentElement;
        if (!row) return;
        label = row.querySelector('.mon-pin');
        if (!label) {
          label = document.createElement('span');
          label.className = 'mon-pin';
          row.appendChild(label);
        }
        label.className = cls;
      }
      label.textContent = text;
      label.title = title;
    });
  }

  function telemetryText(block, signals, wires) {
    const id = block.id;
    const params = block.params || {};
    const bin = (key) => (has(signals, key) ? (signals[key] ? '1' : '0') : '—');
    const num = (key) => (has(signals, key) ? format(signals[key]) : '—');
    const key = String(params.key || params.targetKey || '');

    switch (block.passport) {
      case 'net.wifi': {
        const sta = has(signals, id + '.staConnected') ? !!signals[id + '.staConnected'] : null;
        const ap = has(signals, id + '.apActive') ? !!signals[id + '.apActive'] : false;
        const mode = ap ? 'AP' : sta ? 'STA' : '—';
        const ip = has(signals, id + '.ip') ? signals[id + '.ip'] : '—';
        return 'режим ' + mode + ' · ' + (sta ? 'подключено 1' : 'подключено 0') +
          ' · ' + ip + ' · ' + String(params.hostname || '—');
      }
      case 'logic.constant':
        return 'уставка ' + format(params.value == null ? 0 : Number(params.value)) +
          ' · выход ' + num(id + '.value');
      case 'logic.keybase':
        return 'ключей ' + num(id + '.count') + ' / ' + format(params.capacity == null ? 64 : Number(params.capacity)) +
          ' · доступ ' + bin(id + '.allowed') + ' · обучение ' + bin(id + '.learn');
      case 'hmi.web_button':
        return 'ключ ' + (key || '—') + ' · импульс · выход ' + bin(id + '.value');
      case 'hmi.web_switch':
        return 'ключ ' + (key || '—') + ' · переключатель · ' + bin(id + '.value');
      case 'hmi.web_slider':
      case 'hmi.web_number':
        return 'ключ ' + (key || '—') + ' · уставка ' + num(id + '.number');
      case 'logic.ctu': {
        const cv = num(id + '.cv');
        const q = bin(id + '.q');
        return 'CV ' + cv + ' / PV ' + format(params.pv == null ? 0 : Number(params.pv)) + ' · q ' + q;
      }
      case 'hmi.web_indicator': {
        const active = inputValue(id, 'active', 'bool', signals, wires);
        const on = active.known ? (active.value === true || active.value === 1) : false;
        return 'ключ ' + (key || '—') + ' · ' + (on ? 'ВКЛ' : 'ВЫКЛ') + ' (' + (on ? '1' : '0') + ')';
      }
      case 'hmi.web_display': {
        const value = inputValue(id, 'value', 'real', signals, wires);
        const text = inputValue(id, 'text', 'string', signals, wires);
        let shown;
        if (text.known && !text.fallback && String(text.value).length > 0) shown = text.value;
        else if (value.known && !value.fallback) shown = format(value.value);
        else shown = String(params.default == null || params.default === '' ? '—' : params.default);
        return 'ключ ' + (key || '—') + ' · ' + shown;
      }
      default:
        return '';
    }
  }

  function renderTelemetry(signals, wires) {
    let added = false;
    document.querySelectorAll('.fbd-block').forEach((card) => {
      // Чип — миниатюра для профи: внутри только имя и порты, без телеметрии.
      // Иначе строка «ключ …» добавляется в карточку 100 px и растягивает её.
      if (card.classList.contains('fbd-chip')) return;
      const block = FBD.blockById(card.getAttribute('data-id'));
      if (!block) return;
      const text = telemetryText(block, signals, wires);
      if (!text) return;

      let line = card.querySelector('.mon-telemetry');
      if (!line) {
        line = document.createElement('div');
        line.className = 'mon-telemetry';
        card.appendChild(line);
        added = true;
      }
      line.textContent = text;
    });

    // Карточки выросли — провода пересчитываем один раз, когда появились плашки.
    if (added && FBD.renderWires) FBD.renderWires();
  }

  function clearSimOverlays() {
    document.querySelectorAll('.mon-pin').forEach((el) => el.remove());
    document.querySelectorAll('.mon-telemetry').forEach((el) => el.remove());
    const extHost = document.getElementById('monitorExt');
    if (extHost) extHost.innerHTML = '';
    if (FBD.renderWires) FBD.renderWires();
  }

  function render(fresh) {
    const signals = fresh || {};
    const wires = (FBD.state.scheme && FBD.state.scheme.wires) || [];
    const paths = FBD.el.wiresSvg.querySelectorAll('path[data-wire]');
    const layer = $('monitorLayer');
    if (layer) layer.innerHTML = '';
    monitorExtLayer().innerHTML = '';

    // Считаем именно СИГНАЛЫ, а не провода: один выход часто разветвляется
    // (mux → web и mux → hyst), и «N сигналов» не должно завышаться.
    const seen = new Set();
    const badges = [];

    paths.forEach((path) => {
      path.classList.remove('mon-on', 'mon-off', 'mon-num', 'mon-str');
      const index = Number(path.getAttribute('data-wire'));
      const wire = wires[index];
      if (!wire) return;

      const key = String(wire.from || '');
      if (!Object.prototype.hasOwnProperty.call(signals, key)) return;
      seen.add(key);

      const dot = key.indexOf('.');
      const blockId = dot > 0 ? key.slice(0, dot) : key;
      const portId = dot > 0 ? key.slice(dot + 1) : '';
      const value = signals[key];

      // null — «значения нет» (NAN в прошивке, датчик недоступен): провод не красим
      // и плашку не рисуем, чтобы не показывать ложный ноль/«выключено».
      if (value === null || value === undefined || value === '') return;

      const wireType = portType(blockId, portId);
      if (isBoolValue(wireType, value)) {
        const on = value === true || value === 1 || value === '1';
        path.classList.add(on ? 'mon-on' : 'mon-off');
        return;
      }

      path.classList.add('mon-num');
      if (wireType === 'string') path.classList.add('mon-str');
      badges.push({ path, text: format(value) });
    });

    badges.forEach((item) => drawBadge(layer, item.path, item.text));
    renderPins(signals, wires);
    renderTelemetry(signals, wires);
    report('live', '', seen.size);
  }

  /** Плашка значения у середины провода: rect + text, мышь не перехватывают. */
  function drawBadge(layer, path, text) {
    if (!layer || !text) return;
    let point = null;
    try {
      const length = path.getTotalLength();
      if (!length) return;
      point = path.getPointAtLength(length / 2);
    } catch (e) {
      return;
    }

    const label = text.length > 15 ? text.slice(0, 14) + '…' : text;
    const width = Math.max(28, 10 + label.length * 7);
    const height = 18;

    const group = document.createElementNS(SVG_NS, 'g');
    group.setAttribute('transform', 'translate(' + (point.x - width / 2) + ',' + (point.y - height / 2) + ')');

    const box = document.createElementNS(SVG_NS, 'rect');
    box.setAttribute('class', 'mb-box');
    box.setAttribute('width', String(width));
    box.setAttribute('height', String(height));
    box.setAttribute('rx', '6');

    const caption = document.createElementNS(SVG_NS, 'text');
    caption.setAttribute('class', 'mb-text');
    caption.setAttribute('x', String(width / 2));
    caption.setAttribute('y', String(height / 2));
    caption.textContent = label;

    group.append(box, caption);
    layer.appendChild(group);
  }

  function clearOverlay() {
    const layer = $('monitorLayer');
    if (layer) layer.innerHTML = '';
    const extHost = document.getElementById('monitorExt');
    if (extHost) extHost.innerHTML = '';
    FBD.el.wiresSvg.querySelectorAll('path[data-wire]').forEach((path) => {
      path.classList.remove('mon-on', 'mon-off', 'mon-num', 'mon-str');
    });
  }

  function markSwitchBlocks(on) {
    FBD.el.blocksEl.querySelectorAll('.fbd-block').forEach((card) => {
      const block = FBD.blockById(card.getAttribute('data-id'));
      const isSwitch = !!block && block.passport === 'hmi.web_switch';
      card.classList.toggle('mon-switch', !!on && isSwitch);
    });
  }

  // ── переключатель с холста ─────────────────────────────────────────────
  // «Пуск» живёт в схеме отдельным блоком: короткий клик по карточке под
  // монитором отправляет на плату ту же команду, что и кнопка на пульте.
  // Слушаем window, а не карточку: первый клик по невыделенному блоку
  // перерисовывает холст, и pointerup приходит уже на снятый со страницы узел.
  window.addEventListener('pointerdown', (event) => {
    const card = event.target && event.target.closest ? event.target.closest('.fbd-block') : null;
    if (!card || event.target.closest('.del') || event.target.closest('[data-note-action]')
      || event.target.closest('.fbd-port')) {
      downPoint = null;
      return;
    }

    downPoint = { x: event.clientX, y: event.clientY, id: card.getAttribute('data-id') };
  }, true);

  window.addEventListener('pointerup', (event) => {
    const start = downPoint;
    downPoint = null;
    if (!enabled || !start || !start.id || event.button !== 0) return;
    if (Math.hypot(event.clientX - start.x, event.clientY - start.y) > 4) return;

    const block = FBD.blockById(start.id);
    if (!block || block.passport !== 'hmi.web_switch') return;
    sendToggle(block);
  }, true);

  function sendToggle(block) {
    const message = { type: 'board-command', action: 'websw_toggle' };
    const key = String((block.params && block.params.key) || '');
    if (key) message.key = key;
    commandBusy = true;
    clearTimeout(commandTimer);
    commandTimer = setTimeout(() => {
      if (!commandBusy) return;
      commandBusy = false;
      fail('плата не ответила на команду');
    }, 3500);
    FBD.post(message);
  }

  FBD.monitor = {
    set(on) {
      if (on) {
        start();
      } else {
        stop();
      }
    },
    isOn: () => enabled,
    host: () => host,
    start,
    stop,
    onState,
    onResult,
    refresh: () => schedule(0)
  };
})(window.FBD = window.FBD || {});
