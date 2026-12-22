/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* SiaPLC-AiStudio · HMI панели оператора.
   Интерфейс строится из operator.json, значения приходят из api/state.
   Тот же файл работает в Studio и на ESP32-S3 (относительные пути API). */
"use strict";

(function () {
  var $ = function (id) { return document.getElementById(id); };

  var S = {
    ui: null,
    state: null,
    page: "status",
    refs: {},
    formsDirty: false,
    busy: false,
    logFilter: "all",
    pollTimer: null,
    clockTimer: null,
    failures: 0,
    toastTimer: null
  };

  // ─────────────────────────── утилиты ───────────────────────────

  function el(tag, cls, text) {
    var node = document.createElement(tag);
    if (cls) { node.className = cls; }
    if (text !== undefined && text !== null) { node.textContent = String(text); }
    return node;
  }

  function setText(node, text) {
    if (!node) { return; }
    var value = text === undefined || text === null ? "" : String(text);
    if (node.textContent !== value) { node.textContent = value; }
  }

  function setTone(node, tone) {
    if (!node) { return; }
    node.className = "tone-" + (tone || "muted");
  }

  function apiUrl(path) {
    return new URL(path, window.location.href).toString();
  }

  function pad2(value) {
    var n = Number(value);
    return n < 10 ? "0" + n : String(n);
  }

  function fmtNum(value, decimals) {
    if (value === null || value === undefined || value === "") { return "—"; }
    var number = Number(value);
    if (!isFinite(number)) { return "—"; }
    var digits = typeof decimals === "number" ? decimals : 0;
    return number.toFixed(digits).replace(".", ",");
  }

  function fmtTime(seconds) {
    if (seconds === null || seconds === undefined || seconds === "") { return "—"; }
    var total = Math.max(0, Math.round(Number(seconds)));
    if (!isFinite(total)) { return "—"; }
    var hours = Math.floor(total / 3600);
    var minutes = Math.floor((total % 3600) / 60);
    var rest = total % 60;
    return hours > 0
      ? hours + ":" + pad2(minutes) + ":" + pad2(rest)
      : pad2(minutes) + ":" + pad2(rest);
  }

  function cfgValue(cfg, value) {
    if (cfg.kind === "bool") { return value ? (cfg.on || "да") : (cfg.off || "нет"); }
    if (cfg.kind === "time") { return fmtTime(value); }
    if (cfg.kind === "num") {
      return fmtNum(value, cfg.decimals) + (cfg.unit ? " " + cfg.unit : "");
    }
    if (value === null || value === undefined || value === "") { return "—"; }
    return String(value);
  }

  function running(state) {
    var run = state && state.values ? state.values.runState : "";
    return run === "purge" || run === "heat" || run === "sterilize";
  }

  function toast(message, kind) {
    var node = $("toast");
    if (!node) { return; }
    node.textContent = message || "";
    node.className = "toast" + (kind === "err" ? " err" : "") + " show";
    if (S.toastTimer) { clearTimeout(S.toastTimer); }
    S.toastTimer = setTimeout(function () { node.className = "toast"; }, 3600);
  }

  // ─────────────────────────── запуск ───────────────────────────

  function boot() {
    clockTick();
    S.clockTimer = setInterval(clockTick, 1000);

    fetch(apiUrl("operator.json"), { cache: "no-store" })
      .then(function (response) {
        if (!response.ok) { throw new Error("operator.json → HTTP " + response.status); }
        return response.json();
      })
      .then(function (ui) {
        S.ui = ui;
        buildShell(ui);
        poll();
        var period = ui.api && ui.api.pollMs ? ui.api.pollMs : 1000;
        S.pollTimer = setInterval(poll, Math.max(500, period));
      })
      .catch(function (error) {
        showFatal(error);
      });
  }

  function clockTick() {
    var now = new Date();
    setText($("clock"), pad2(now.getHours()) + ":" + pad2(now.getMinutes()));
    setText($("clockDate"), pad2(now.getDate()) + "." + pad2(now.getMonth() + 1) + "." + now.getFullYear());
  }

  function showFatal(error) {
    var content = $("content");
    if (!content) { return; }
    content.textContent = "";

    var box = el("div", "fatal");
    box.appendChild(el("h2", "", "Интерфейс не загрузился"));
    box.appendChild(el("p", "", "Панель не смогла прочитать operator.json. Проверьте, что файл лежит рядом с panel.html."));
    box.appendChild(el("code", "", error && error.message ? error.message : String(error)));

    var retry = el("button", "", "Повторить");
    retry.type = "button";
    retry.addEventListener("click", function () { window.location.reload(); });
    box.appendChild(retry);
    content.appendChild(box);

    var chip = $("linkChip");
    if (chip) { chip.className = "link-chip bad"; }
    setText($("linkText"), "ошибка загрузки");
  }

  // ─────────────────────────── каркас ───────────────────────────

  function buildShell(ui) {
    document.title = (ui.project || "Панель оператора") + " · панель оператора";
    setText($("projectName"), ui.project || "Панель оператора");
    setText($("deviceName"), ui.device || "ESP32-S3");
    setText($("buildNote"), ui.notes && ui.notes.firmware ? ui.notes.firmware : "SiaPLC-AiStudio · HMI");

    var tabs = $("tabs");
    tabs.textContent = "";
    S.refs.tabs = {};
    var pages = ui.pages || [{ id: "status", title: "Состояние" }];
    pages.forEach(function (page) {
      var button = el("button", "tab", page.title);
      button.type = "button";
      button.setAttribute("role", "tab");
      button.dataset.page = page.id;
      button.addEventListener("click", function () { showPage(page.id); });
      S.refs.tabs[page.id] = button;
      tabs.appendChild(button);
    });

    var content = $("content");
    content.textContent = "";
    content.appendChild(buildStatusPage(ui));
    content.appendChild(buildProgramsPage(ui));
    content.appendChild(buildSettingsPage(ui));
    content.appendChild(buildWifiPage(ui));
    content.appendChild(buildEventsPage(ui));
    showPage("status", true);
  }

  function pageEl(id) {
    var page = el("section", "page");
    page.dataset.page = id;
    S.refs.pages = S.refs.pages || {};
    S.refs.pages[id] = page;
    return page;
  }

  function pageHead(title, subtitle) {
    var head = el("div", "page-head");
    var left = el("div");
    left.appendChild(el("h1", "", title));
    if (subtitle) { left.appendChild(el("p", "", subtitle)); }
    head.appendChild(left);
    return head;
  }

  // ─────────────────────────── страница «Состояние» ───────────────────────────

  function buildStatusPage(ui) {
    var cfg = ui.status || {};
    var page = pageEl("status");
    var grid = el("div", "status-grid");

    var hero = el("section", "panel hero");
    var head = el("div", "hero-head");
    head.appendChild(el("div", "eyebrow", cfg.eyebrow || "Температура"));
    var chip = el("span", "chip tone-muted", "—");
    S.refs.stageChip = chip;
    head.appendChild(chip);
    hero.appendChild(head);

    var temp = el("div", "temp");
    var tempValue = el("span", "temp-value", "—");
    S.refs.tempValue = tempValue;
    temp.appendChild(tempValue);
    temp.appendChild(el("span", "temp-unit", (cfg.primary && cfg.primary.unit) || "°C"));
    hero.appendChild(temp);

    var stats = el("div", "hero-stats");
    S.refs.secondary = {};
    (cfg.secondary || []).forEach(function (item) {
      var box = el("div", "stat");
      box.appendChild(el("span", "k", item.label || item.tag));
      var value = el("b", "", "—");
      box.appendChild(value);
      S.refs.secondary[item.tag] = { node: value, cfg: item };
      stats.appendChild(box);
    });
    hero.appendChild(stats);

    var progressWrap = el("div", "progress-wrap");
    var labels = el("div", "progress-label");
    var programName = el("span", "", "—");
    S.refs.programName = programName;
    labels.appendChild(programName);
    var progressText = el("b", "", "0%");
    S.refs.progressText = progressText;
    labels.appendChild(progressText);
    progressWrap.appendChild(labels);

    var track = el("div", "progress");
    var fill = el("i");
    S.refs.progressBar = fill;
    track.appendChild(fill);
    progressWrap.appendChild(track);
    hero.appendChild(progressWrap);

    var actions = el("div", "actions");
    S.refs.actions = {};
    (cfg.actions || []).forEach(function (action) {
      var button = el("button", action.kind || "ghost", action.label || action.action);
      button.type = "button";
      button.disabled = true;
      button.addEventListener("click", function () { send(action.action); });
      S.refs.actions[action.action] = button;
      actions.appendChild(button);
    });
    hero.appendChild(actions);

    var hint = el("p", "hint", "Загрузка состояния…");
    S.refs.hint = hint;
    hero.appendChild(hint);

    var timeline = el("div", "timeline");
    S.refs.timeline = [];
    S.refs.timelineBox = timeline;
    (cfg.timeline || []).forEach(function (step) {
      var node = el("div", "step");
      node.appendChild(el("i", "dot"));
      node.appendChild(el("span", "", step.label));
      timeline.appendChild(node);
      S.refs.timeline.push({ id: step.id, node: node });
    });
    hero.appendChild(timeline);
    grid.appendChild(hero);

    var side = el("div", "side-col");

    var tablePanel = el("section", "panel table-panel");
    var tableHead = el("div", "panel-head");
    tableHead.appendChild(el("h2", "", (cfg.table && cfg.table.title) || "Параметры"));
    tableHead.appendChild(el("span", "muted", "IR · live"));
    tablePanel.appendChild(tableHead);

    var scroll = el("div", "table-scroll");
    var table = el("table");
    var thead = el("thead");
    var headRow = el("tr");
    ((cfg.table && cfg.table.columns) || []).forEach(function (column) {
      headRow.appendChild(el("th", "", column));
    });
    thead.appendChild(headRow);
    table.appendChild(thead);

    var tbody = el("tbody");
    S.refs.tableRows = [];
    ((cfg.table && cfg.table.rows) || []).forEach(function (row) {
      var tr = el("tr");
      tr.appendChild(el("td", "", row.label));
      var valueCell = el("td", "v", "—");
      tr.appendChild(valueCell);
      tr.appendChild(el("td", "", row.norm || "—"));
      var statusCell = el("td", "s", "—");
      tr.appendChild(statusCell);
      tbody.appendChild(tr);
      S.refs.tableRows.push({ cfg: row, value: valueCell, status: statusCell });
    });
    table.appendChild(tbody);
    scroll.appendChild(table);
    tablePanel.appendChild(scroll);
    side.appendChild(tablePanel);

    var logPanel = el("section", "panel log-panel");
    var logHead = el("div", "panel-head");
    logHead.appendChild(el("h2", "", "Журнал"));
    logHead.appendChild(el("span", "muted", "последние 6"));
    logPanel.appendChild(logHead);
    var logList = el("ol", "log");
    S.refs.logList = logList;
    logPanel.appendChild(logList);
    side.appendChild(logPanel);

    grid.appendChild(side);
    page.appendChild(grid);
    return page;
  }

  // ─────────────────────────── страница «Программы» ───────────────────────────

  function buildProgramsPage(ui) {
    var cfg = ui.presets || {};
    var page = pageEl("programs");
    var head = pageHead(cfg.title || "Программы", cfg.hint || "");

    var active = el("div", "active-program");
    active.appendChild(document.createTextNode("Текущая: "));
    var activeName = el("b", "", "—");
    S.refs.activeProgram = activeName;
    active.appendChild(activeName);
    head.appendChild(active);
    page.appendChild(head);

    var grid = el("div", "preset-grid");
    S.refs.presetCards = {};
    (cfg.items || []).forEach(function (preset) {
      var card = el("div", "preset");
      card.dataset.preset = preset.id;
      card.appendChild(el("div", "no", pad2(preset.no)));

      var name = el("div", "nm");
      name.appendChild(el("b", "", preset.name));
      name.appendChild(el("span", "", (preset.temperatureText || "—") + " · " + (preset.durationTextLong || preset.durationText || "—")));
      card.appendChild(name);

      if (preset.purge) { card.appendChild(el("span", "badge", "продувка")); }

      var button = el("button", "", "Выбрать");
      button.type = "button";
      button.disabled = true;
      button.addEventListener("click", function () {
        send("selectPreset", { id: preset.id });
      });
      card.appendChild(button);
      S.refs.presetCards[preset.id] = { card: card, button: button };
      grid.appendChild(card);
    });
    page.appendChild(grid);
    return page;
  }

  // ─────────────────────────── формы ───────────────────────────

  function fieldRow(field, kind) {
    var wide = field.type === "text" || field.type === "password";
    var row = el("div", "field" + (wide ? " wide" : ""));

    var label = el("label");
    label.appendChild(el("b", "", field.label || field.id));
    var hint = field.hint || "";
    if (!hint && field.type !== "text" && field.type !== "password") {
      hint = "диапазон " + fmtNum(field.min) + "…" + fmtNum(field.max) + (field.unit ? " " + field.unit : "");
    }
    label.appendChild(el("span", "", hint));
    row.appendChild(label);

    var input = el("input");
    input.type = field.type === "password" ? "password" : field.type === "text" ? "text" : "number";
    if (field.type === "number" || field.type === "integer") {
      if (field.min !== undefined) { input.min = field.min; }
      if (field.max !== undefined) { input.max = field.max; }
      input.step = field.step !== undefined ? field.step : (field.type === "integer" ? 1 : "any");
      input.inputMode = "decimal";
    }
    input.value = field.value !== undefined && field.value !== null ? field.value : "";
    input.autocomplete = "off";
    input.spellcheck = false;
    input.setAttribute("data-" + kind, field.id);
    input.addEventListener("input", function () { S.formsDirty = true; });
    row.appendChild(input);
    return row;
  }

  function buildSettingsPage(ui) {
    var cfg = ui.settings || {};
    var page = pageEl("settings");
    page.appendChild(pageHead(cfg.title || "Настройки", cfg.hint || ""));

    var bench = buildBenchPanel(ui);
    if (bench) {
      page.appendChild(bench);
    }

    var form = el("form", "panel form-panel");
    form.id = "settingsForm";
    S.refs.settingsForm = form;

    (cfg.groups || []).forEach(function (group) {
      var box = el("div", "group");
      box.appendChild(el("h3", "", group.title || ""));
      (group.fields || []).forEach(function (field) {
        box.appendChild(fieldRow(field, "setting"));
      });
      form.appendChild(box);
    });

    var actions = el("div", "form-actions");
    var save = el("button", "primary", "Сохранить настройки");
    save.type = "submit";
    var revert = el("button", "ghost", "Вернуть значения");
    revert.type = "button";
    revert.addEventListener("click", function () {
      S.formsDirty = false;
      syncForms(true);
      toast("Значения возвращены с сервера", "ok");
    });
    actions.appendChild(save);
    actions.appendChild(revert);
    form.appendChild(actions);
    form.addEventListener("submit", function (event) {
      event.preventDefault();
      saveSettings();
    });
    page.appendChild(form);

    var diag = ui.diagnostics;
    if (diag) {
      var panel = el("section", "panel diagnostics");
      var head = el("div", "panel-head");
      head.appendChild(el("h2", "", diag.title || "Диагностика"));
      head.appendChild(el("span", "muted", "только демо"));
      panel.appendChild(head);
      if (diag.hint) {
        var hint = el("p", "hint");
        hint.style.padding = "8px 14px 0";
        hint.textContent = diag.hint;
        panel.appendChild(hint);
      }
      var buttons = el("div", "diag-actions");
      (diag.actions || []).forEach(function (action) {
        var button = el("button", action.kind || "ghost", action.label || action.action);
        button.type = "button";
        button.addEventListener("click", function () { send(action.action); });
        buttons.appendChild(button);
      });
      panel.appendChild(buttons);
      page.appendChild(panel);
      if (diag.demoOnly) { S.refs.diagnosticsPanel = panel; }
    }

    return page;
  }

  function benchConfig() {
    return (S.ui && S.ui.bench) || null;
  }

  function benchState() {
    return (S.state && S.state.bench) || {};
  }

  function benchSensorState(id) {
    var sensors = benchState().sensors || [];
    for (var i = 0; i < sensors.length; i++) {
      if (sensors[i].id === id) { return sensors[i]; }
    }
    return null;
  }

  function benchAction(name, fallback) {
    var cfg = benchConfig();
    var actions = (cfg && cfg.actions) || {};
    return actions[name] || fallback;
  }

  function buildBenchPanel(ui) {
    var cfg = ui.bench;
    if (!cfg || !cfg.sensors || !cfg.sensors.length) { return null; }

    var panel = el("section", "panel bench-panel");
    panel.style.display = "none";

    var head = el("div", "panel-head");
    head.appendChild(el("h2", "", cfg.title || "Стендовый режим"));
    var chip = el("span", "chip tone-muted", "выключен");
    S.refs.benchChip = chip;
    head.appendChild(chip);
    panel.appendChild(head);

    if (cfg.hint) {
      var hint = el("p", "hint");
      hint.style.padding = "8px 14px 0";
      hint.textContent = cfg.hint;
      panel.appendChild(hint);
    }

    var toggleRow = el("div", "form-actions");
    var toggle = el("button", "primary", "Включить СТЕНД");
    toggle.type = "button";
    toggle.addEventListener("click", function () {
      send(benchAction("toggle", "bench.set"), { enabled: !benchState().enabled });
    });
    toggleRow.appendChild(toggle);
    panel.appendChild(toggleRow);

    S.refs.benchSensors = {};
    (cfg.sensors || []).forEach(function (sensor) {
      var row = el("div", "bench-sensor");

      var info = el("div", "bench-sensor-info");
      info.appendChild(el("b", "", sensor.label || sensor.id));
      var value = el("span", "bench-value tone-muted", "—");
      info.appendChild(value);
      row.appendChild(info);

      var input = document.createElement("input");
      input.type = "number";
      input.className = "bench-input";
      input.min = sensor.min;
      input.max = sensor.max;
      input.step = sensor.step || 0.5;
      input.value = sensor.start !== undefined ? sensor.start : 25;
      input.setAttribute("aria-label", (sensor.label || sensor.id) + ": стендовая температура");
      input.disabled = true;
      row.appendChild(input);

      var apply = el("button", "ghost", "Задать");
      apply.type = "button";
      apply.disabled = true;
      apply.addEventListener("click", function () {
        var number = Number(input.value);
        if (!isFinite(number)) {
          toast("Введите температуру", "err");
          return;
        }
        send(benchAction("temperature", "bench.temperature"), { sensor: sensor.id, value: number });
      });
      row.appendChild(apply);

      var fault = el("button", "danger", "Обрыв");
      fault.type = "button";
      fault.disabled = true;
      fault.addEventListener("click", function () {
        var current = benchSensorState(sensor.id);
        send(benchAction("fault", "bench.fault"), {
          sensor: sensor.id,
          enabled: !(current && current.fault)
        });
      });
      row.appendChild(fault);

      panel.appendChild(row);
      S.refs.benchSensors[sensor.id] = {
        sensor: sensor,
        value: value,
        input: input,
        apply: apply,
        fault: fault
      };
    });

    panel.appendChild(el(
      "p",
      "hint bench-note",
      "СТЕНД не сохраняется в NVS: после перезагрузки плата всегда стартует с реальным датчиком и боевыми защитами."
    ));

    S.refs.benchPanel = panel;
    S.refs.benchToggle = toggle;
    return panel;
  }

  function buildWifiPage(ui) {
    var cfg = ui.wifi || {};
    var page = pageEl("wifi");
    page.appendChild(pageHead(cfg.title || "WiFi", cfg.hint || ""));

    var cards = el("div", "wifi-cards");
    S.refs.wifi = {};
    [
      ["sta", "STA"],
      ["ap", "AP"],
      ["ip", "IP"],
      ["rssi", "RSSI"]
    ].forEach(function (item) {
      var card = el("div", "wifi-card");
      card.appendChild(el("span", "k", item[1]));
      var value = el("b", "", "—");
      card.appendChild(value);
      S.refs.wifi[item[0]] = value;
      cards.appendChild(card);
    });
    page.appendChild(cards);

    var form = el("form", "panel form-panel");
    form.id = "wifiForm";
    S.refs.wifiForm = form;
    (cfg.fields || []).forEach(function (field) {
      form.appendChild(fieldRow(field, "wifi"));
    });

    var actions = el("div", "form-actions");
    var save = el("button", "primary", "Сохранить WiFi");
    save.type = "submit";
    var revert = el("button", "ghost", "Вернуть значения");
    revert.type = "button";
    revert.addEventListener("click", function () {
      S.formsDirty = false;
      syncForms(true);
      toast("Значения возвращены с сервера", "ok");
    });
    actions.appendChild(save);
    actions.appendChild(revert);
    form.appendChild(actions);
    form.addEventListener("submit", function (event) {
      event.preventDefault();
      saveWifi();
    });
    page.appendChild(form);
    return page;
  }

  function buildEventsPage(ui) {
    var page = pageEl("events");
    var head = pageHead("Журнал", "События панели: пуск, этапы, аварии, настройки и СТЕНД.");

    var filters = el("div", "segmented");
    S.refs.logFilters = {};
    [
      ["all", "Все"],
      ["info", "События"],
      ["warn", "Предупреждения"],
      ["bad", "Аварии"]
    ].forEach(function (item) {
      var button = el("button", item[0] === "all" ? "active" : "", item[1]);
      button.type = "button";
      button.addEventListener("click", function () {
        S.logFilter = item[0];
        Object.keys(S.refs.logFilters).forEach(function (key) {
          S.refs.logFilters[key].className = key === item[0] ? "active" : "";
        });
        renderEvents();
      });
      S.refs.logFilters[item[0]] = button;
      filters.appendChild(button);
    });
    head.appendChild(filters);
    page.appendChild(head);

    var panel = el("section", "panel");
    var list = el("ol", "log log-full");
    S.refs.logFull = list;
    panel.appendChild(list);
    page.appendChild(panel);
    return page;
  }

  // ─────────────────────────── навигация и формы ───────────────────────────

  function showPage(id, silent) {
    if (!S.refs.pages || !S.refs.pages[id]) { id = "status"; }
    S.page = id;
    Object.keys(S.refs.pages).forEach(function (key) {
      S.refs.pages[key].classList.toggle("active", key === id);
    });
    Object.keys(S.refs.tabs || {}).forEach(function (key) {
      var tab = S.refs.tabs[key];
      tab.classList.toggle("active", key === id);
      tab.setAttribute("aria-selected", key === id ? "true" : "false");
    });

    if (id === "settings" || id === "wifi") {
      S.formsDirty = false;
      syncForms(true);
    }
    if (id === "events") { renderEvents(); }
  }

  function syncForms(force) {
    if (!S.state) { return; }
    if (S.formsDirty && !force) { return; }
    var settings = S.state.settings || {};

    document.querySelectorAll("[data-setting]").forEach(function (input) {
      var value = settings[input.getAttribute("data-setting")];
      if (value !== undefined && value !== null) { input.value = String(value); }
    });
    document.querySelectorAll("[data-wifi]").forEach(function (input) {
      var value = settings[input.getAttribute("data-wifi")];
      if (value !== undefined && value !== null) { input.value = String(value); }
    });
  }

  function readForm(attr) {
    var values = {};
    document.querySelectorAll("[" + attr + "]").forEach(function (input) {
      var id = input.getAttribute(attr);
      values[id] = input.type === "number" ? Number(input.value) : input.value;
    });
    return values;
  }

  function saveSettings() {
    var values = readForm("data-setting");
    send("settings.save", { values: values });
  }

  function saveWifi() {
    var values = readForm("data-wifi");
    send("wifi.save", { values: values });
  }

  // ─────────────────────────── приём состояния ───────────────────────────

  function poll() {
    if (!S.ui) { return; }
    var controller = typeof AbortController !== "undefined" ? new AbortController() : null;
    var timer = setTimeout(function () {
      if (controller) { controller.abort(); }
    }, 2800);

    fetch(apiUrl(S.ui.api.state), {
      cache: "no-store",
      signal: controller ? controller.signal : undefined
    })
      .then(function (response) {
        if (!response.ok) { throw new Error("state → HTTP " + response.status); }
        return response.json();
      })
      .then(function (state) {
        clearTimeout(timer);
        S.failures = 0;
        setOnline(true);
        render(state);
      })
      .catch(function () {
        clearTimeout(timer);
        S.failures++;
        if (S.failures >= 2) { setOnline(false); }
      });
  }

  function setOnline(online) {
    var chip = $("linkChip");
    if (chip) { chip.className = "link-chip" + (online ? "" : " bad"); }
    if (!online) {
      setText($("linkText"), "нет связи");
      setText($("sourceNote"), "Нет ответа HMI-сервера — повторяю…");
    }
  }

  function render(state) {
    S.state = state;
    var values = state.values || {};

    var chip = $("linkChip");
    if (chip) { chip.className = "link-chip"; }
    setText($("linkText"), state.source || "HMI-сервер");
    setText(
      $("sourceNote"),
      "Источник: " + (state.source || "HMI-сервер") +
      (state.demo ? " · демо-время ×" + fmtNum(state.timeScale, 0) : "") +
      (state.bench && state.bench.enabled ? " · СТЕНД" : "")
    );

    if (S.refs.diagnosticsPanel) {
      S.refs.diagnosticsPanel.style.display = state.demo ? "" : "none";
    }

    if (S.refs.tempValue) {
      var primary = (S.ui.status && S.ui.status.primary) || {};
      setText(
        S.refs.tempValue,
        values.sensorValid === false ? "—" : fmtNum(values.temperature, primary.decimals)
      );
    }

    if (S.refs.stageChip) {
      setText(S.refs.stageChip, values.stageText || "—");
      S.refs.stageChip.className = "chip tone-" + (values.stageTone || "muted");
    }

    if (S.refs.secondary) {
      Object.keys(S.refs.secondary).forEach(function (tag) {
        var item = S.refs.secondary[tag];
        setText(item.node, cfgValue(item.cfg, values[tag]));
      });
    }

    setText(S.refs.programName, values.programLabel || values.programName || "—");
    var progress = Math.max(0, Math.min(100, Number(values.progress) || 0));
    setText(S.refs.progressText, fmtNum(progress, 0) + "%");
    if (S.refs.progressBar) { S.refs.progressBar.style.width = progress + "%"; }
    setText(S.refs.hint, values.hint || "");

    if (S.refs.actions) {
      Object.keys(S.refs.actions).forEach(function (action) {
        var button = S.refs.actions[action];
        var key = "can" + action.charAt(0).toUpperCase() + action.slice(1);
        if (typeof values[key] === "boolean") { button.disabled = !values[key]; }
      });
    }

    if (S.refs.tableRows) {
      S.refs.tableRows.forEach(function (row) {
        var cfg = row.cfg;
        var value = values[cfg.tag];
        if (cfg.tag === "temperature" && values.sensorValid === false) {
          value = null;
        }

        var text;
        if (cfg.kind === "bool") {
          text = value ? (cfg.on || "да") : (cfg.off || "нет");
        } else if (cfg.kind === "time") {
          text = fmtTime(value);
        } else if (cfg.kind === "num" || cfg.kind === "range") {
          text = value === null || value === undefined
            ? "—"
            : fmtNum(value, cfg.decimals) + (cfg.unit ? " " + cfg.unit : "");
        } else {
          text = value === null || value === undefined || value === "" ? "—" : String(value);
        }
        setText(row.value, text);

        var statusText = "—";
        var statusTone = "muted";
        if (cfg.statusTag) {
          statusText = values[cfg.statusTag] !== undefined ? values[cfg.statusTag] : "—";
          statusTone = values[cfg.toneTag] || "muted";
        } else if (cfg.kind === "range" && typeof value === "number") {
          var ok = value >= cfg.min && value <= cfg.max;
          statusText = ok ? "норма" : "вне нормы";
          statusTone = ok ? "ok" : "bad";
        } else if (cfg.kind === "bool" && typeof cfg.okWhen === "boolean") {
          var matches = value === cfg.okWhen;
          statusText = matches ? "норма" : "не норма";
          statusTone = matches ? "ok" : "warn";
        }
        setText(row.status, statusText);
        row.status.className = "s tone-" + statusTone;
      });
    }

    renderTimeline(values);
    renderPresets(values);
    renderBench();
    renderWifi(values);
    renderLogs(state.log);
    if (!S.formsDirty) { syncForms(false); }
  }

  function renderPresets(values) {
    if (!S.refs.presetCards) { return; }
    var active = values.activePreset;
    var isRunning = running(S.state);
    Object.keys(S.refs.presetCards).forEach(function (id) {
      var card = S.refs.presetCards[id].card;
      var button = S.refs.presetCards[id].button;
      var selected = id === active;
      card.classList.toggle("active", selected);
      button.disabled = isRunning;
      button.textContent = selected ? "Выбрана" : "Выбрать";
    });
    setText(
      S.refs.activeProgram,
      (values.programShort ? values.programShort + " · " : "") + (values.programName || "—")
    );
  }

  function renderTimeline(values) {
    if (!S.refs.timeline || !S.refs.timelineBox) { return; }
    var order = S.refs.timeline.map(function (step) { return step.id; });
    var active = order.indexOf(values.runState || "idle");
    var fault = values.runState === "fault";
    S.refs.timeline.forEach(function (step, index) {
      step.node.className = "step" + (
        fault ? "" : index < active ? " done" : index === active ? " active" : ""
      );
    });
    S.refs.timelineBox.classList.toggle("fault", fault);
  }

  function renderBench() {
    if (!S.refs.benchPanel) { return; }

    var bench = benchState();
    var enabled = !!bench.enabled;
    var demo = !!(S.state && S.state.demo);

    S.refs.benchPanel.style.display = "";

    var badge = $("benchBadge");
    if (badge) { badge.hidden = !enabled; }
    document.body.classList.toggle("bench-mode", enabled);

    if (S.refs.benchChip) {
      setText(S.refs.benchChip, enabled ? "включён" : "выключен");
      S.refs.benchChip.className = "chip tone-" + (enabled ? "warn" : "muted");
    }

    if (S.refs.benchToggle) {
      setText(S.refs.benchToggle, enabled ? "Выключить СТЕНД" : "Включить СТЕНД");
      S.refs.benchToggle.className = enabled ? "danger" : "primary";
    }

    Object.keys(S.refs.benchSensors || {}).forEach(function (id) {
      var ref = S.refs.benchSensors[id];
      var sensor = benchSensorState(id) || {};
      var fault = !!sensor.fault;
      var hasValue = sensor.value !== undefined && sensor.value !== null;

      setText(
        ref.value,
        fault
          ? "обрыв"
          : (hasValue
            ? fmtNum(sensor.value, 1) + (ref.sensor.unit ? " " + ref.sensor.unit : "")
            : "—")
      );
      ref.value.className = "bench-value tone-" + (
        fault ? "bad" : (enabled && hasValue ? "ok" : "muted")
      );

      ref.input.disabled = !enabled || fault;
      ref.apply.disabled = !enabled || fault;
      ref.fault.disabled = !enabled;
      ref.fault.className = fault ? "primary" : "danger";
      setText(ref.fault, fault ? "Восстановить" : "Обрыв");

      if (document.activeElement !== ref.input && hasValue) {
        ref.input.value = String(sensor.value);
      }
    });
  }

  function renderWifi(values) {
    if (!S.refs.wifi) { return; }
    setText(S.refs.wifi.sta, values.staConnected ? "подключено" : "нет связи");
    setTone(S.refs.wifi.sta, values.staConnected ? "ok" : "bad");
    setText(S.refs.wifi.ap, values.apActive ? "включена" : "выключена");
    setTone(S.refs.wifi.ap, values.apActive ? "warn" : "muted");
    setText(S.refs.wifi.ip, values.ip || "—");
    setTone(S.refs.wifi.ip, values.ip && values.ip !== "—" ? "ok" : "muted");
    setText(S.refs.wifi.rssi, values.rssi !== undefined ? fmtNum(values.rssi, 0) + " dBm" : "—");
    setTone(S.refs.wifi.rssi, Number(values.rssi) > -70 ? "ok" : "warn");
  }

  function renderLogs(entries) {
    if (S.refs.logList) { renderLogList(S.refs.logList, entries, 6); }
    if (S.refs.logFull) { renderEvents(); }
  }

  function renderEvents() {
    if (!S.refs.logFull || !S.state) { return; }
    var entries = S.state.log || [];
    if (S.logFilter !== "all") {
      entries = entries.filter(function (entry) {
        if (S.logFilter === "info") { return entry.level === "info" || entry.level === "ok"; }
        return entry.level === S.logFilter;
      });
    }
    renderLogList(S.refs.logFull, entries, entries.length);
  }

  function renderLogList(list, entries, limit) {
    list.textContent = "";
    var items = (entries || []).slice(0, limit === undefined ? 40 : limit);
    if (!items.length) {
      list.appendChild(el("li", "log-empty", "Событий пока нет"));
      return;
    }

    items.forEach(function (entry) {
      var row = el("li", "tone-" + (entry.level || "info"));
      row.appendChild(el("span", "t", entry.time || ""));
      row.appendChild(el("span", "x", entry.text || ""));
      list.appendChild(row);
    });
  }

  // ─────────────────────────── команды ───────────────────────────

  function send(action, payload) {
    if (!S.ui) { return; }
    if (S.busy) {
      toast("Дождитесь ответа панели", "err");
      return;
    }
    S.busy = true;

    var body = { action: action };
    if (payload) {
      Object.keys(payload).forEach(function (key) { body[key] = payload[key]; });
    }

    fetch(apiUrl(S.ui.api.command), {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(body),
      cache: "no-store"
    })
      .then(function (response) {
        return response.json().catch(function () { return {}; }).then(function (json) {
          return { status: response.status, ok: response.ok, body: json };
        });
      })
      .then(function (result) {
        if (!result.ok || result.body.ok === false) {
          throw new Error(result.body.error || ("HTTP " + result.status));
        }
        S.formsDirty = false;
        if (result.body.state) { render(result.body.state); }
        if (result.body.message) { toast(result.body.message, "ok"); }
        syncForms(true);
      })
      .catch(function (error) {
        toast(error && error.message ? error.message : "Команда не выполнена", "err");
      })
      .finally(function () {
        S.busy = false;
      });
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", boot);
  } else {
    boot();
  }
})();
