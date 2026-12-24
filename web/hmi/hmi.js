
/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Рантайм панели оператора. Один и тот же файл работает и на ПК (пульт в программе),
   и на ESP32 из LittleFS: панель берётся из panel.json рядом со страницей, виджеты —
   обычные файлы widgets/<id>/widget.html, данные — из API. Контракт сообщений как у
   старшего брата: панель → виджет {source:'sia-scene', type:'values'},
   виджет → панель {source:'sia-widget', type:'action'}. */
(function () {
  'use strict';

  // На ПК пульт живёт под /hmi/, у устройства — в корне LittleFS.
  var API = window.__HMI_API || (window.location.pathname.indexOf('/hmi/') === 0 ? '/api/hmi' : '/api');
  var PANEL_URL = window.__HMI_PANEL || 'panel.json';
  var MODE_KEY = 'sia-hmi-mode';
  var THEME_KEY = 'sia-hmi-theme';
  var THEMES = [
    { id: 'luma-1', label: 'LUMA-1' },
    { id: 'vectra-9', label: 'VECTRA-9' },
    { id: 'kiber-7', label: 'KIBER-7' },
    { id: 'qubit-11', label: 'QUBIT-11' }
  ];
  var MODE = 'auto';
  // ESP32 однопоточный: одного запроса состояния в секунду достаточно для
  // показаний и медленный ответ не копит соединения. Важно: 2-секундный опрос
  // случайно попадал в одну и ту же фазу мигания двоеточия (период 1 с вкл /
  // 1 с выкл) и на удалённом пульте время казалось неподвижным. 1 с видит обе
  // фазы: двоеточие на пульте действительно мигает, как на матрице.
  var POLL_MS = 1000;

  var URL_MODE = '';
  var CASE_ID = '';
  (function () {
    var query = String(window.location.search || '').replace(/^\?/, '');
    query.split('&').forEach(function (pair) {
      if (!pair) { return; }
      var cut = pair.indexOf('=');
      var name = cut >= 0 ? pair.slice(0, cut) : pair;
      var value = cut >= 0 ? pair.slice(cut + 1) : '';
      try { value = decodeURIComponent(value.replace(/\+/g, ' ')); } catch (e) { }
      if (name === 'mode') { URL_MODE = value; }
      if (name === 'case') { CASE_ID = value; }
    });
  })();

  function modeStorageKey() { return CASE_ID ? MODE_KEY + ':' + CASE_ID : MODE_KEY; }
  function themeStorageKey() { return CASE_ID ? THEME_KEY + ':' + CASE_ID : THEME_KEY; }

  function isStandardTheme(id) {
    for (var i = 0; i < THEMES.length; i++) { if (THEMES[i].id === id) { return true; } }
    return false;
  }

  function readSavedTheme() {
    try {
      var id = localStorage.getItem(themeStorageKey()) || '';
      return isStandardTheme(id) ? id : '';
    } catch (e) { return ''; }
  }

  function projectTheme() {
    var id = panel && panel.appearance && panel.appearance.theme;
    return isStandardTheme(id) ? id : '';
  }

  // Приоритет: выбор оператора на этом устройстве → тема проекта →
  // старая аудиторная тема страницы → QUBIT-11. Выбор оператора не пишется
  // в panel.json и не отправляется на плату: это только оформление экрана.
  function currentStandardTheme() {
    if (savedTheme) { return savedTheme; }
    var project = projectTheme();
    if (project) { return project; }
    return pageAudienceTheme() ? '' : 'qubit-11';
  }

  function paintRootTheme() {
    var root = document.documentElement;
    activeTheme = currentStandardTheme();
    var visual = activeTheme || pageAudienceTheme();
    if (activeTheme) { root.setAttribute('data-hmi-theme', activeTheme); }
    else { root.removeAttribute('data-hmi-theme'); }
    if (visual) { root.setAttribute('data-hmi-audience', visual); }
    else { root.removeAttribute('data-hmi-audience'); }
  }

  function applyCurrentTheme(forcePush) {
    paintRootTheme();
    Object.keys(boxes).forEach(function (id) {
      var entry = boxes[id];
      try { themeFrame(entry.frame.contentDocument, entry.frame); } catch (e) {}
      if (forcePush) { pushValues(id, true); }
    });
  }

  function chooseTheme(id) {
    if (!isStandardTheme(id)) { return; }
    savedTheme = id;
    try { localStorage.setItem(themeStorageKey(), id); } catch (e) {}
    lastSent = {};
    applyCurrentTheme(true);
  }

  // ── Экраны устройства ────────────────────────────────────────────────────
  var PRESET_URL = window.__HMI_PRESETS || 'screen-presets.json';
  var FALLBACK_PRESETS = [
    { id: 'tablet', label: 'Планшет', width: 1024, height: 700, fit: true },
    { id: 'phone', label: 'Смартфон', width: 390, height: 844, fit: false },
    { id: 'square', label: 'Квадрат 480×480', width: 480, height: 480, fit: true, noScroll: true }
  ];
  var PRESETS = FALLBACK_PRESETS.slice();
  var MODES = {};
  var CURRENT = PRESETS[0];

  function applyPresetList(list) {
    var clean = [];
    (list || []).forEach(function (raw) {
      if (!raw) { return; }
      var id = typeof raw.id === 'string' ? raw.id : '';
      var width = Number(raw.width);
      var height = Number(raw.height);
      if (!id || !(width > 0) || !(height > 0)) { return; }
      for (var i = 0; i < clean.length; i++) { if (clean[i].id === id) { return; } }
      clean.push({
        id: id,
        label: raw.label || id,
        width: Math.round(width),
        height: Math.round(height),
        fit: raw.fit !== false,
        noScroll: raw.noScroll === true
      });
    });
    if (!clean.length) { return PRESETS; }
    PRESETS = clean;
    MODES = {};
    PRESETS.forEach(function (preset) { MODES[preset.id] = preset; });
    return PRESETS;
  }

  applyPresetList(FALLBACK_PRESETS);

  function loadPresets() {
    if (typeof fetch !== 'function') { return Promise.resolve(PRESETS); }
    return fetch(PRESET_URL, { cache: 'no-store' })
      .then(function (response) { return response.ok ? response.json() : null; })
      .then(function (data) {
        if (data && data.presets && data.presets.length) { applyPresetList(data.presets); }
        return PRESETS;
      })
      .catch(function () { return PRESETS; });
  }

  function presetOf(id) {
    return MODES[id] || MODES.tablet || PRESETS[0] || { id: 'auto', label: 'Авто', width: 1024, height: 700, fit: true };
  }

  var SELF_MASKED = { wifi_setup: true };

  var LANG = (typeof window.SIA_LANG === 'string' ? window.SIA_LANG : 'ru');
  var TXT = {
    ru: {
      sim: '▶ Симуляция',
      stop: '■ Остановить',
      c1: 'Симуляция запускается только на обесточенной силовой линии.\n\nНасосы, ТЭНы, клапаны и приводы физически отключены от питания?',
      c2: 'Подтвердите ещё раз: включить режим симуляции?\n\nПлата продолжит работать, но на экранах появится прозрачность схемы.',
      pin: 'Введите ПИН-код симуляции этого проекта:',
      badPin: 'ПИН-код неверный — симуляция не запущена.',
      fail: 'Плата не включила симуляцию. Проверьте связь и повторите.'
    },
    en: {
      sim: '▶ Simulation',
      stop: '■ Stop',
      c1: 'Simulation starts only with the power line de-energized.\n\nAre pumps, heaters, valves and drives physically disconnected from power?',
      c2: 'Confirm once more: enable simulation mode?\n\nThe board keeps running, but the screens show scheme transparency.',
      pin: 'Enter the simulation PIN for this project:',
      badPin: 'Wrong PIN — simulation was not started.',
      fail: 'The board did not start simulation. Check the connection and try again.'
    },
    zh: {
      sim: '▶ 仿真',
      stop: '■ 停止',
      c1: '只有在动力线路已断电时才能启动仿真。\n\n泵、加热器、阀门和驱动器是否已物理断开电源？',
      c2: '再次确认：启用仿真模式？\n\n控制器继续运行，屏幕上会显示方案透明层。',
      pin: '请输入该项目的仿真 PIN 码：',
      badPin: 'PIN 码错误，仿真未启动。',
      fail: '控制器未启动仿真，请检查连接后重试。'
    }
  };
  var T = TXT[LANG] || TXT.ru;

  var panel = null;
  var state = null;
  var boxes = {};
  var timer = 0;
  var lastSent = {};
  var simActive = false;
  var activePageId = '';
  var savedTheme = '';
  var activeTheme = '';
  var quietUntil = 0;

  function api(url, options) {
    return fetch(url, Object.assign({ cache: 'no-store' }, options || {}))
      .then(function (response) { return response.ok ? response.json() : null; })
      .catch(function () { return null; });
  }

  function widgetKey(widget) {
    var props = (widget && widget.props) || {};
    return String(props.targetKey || props.bind || '');
  }

  function pageItems() {
    if (!panel || !panel.pages) { return ''; }
    var order = Array.isArray(panel.pageOrder) ? panel.pageOrder : Object.keys(panel.pages);
    return order.map(function (id) {
      var page = panel.pages[id];
      return page ? (id + ':' + (page.name || id)) : null;
    }).filter(Boolean).join('|');
  }

  function applySim(on) {
    simActive = !!on;
    document.body.classList.toggle('sim', simActive);
    var button = document.getElementById('simBtn');
    if (button) {
      button.classList.toggle('on', simActive);
      button.textContent = simActive ? T.stop : T.sim;
    }
    Object.keys(boxes).forEach(function (id) {
      var entry = boxes[id];
      var key = widgetKey(entry.def);
      var badge = entry.box.querySelector('.hmi-key');
      if (!key) {
        if (badge) { badge.remove(); }
        return;
      }

      if (!badge) {
        badge = document.createElement('div');
        badge.className = 'hmi-key';
        entry.box.appendChild(badge);
      }
      badge.textContent = key;
    });
  }

  function postSimulation(on, pin) {
    var query = '?on=' + (on ? '1' : '0') + '&source=human' + (pin ? '&pin=' + encodeURIComponent(pin) : '');
    return fetch(API + '/simulation' + query, { method: 'POST' })
      .then(function (response) {
        return response.json().catch(function () { return {}; }).then(function (data) {
          return { ok: response.ok, data: data || {} };
        });
      })
      .catch(function () { return { ok: false, data: {} }; });
  }

  function startSimulation() {
    if (!confirm(T.c1)) { return; }
    if (!confirm(T.c2)) { return; }

    postSimulation(true).then(function (result) {
      if (result.ok) {
        applySim(true);
        poll();
        return;
      }

      if (result.data && result.data.error === 'pin') {
        var pin = prompt(T.pin);
        if (pin == null) { return; }
        postSimulation(true, pin).then(function (second) {
          if (second.ok) {
            applySim(true);
            poll();
          } else {
            alert(second.data && second.data.error === 'pin' ? T.badPin : T.fail);
          }
        });
        return;
      }

      alert(T.fail);
    });
  }

  function stopSimulation() {
    postSimulation(false).then(function (result) {
      if (result.ok) {
        applySim(false);
        poll();
      }
    });
  }

  function bindSimulationButton() {
    var button = document.getElementById('simBtn');
    if (!button) { return; }
    button.addEventListener('click', function () {
      if (simActive) { stopSimulation(); } else { startSimulation(); }
    });
  }

  function stageHeight() {
    var max = 0;
    Object.keys(boxes).forEach(function (id) {
      var box = boxes[id].box;
      max = Math.max(max, box.offsetTop + box.offsetHeight);
    });
    var height = max + (CURRENT.noScroll ? 12 : 24);
    if (CURRENT.noScroll && CURRENT.height > 0) { height = Math.min(height, CURRENT.height); }
    return height;
  }

  function addWidget(widget) {
    var layouts = (widget.layout || {});
    var layout = layouts[CURRENT.id];
    if (!layout) {
      for (var i = 0; i < PRESETS.length; i++) {
        if (layouts[PRESETS[i].id]) { layout = layouts[PRESETS[i].id]; break; }
      }
    }
    if (!layout) {
      var keys = Object.keys(layouts);
      if (keys.length) { layout = layouts[keys[0]]; }
    }
    if (!layout) { layout = { x: 10, y: 10, w: 300, h: 100 }; }

    var box = document.createElement('div');
    box.className = 'box';
    box.setAttribute('data-key', widgetKey(widget));
    box.style.left = layout.x + 'px';
    box.style.top = layout.y + 'px';
    box.style.width = layout.w + 'px';
    box.style.height = layout.h + 'px';
    if (widget.type === 'nav_button') {
      var layer = Number((widget.props || {}).z);
      box.style.zIndex = String(isFinite(layer) && layer > 0 ? layer : 50);
    }

    var frame = document.createElement('iframe');
    frame.className = 'widget';
    frame.setAttribute('scrolling', 'no');
    frame.setAttribute('allowtransparency', 'true');
    frame.style.background = 'transparent';
    // Кадр показываем только после применения темы: иначе виджет на долю
    // секунды успевает блеснуть своей запасной тёмной палитрой.
    frame.style.visibility = 'hidden';
    // Версия в адресе кадра: после обновления прошивки браузер не должен
    // подставить старые widget.html/widget.css/widget.js из своего кэша.
    frame.src = 'widgets/' + widget.type + '/widget.html?v=20261225a';
    frame.addEventListener('load', function () {
      var shown = false;
      function showThemedFrame() {
        if (shown) { return; }
        shown = true;
        var readyToShow = boxes[widget.id];
        if (readyToShow) { readyToShow.themed = true; }
        entryReady(widget.id);
        frame.style.visibility = '';
      }
      try {
        var doc = frame.contentDocument;
        if (doc && doc.documentElement) {
          doc.documentElement.style.background = 'transparent';
          // Событие load самого виджета ещё не значит, что CSS темы,
          // вставленный в его документ, уже загружен и применён. Ждём его.
          themeFrame(doc, frame, showThemedFrame);
        }
        if (doc && doc.body) {
          doc.body.style.background = 'transparent';
        }
        if (!doc || !doc.documentElement) { showThemedFrame(); }
      } catch (e) {
        /* Чужой документ не разобрать, но пустым/невидимым виджет не оставляем. */
        showThemedFrame();
      }
    });

    box.appendChild(frame);
    document.getElementById('stage').appendChild(box);

    if (widget.props && widget.props.sensitive && !SELF_MASKED[widget.type]) {
      box.classList.add('sensitive');
      box.addEventListener('click', function () { revealOne(box); });
    }

    boxes[widget.id] = { def: widget, box: box, frame: frame, ready: false, themed: false };
  }

  // Старая тема аудитории — свойство страницы panel.json (pages.<id>.theme).
  // Новый выбор оператора хранится отдельно и имеет приоритет выше неё.
  function pageAudienceTheme() {
    var pages = (panel && panel.pages) || {};
    var page = pages[activePageId] || pages[Object.keys(pages)[0]] || {};
    var theme = String(page.theme || '');
    return /^[a-z0-9-]+$/.test(theme) ? theme : '';
  }

  function themeFrame(doc, frame, onReady) {
    if (!doc || !doc.documentElement) {
      if (typeof onReady === 'function') { onReady(); }
      return;
    }
    var notified = false;
    function ready() {
      if (notified) { return; }
      notified = true;
      if (typeof onReady === 'function') { onReady(); }
    }
    var theme = activeTheme || pageAudienceTheme();
    var link = doc.getElementById('sia-audience-style');
    if (activeTheme) { doc.documentElement.setAttribute('data-hmi-theme', activeTheme); }
    else { doc.documentElement.removeAttribute('data-hmi-theme'); }
    if (!theme) {
      doc.documentElement.removeAttribute('data-hmi-audience');
      if (link && link.parentNode) { link.parentNode.removeChild(link); }
      ready();
      return;
    }
    doc.documentElement.setAttribute('data-hmi-audience', theme);
    function loaded() {
      if (!link || !link.sheet) { return false; }
      try { return !!(link.sheet.cssRules && link.sheet.cssRules.length > 0); }
      catch (e) { return true; }
    }
    if (!link) {
      link = doc.createElement('link');
      link.id = 'sia-audience-style';
      link.rel = 'stylesheet';
      // Слушатели ставим до href: загрузка может завершиться мгновенно из кэша.
      link.addEventListener('load', ready);
      link.addEventListener('error', ready);
      // От /hmi/widgets/<тип>/widget.html на ПК и /widgets/<тип>/widget.html
      // на плате — в обоих случаях это файл рядом со страницей пульта.
      link.setAttribute('href', '../../hmi-audience.css?v=20261224a');
      (doc.head || doc.documentElement).appendChild(link);
      return;
    }
    if (loaded()) {
      ready();
    } else {
      link.addEventListener('load', ready);
      link.addEventListener('error', ready);
    }
  }

  function revealOne(box) {
    box.classList.add('revealed');
    clearTimeout(box.__hide);
    box.__hide = setTimeout(function () { box.classList.remove('revealed'); }, 6000);
  }

  function bindEye() {
    var any = Object.keys(boxes).some(function (id) {
      return boxes[id].box.classList.contains('sensitive');
    });
    if (!any) { return; }
    var eye = document.createElement('button');
    eye.id = 'eye';
    eye.type = 'button';
    eye.textContent = '👁';
    eye.title = 'Показать или скрыть сетевые значения';
    eye.addEventListener('click', function () {
      document.body.classList.toggle('show-sensitive');
    });
    document.body.appendChild(eye);
  }

  function entryReady(id) {
    lastSent[id] = null;
    var entry = boxes[id];
    if (!entry) { return; }
    entry.ready = true;
    pushValues(id, true);
    [350, 900, 1800, 3000].forEach(function (delay) {
      setTimeout(function () { pushValues(id, true); }, delay);
    });
  }

  // Значения для виджета: его props плюс то, что даёт текущее состояние устройства.
  function valuesFor(widget) {
    var values = Object.assign({}, widget.props || {});
    var visualTheme = activeTheme || pageAudienceTheme();
    values.themeAppearance = (visualTheme === 'qubit-11' || visualTheme === 'vectra-9' || visualTheme === 'cockpit')
      ? 'dark' : 'light';

    if (widget.type === 'tab_menu' || widget.type === 'settings_menu') {
      values.items = pageItems();
      values.active = activePageId;
    }

    if (widget.type === 'web_header') {
      values.title = (widget.props && widget.props.title) || (panel && panel.name) || 'Пульт';
      values.status = (widget.props && widget.props.status) || '';
      values.alarm = !!(widget.props && widget.props.alarm);
      values.mode = activeMode();
      values.modes = screenModes();
      values.lang = LANG;
      values.showClock = !widget.props || widget.props.showClock !== false;
      values.showModes = !widget.props || widget.props.showModes !== false;
      values.showSim = !widget.props || widget.props.showSim !== false;
    }
    if (widget.type === 'theme_switch') {
      values.title = (widget.props && widget.props.title) || 'Тема оформления';
      values.theme = activeTheme || '';
      values.themes = THEMES.map(function (theme) { return { id: theme.id, label: theme.label }; });
      values.lang = LANG;
    }

    var st = state;
    if (!st) { return values; }

    var key = widget.props && widget.props.bind ? String(widget.props.bind) : '';
    function read(demoValue) {
      if (key) { return Object.prototype.hasOwnProperty.call(st, key) ? st[key] : demoValue; }
      return demoValue;
    }

    switch (widget.type) {
      case 'temperature_big':
      case 'thermometer':
      case 'gauge_bar':
      case 'value_meter':
      case 'info_value':
      case 'pressure_dial':
      case 'pressure_led':
      case 'pressure_arc':
      case 'pressure_vacuum':
        values.value = read((widget.props || {}).value);
        // Время этапа приходит с платы числом секунд. Для info_value с
        // format:"time" показываем его как ММ:СС, а не сырые секунды.
        if (widget.type === 'info_value' && (widget.props || {}).format === 'time'
            && values.value != null && isFinite(Number(values.value))) {
          var totalSec = Math.max(0, Math.floor(Number(values.value)));
          var minPart = Math.floor(totalSec / 60);
          var secPart = totalSec % 60;
          values.value = (minPart < 10 ? '0' : '') + minPart + ':' + (secPart < 10 ? '0' : '') + secPart;
        }
        if (values.unit == null) {
          values.unit = widget.type.indexOf('pressure') === 0 ? 'бар'
            : widget.type === 'info_value' ? '' : '°C';
        }
        if (widget.type === 'temperature_big') {
          // Нагреватель — необязательный булев сигнал: по нему карточка
          // меняет цвет рамки, чтобы тепло было видно даже без чтения чисел.
          var heatingValue = st.heater;
          values.heating = heatingValue === true || heatingValue === 1
            || heatingValue === '1' || heatingValue === 'true';
        }
        break;
      case 'trend_chart': {
        var trendProps = widget.props || {};
        var trendValue = Number(read(trendProps.value));
        values.value = isFinite(trendValue) ? trendValue : null;
        var refKey = trendProps.referenceKey ? String(trendProps.referenceKey) : '';
        var refValue = refKey && Object.prototype.hasOwnProperty.call(st, refKey)
          ? Number(st[refKey]) : NaN;
        values.reference = isFinite(refValue) ? refValue : null;
        var heatKey = trendProps.heatingKey ? String(trendProps.heatingKey) : '';
        var heatValue = heatKey ? st[heatKey] : false;
        values.heating = heatValue === true || heatValue === 1
          || heatValue === '1' || heatValue === 'true';
        break;
      }
      case 'status_lamp':
        values.on = !!read((widget.props || {}).on);
        break;
      case 'matrix_64x8': {
        var matrixText = read((widget.props || {}).text || "--:--:--");
        values.text = matrixText == null ? "--:--:--" : String(matrixText);
        break;
      }
      case 'number_field':
        values.value = Number(read((widget.props || {}).value)) || 0;
        break;
      case 'step_timeline':
        values.active = read((widget.props || {}).active);
        values.fault = !!(widget.props || {}).fault;
        break;
      case 'mode_selector':
        values.value = read((widget.props || {}).value);
        break;
      case 'hmi_table': {
        var tableSrc = String((widget.props && widget.props.source) || '');
        var tableRows = [];
        if (tableSrc === 'log') {
          tableRows = Array.isArray(st.log) ? st.log : [];
        } else if (tableSrc === 'queue') {
          tableRows = Array.isArray(st.queue) ? st.queue : [];
        } else if (tableSrc === 'presets') {
          tableRows = Array.isArray(st.presets) ? st.presets : [];
        } else if (key) {
          var tableValue = st[key];
          if (Array.isArray(tableValue)) {
            tableRows = tableValue;
          } else if (typeof tableValue === 'string' && tableValue.length) {
            try {
              var parsedRows = JSON.parse(tableValue);
              if (Array.isArray(parsedRows)) { tableRows = parsedRows; }
            } catch (error) { tableRows = []; }
          }
        }
        values.rows = tableRows;
        break;
      }
      case 'hmi_list':
        values.kind = widget.props && widget.props.kind ? String(widget.props.kind) : 'events';
        values.limit = Number((widget.props && widget.props.limit) || 0) || 0;
        var people = (widget.props && widget.props.people) || {};
        values.people = people;
        var entries = Array.isArray(st.log) ? st.log : [];
        values.log = entries.map(function (entry) {
          var who = entry && entry.key != null ? people[String(entry.key)] : '';
          var mapped = { time: entry.time, level: entry.level, text: entry.text, key: entry.key };
          if (who) { mapped.text = entry.text + ' · ' + who; }
          return mapped;
        });
        break;
      case 'progress_bar':
        values.value = Number(read((widget.props || {}).value)) || 0;
        if (values.max == null) { values.max = 100; }
        if (values.unit == null) { values.unit = '%'; }
        break;
      case 'slider_control':
        values.value = read((widget.props || {}).value);
        break;
      case 'action_button':
        var act = (widget.props && widget.props.action) || '';
        var target = widget.props && widget.props.targetKey;
        var on = target && Object.prototype.hasOwnProperty.call(st, target) ? !!st[target] : false;
        if (act === 'toggle' || act === 'websw_toggle') {
          var toggleLabels = widget.props && widget.props.toggleLabels;
          values.label = Array.isArray(toggleLabels) && toggleLabels.length === 2
            ? (on ? String(toggleLabels[1]) : String(toggleLabels[0]))
            : (on ? 'СТОП' : 'ПУСК');
          values.kind = on ? 'warm' : 'ghost';
        }
        break;
      case 'web_header': {
        var headerKey = (widget.props && widget.props.bind) ? String(widget.props.bind) : '';
        var header = headerKey && st[headerKey] && typeof st[headerKey] === 'object' ? st[headerKey] : {};
        values.title = header.title || widget.props.title || (panel && panel.name) || 'Пульт';
        values.status = header.status || widget.props.status || '';
        values.alarm = header.alarm === true || widget.props.alarm === true;
        values.sim = !!st.sim;
        values.connected = true;
        break;
      }
      case 'wifi_setup': {
        var wifi = (key && st[key] && typeof st[key] === 'object') ? st[key] : {};
        values.wifiSsid = wifi.ssid || '';
        values.wifiConfigured = !!wifi.configured;
        values.apName = wifi.apSsid || '';
        break;
      }
      case 'firmware_version':
        // Автоматически из /api/state контроллера, без привязки вручную.
        values.firmwareVersion = st.firmwareVersion == null ? '' : String(st.firmwareVersion);
        values.firmwareBuildDate = st.firmwareBuildDate == null ? '' : String(st.firmwareBuildDate);
        values.firmwareBuildTime = st.firmwareBuildTime == null ? '' : String(st.firmwareBuildTime);
        break;
    }

    if (key && Object.prototype.hasOwnProperty.call(st, key)) { values[key] = st[key]; }

    return values;
  }

  function pushValues(id, force) {
    var entry = boxes[id];
    if (!entry || !entry.ready) { return; }

    var values = valuesFor(entry.def);
    Object.keys(values).forEach(function (key) {
      var value = values[key];
      if (typeof value === 'number' && isFinite(value)) { values[key] = Math.round(value * 10) / 10; }
    });
    var payload = { source: 'sia-scene', type: 'values', values: values };
    var fingerprint = JSON.stringify(payload.values);
    if (!force && lastSent[id] === fingerprint) { return; }
    lastSent[id] = fingerprint;

    entry.frame.contentWindow.postMessage(payload, '*');

    if (entry.def.type === 'bench_panel' && state) {
      var bench = state.bench;
      if (typeof bench === 'boolean') {
        var sensors = state.benchSensors || [];
        if (!sensors.length && state.temperature != null) {
          sensors = [{ id: 'temp', name: 'Температура NTC', unit: '°C', value: state.temperature, fault: false }];
        }
        bench = { enabled: bench, sensors: sensors };
      }
      entry.frame.contentWindow.postMessage({
        source: 'sia-scene',
        state: { bench: bench || { enabled: false, sensors: [] } }
      }, '*');
    }
  }

  function pushAll() {
    Object.keys(boxes).forEach(function (id) { pushValues(id, false); });
  }

  var pollBusy = false;
  function poll() {
    // Без наложения запросов: медленный ответ платы не должен копить
    // соединения и приводить к ERR_CONNECTION_TIMED_OUT в консоли.
    // Скрытая фоновая вкладка не опрашивает плату вовсе.
    if (pollBusy || document.hidden || Date.now() < quietUntil) { return Promise.resolve(); }
    pollBusy = true;
    var options = {};
    var controller = null;
    var guard = 0;
    if (typeof AbortController === 'function') {
      controller = new AbortController();
      options.signal = controller.signal;
      guard = setTimeout(function () { try { controller.abort(); } catch (e) {} }, 8000);
    }
    return api(API + '/state', options).then(function (next) {
      if (guard) { clearTimeout(guard); }
      pollBusy = false;
      var dot = document.getElementById('dot');
      if (!next) {
        if (dot) { dot.className = 'dot off'; }
        return;
      }

      state = next;
      if (dot) { dot.className = 'dot on'; }
      applySim(next.sim === true);
      pushAll();
    }, function () {
      if (guard) { clearTimeout(guard); }
      pollBusy = false;
    });
  }

  function command(action, payload) {
    var data = payload || {};
    var rawAction = String(action || 'set');
    // Составные действия (wifi.save, settings.set, bench.set, websw_pulse…) идут
    // на плату как есть и со всеми полями. Простые виджеты (ползунок, число,
    // переключатель) сохраняют прежний контракт action=set/pulse.
    var passthrough = rawAction.indexOf('.') >= 0 ||
      rawAction.indexOf('web') === 0 ||
      rawAction === 'setpoint';
    var deviceAction = rawAction === 'pulse' ? 'pulse' : (passthrough ? rawAction : 'set');

    var parts = ['action=' + encodeURIComponent(deviceAction)];
    Object.keys(data).forEach(function (name) {
      var value = data[name];
      if (value === undefined || value === null) { return; }
      if (typeof value === 'object') {
        try { value = JSON.stringify(value); } catch (e) { return; }
      }
      if (value === true) { value = 1; }
      if (value === false) { value = 0; }
      parts.push(encodeURIComponent(name) + '=' + encodeURIComponent(String(value)));
    });

    fetch(API + '/command?' + parts.join('&'), { method: 'POST' })
      .then(function () { setTimeout(poll, 120); })
      .catch(function () {});
  }

  function activeMode() {
    if (MODE !== 'auto') { return MODE; }
    if (panel && panel.mode) { return String(panel.mode); }
    if (window.innerWidth < 700 && MODES.phone) { return 'phone'; }
    if (MODES.tablet) { return 'tablet'; }
    return PRESETS[0] ? PRESETS[0].id : 'tablet';
  }

  function applyMode() {
    var mode = activeMode();
    CURRENT = presetOf(mode);

    var stage = document.getElementById('stage');
    if (stage) {
      stage.style.maxWidth = CURRENT.width + 'px';
      stage.style.setProperty('--stage-w', CURRENT.width + 'px');
      fitScreen();
    }
    document.body.setAttribute('data-screen', CURRENT.id);
    document.body.classList.toggle('square', CURRENT.noScroll === true);
    document.body.classList.toggle('screen-fit', CURRENT.fit !== false);

    Object.keys(MODES).concat(['auto']).forEach(function (name) {
      var button = document.getElementById('mode' + name.charAt(0).toUpperCase() + name.slice(1));
      if (button) { button.className = 'mode-btn' + (MODE === name ? ' on' : ''); }
    });
  }

  function fitScreen() {
    var stage = document.getElementById('stage');
    if (!stage) { return; }
    stage.style.zoom = '';
    stage.style.width = '';
    stage.style.height = '';
    if (!CURRENT || CURRENT.noScroll !== true) { return; }
    if (!(CURRENT.width > 0) || !(CURRENT.height > 0)) { return; }

    stage.style.width = CURRENT.width + 'px';
    stage.style.height = CURRENT.height + 'px';
    var top = document.querySelector('.top');
    // Небольшой запас по краям: при точном масштабе нижняя рамка формы
    // упиралась в край WebView и последняя карточка обрезалась на пиксели.
    var safety = 12;
    var availWidth = (document.documentElement.clientWidth || window.innerWidth) - safety;
    var availHeight = (window.innerHeight || 0) - (top ? top.offsetHeight : 0) - safety;
    if (!(availWidth > 0) || !(availHeight > 0)) { return; }
    // Встроенный экран 480×480 на большом окне пульта/браузера масштабируем
    // и вверх: иначе полноразмерное окно остаётся почти пустым вокруг
    // маленького квадрата. Сверху ограничиваем 2×, чтобы на 4K-мониторе
    // настенная форма не превращалась в чрезмерно увеличенный рисунок.
    var scale = Math.min(availWidth / CURRENT.width, availHeight / CURRENT.height, 2);
    if (scale > 0.2 && Math.abs(scale - 1) > 0.001) {
      stage.style.zoom = String(Math.floor(scale * 1000) / 1000);
    }
  }

  window.addEventListener('resize', function () { fitScreen(); });

  function screenModes() {
    return PRESETS.map(function (preset) { return { id: preset.id, label: preset.label }; });
  }

  function setMode(mode) {
    MODE = mode;
    try { localStorage.setItem(modeStorageKey(), mode); } catch (e) {}
    applyMode();
    if (panel) { build(); }
  }

  function build() {
    if (!panel) { return; }
    // Пока браузер загружает шапку и виджеты новой страницы, состояние не
    // опрашиваем: ESP32 не должен одновременно отдавать файлы и JSON.
    quietUntil = Date.now() + 1400;
    var stage = document.getElementById('stage');
    stage.innerHTML = '';
    boxes = {};
    lastSent = {};

    var page = (panel.pages && (panel.pages[activePageId] || panel.pages[Object.keys(panel.pages)[0]])) || { widgets: [] };
    var list = (panel.sharedWidgets || []).concat(page.widgets || []);
    list.forEach(addWidget);
    bindEye();
    // Тема могла смениться вместе со страницей (старая аудиторная) — корень
    // перекрашиваем сразу, а каждый загрузившийся iframe получит её в themeFrame().
    paintRootTheme();

    var titleEl = document.getElementById('title');
    if (titleEl) { titleEl.textContent = panel.name || 'Пульт'; }
    var fixedHeight = CURRENT && CURRENT.noScroll === true && CURRENT.height > 0;
    stage.style.height = (fixedHeight ? CURRENT.height : stageHeight()) + 'px';
    setTimeout(function () {
      stage.style.height = (fixedHeight ? CURRENT.height : stageHeight()) + 'px';
      fitScreen();
    }, 400);
  }

  function navigateTo(id) {
    if (!panel || !panel.pages || !panel.pages[id] || id === activePageId) { return; }
    activePageId = id;
    build();
    pushAll();
  }

  function entryBySource(source) {
    for (var id in boxes) {
      var entry = boxes[id];
      if (entry && entry.frame && entry.frame.contentWindow === source) { return entry; }
    }
    return null;
  }

  window.addEventListener('message', function (event) {
    var message = event.data;
    if (!message || message.source !== 'sia-widget') { return; }
    if (message.type === 'ready') {
      var readyEntry = entryBySource(event.source);
      // Ранний ready приходит ещё до загрузки hmi-audience.css. Не шлём
      // значения в неподготовленный документ: showThemedFrame сам разбудит
      // виджет, когда тема уже применена.
      if (readyEntry && readyEntry.def && readyEntry.themed) {
        entryReady(readyEntry.def.id);
      }
      return;
    }
    if (message.type === 'mode' && message.mode) {
      setMode(String(message.mode));
      return;
    }
    if (message.type === 'theme' && message.theme) {
      // Только визуальный выбор оператора. На плату команда не уходит,
      // panel.json не меняется; на устройстве запоминается localStorage.
      chooseTheme(String(message.theme));
      return;
    }
    if (message.type === 'sim-toggle') {
      if (simActive) { stopSimulation(); } else { startSimulation(); }
      return;
    }
    if (message.type === 'navigate' && message.page) {
      navigateTo(String(message.page));
      return;
    }
    if (message.type !== 'action') { return; }
    var payload = Object.assign({}, message.payload || {});
    var entry = entryBySource(event.source);
    if (entry) {
      var key = widgetKey(entry.def);
      if (key && !payload.key) { payload.key = key; }
    }
    if (message.action === 'toggle' || message.action === 'websw_toggle') {
      var target = payload.key || '';
      var current = !!(state && target && state[target]);
      command('set', { key: target, value: current ? 0 : 1 });
      return;
    }
    command(message.action, payload);
  });

  function boot() {
    try { MODE = URL_MODE || localStorage.getItem(modeStorageKey()) || 'auto'; } catch (e) { MODE = URL_MODE || 'auto'; }
    savedTheme = readSavedTheme();
    applyMode();

    Object.keys(MODES).concat(['auto']).forEach(function (name) {
      var button = document.getElementById('mode' + name.charAt(0).toUpperCase() + name.slice(1));
      if (button) {
        button.addEventListener('click', function () { setMode(name); });
      }
    });

    bindSimulationButton();

    loadPresets().then(function () {
      applyMode();
      return api(PANEL_URL);
    }).then(function (data) {
      if (!data) {
        document.getElementById('stage').textContent = 'panel.json не найден';
        return;
      }

      panel = data;
      var order = Array.isArray(panel.pageOrder) ? panel.pageOrder : (panel.pages ? Object.keys(panel.pages) : []);
      activePageId = order.length ? order[0] : '';
      applyMode();
      build();
      poll();
      timer = setInterval(poll, POLL_MS);
      setTimeout(poll, 1500);
      document.addEventListener('visibilitychange', function () {
        if (!document.hidden) { poll(); }
      });
    }).catch(function () {
      var stage = document.getElementById('stage');
      if (stage && !stage.children.length) { stage.textContent = 'panel.json не найден'; }
    });
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', boot);
  } else {
    boot();
  }

  window.addEventListener('beforeunload', function () { clearInterval(timer); });
})();
