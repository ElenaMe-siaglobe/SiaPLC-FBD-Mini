/* SiaGlobe: параметры виджета. В srcdoc-встраивании (панель/HMI) widget.json
   запрашивать нельзя — относительный URL уходит в корень и даёт 404;
   параметры приходят сообщением из панели. */
function siaWidgetJsonFetch() {
  if (window.__siaEmbedded) {
    // Встроенный виджет: не ходим в сеть, отдаём пустой ответ — у всех
    // потребителей .then(...).catch(...) остаётся без unhandled rejection.
    return Promise.resolve({
      ok: false,
      json: function () { return Promise.resolve({}); }
    });
  }
  return fetch("widget.json", { cache: "no-store" });
}
/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Форма HMI: настройки проекта, WiFi и стендовый режим из operator.json + state. */
(function () {
  var state = { section: "settings", ui: null, settings: {}, bench: {}, values: {} };
  var root = document.getElementById("root");
  var dirty = false;
  var builtKey = "";

  function esc(value) {
    return String(value == null ? "" : value)
      .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function post(action, payload) {
    try {
      window.parent.postMessage({
        source: "sia-widget",
        type: "action",
        action: action,
        payload: payload || {}
      }, "*");
    } catch (e) {}
  }

  function setting(id, fallback) {
    var value = state.settings ? state.settings[id] : undefined;
    return value === undefined || value === null ? fallback : value;
  }

  // Схема из device-settings.json (state.settingsSchema): форма показывает ровно эти поля.
  function schemaFields() {
    var schema = state.settingsSchema;
    if (!Array.isArray(schema) || !schema.length) return null;
    return schema.map(function (item) {
      return {
        id: item.tag,
        label: item.label || item.tag,
        type: item.type === "select" ? "select" : "number",
        unit: item.unit || "",
        options: item.options || [],
        min: item.min,
        max: item.max,
        step: item.step,
        value: item.value
      };
    });
  }

  function fillField(field) {
    var input = root.querySelector('[data-field="' + field.id + '"]');
    if (!input || document.activeElement === input) return;
    var value = setting(field.id, field.value);
    if (input.tagName === "SELECT") {
      input.value = value == null ? "" : String(value);
      return;
    }
    input.value = value == null ? "" : value;
  }

  function fillFields() {
    if (dirty) return;
    var schema = schemaFields();
    if (schema) {
      schema.forEach(fillField);
      return;
    }
    var fields = [];
    if (state.section === "wifi") {
      fields = (state.ui && state.ui.wifi && state.ui.wifi.fields) || [];
    } else {
      var groups = (state.ui && state.ui.settings && state.ui.settings.groups) || [];
      groups.forEach(function (group) { fields = fields.concat(group.fields || []); });
    }
    fields.forEach(fillField);
  }

  function fieldHtml(field) {
    if (field.type === "select") {
      var options = (field.options || []).map(function (option) {
        var value = String(option);
        var current = setting(field.id, field.value);
        return '<option value="' + esc(value) + '"' + (String(current) === value ? " selected" : "") + ">" +
          esc(value) + "</option>";
      }).join("");
      return '<div class="field">' +
        '<label for="f-' + esc(field.id) + '">' + esc(field.label) + "</label>" +
        '<div class="row"><select id="f-' + esc(field.id) + '" data-field="' + esc(field.id) + '" class="select">' +
        options + "</select>" +
        (field.unit ? '<span class="unit">' + esc(field.unit) + "</span>" : "") + "</div></div>";
    }
    var type = field.type === "password" ? "password" : field.type === "text" ? "text" : "number";
    var attrs = "";
    if (type === "number") {
      if (field.min != null) attrs += ' min="' + esc(field.min) + '"';
      if (field.max != null) attrs += ' max="' + esc(field.max) + '"';
      attrs += ' step="' + esc(field.step == null ? 1 : field.step) + '"';
    }
    var value = setting(field.id, field.value);
    return '<div class="field">' +
      '<label for="f-' + esc(field.id) + '">' + esc(field.label) + '</label>' +
      '<div class="row"><input id="f-' + esc(field.id) + '" data-field="' + esc(field.id) + '"' +
      ' type="' + type + '" value="' + esc(value) + '"' + attrs + ' />' +
      (field.unit ? '<span class="unit">' + esc(field.unit) + '</span>' : '') + '</div>' +
      (field.hint ? '<span class="hint">' + esc(field.hint) + '</span>' : '') +
      '</div>';
  }

  function collect(form) {
    var out = {};
    form.querySelectorAll("input[data-field],select[data-field]").forEach(function (input) {
      var id = input.dataset.field;
      if (input.type === "number") {
        var number = Number(input.value);
        if (Number.isFinite(number)) out[id] = number;
      } else {
        out[id] = input.value;
      }
    });
    return out;
  }

  function bindDirty(form) {
    form.querySelectorAll("input[data-field],select[data-field]").forEach(function (input) {
      input.addEventListener("input", function () { dirty = true; });
    });
  }

  function benchHtml() {
    var ui = state.ui && state.ui.bench;
    if (!ui) return "";
    var html = '<div class="card"><div class="bench-head"><div>' +
      '<div class="title">' + esc(ui.title || "Стендовый режим") + '</div>' +
      '<div class="hint">' + esc(ui.hint || "") + '</div></div>' +
      '<span class="bench-chip" id="benchChip">—</span>' +
      '<button type="button" class="btn" id="benchToggle">Включить стенд</button>' +
      '</div>';
    (ui.sensors || []).forEach(function (sensor) {
      html += '<div class="bench-sensor" data-sensor="' + esc(sensor.id) + '">' +
        '<div class="field"><label>' + esc(sensor.label || sensor.id) + '</label>' +
        '<span class="hint">' + esc(sensor.kind || "датчик") + '</span></div>' +
        '<span class="bench-value" id="benchVal-' + esc(sensor.id) + '">—</span>' +
        '<div class="bench-controls">' +
        '<input id="benchInput-' + esc(sensor.id) + '" type="number" step="' + esc(sensor.step == null ? 0.5 : sensor.step) + '"' +
        ' min="' + esc(sensor.min == null ? -40 : sensor.min) + '" max="' + esc(sensor.max == null ? 200 : sensor.max) + '"' +
        ' value="' + esc(sensor.start == null ? 25 : sensor.start) + '" />' +
        '<button type="button" class="btn" data-bench-apply="' + esc(sensor.id) + '">Задать</button>' +
        '<button type="button" class="btn danger" data-bench-fault="' + esc(sensor.id) + '">Обрыв</button>' +
        '</div></div>';
    });
    return html + '</div>';
  }

  function diagnosticsHtml() {
    var cfg = state.ui && state.ui.diagnostics;
    if (!cfg || !cfg.actions || !cfg.actions.length) return "";
    var html = '<div class="card"><h3>' + esc(cfg.title || "Диагностика") + '</h3>' +
      '<div class="hint">' + esc(cfg.hint || "") + '</div><div class="diag" style="margin-top:6px">';
    cfg.actions.forEach(function (action) {
      html += '<button type="button" class="btn ghost" data-diag="' + esc(action.action) + '">' +
        esc(action.label || action.action) + '</button>';
    });
    return html + '</div></div>';
  }

  function buildSettings() {
    var ui = state.ui;
    var html = '<div class="head"><div class="title">' + esc(ui.settings && ui.settings.title || "Настройки") + '</div>' +
      '<div class="hint">' + esc(ui.settings && ui.settings.hint || "") + '</div></div>';
    var groups = (ui.settings && ui.settings.groups) || [];
    var schema = schemaFields();
    if (schema) {
      groups = [{ title: "Параметры устройства", fields: schema }];
    }
    // Пустые группы (например, «Безопасность» без полей) не показываем.
    groups = groups.filter(function (group) { return group && group.fields && group.fields.length; });
    html += '<form id="settingsForm">';
    groups.forEach(function (group) {
      html += '<div class="card"><h3>' + esc(group.title || "Параметры") + '</h3><div class="fields">';
      (group.fields || []).forEach(function (field) { html += fieldHtml(field); });
      html += '</div></div>';
    });
    html += '<div class="actions">' +
      '<button type="submit" class="btn primary">Сохранить настройки</button>' +
      '<button type="button" class="btn ghost" id="settingsRevert">Отменить</button>' +
      '</div></form>';
    html += diagnosticsHtml();
    root.innerHTML = html;

    var form = root.querySelector("#settingsForm");
    bindDirty(form);
    form.addEventListener("submit", function (event) {
      event.preventDefault();
      dirty = false;
      post("settings.save", { values: collect(form) });
    });
    root.querySelector("#settingsRevert").addEventListener("click", function () {
      dirty = false;
      fillFields();
    });
    bindBench();
    bindDiagnostics();
  }

  function buildWifi() {
    var ui = state.ui;
    var html = '<div class="head"><div class="title">' + esc(ui.wifi && ui.wifi.title || "WiFi") + '</div>' +
      '<div class="hint">' + esc(ui.wifi && ui.wifi.hint || "") + '</div></div>';
    html += '<div class="wifi-cards">' +
      '<div class="wifi-card"><div class="k">Состояние</div><div class="v" id="wifiState">—</div></div>' +
      '<div class="wifi-card"><div class="k">IP-адрес</div><div class="v" id="wifiIp">—</div></div>' +
      '<div class="wifi-card"><div class="k">Режим</div><div class="v" id="wifiMode">—</div></div>' +
      '<div class="wifi-card"><div class="k">Сигнал</div><div class="v" id="wifiRssi">—</div></div>' +
      '</div>';
    html += '<form id="wifiForm">';
    var fields = (ui.wifi && ui.wifi.fields) || [];
    html += '<div class="card"><h3>Параметры сети</h3><div class="fields">';
    fields.forEach(function (field) { html += fieldHtml(field); });
    html += '</div></div><div class="actions">' +
      '<button type="submit" class="btn primary">Сохранить WiFi</button>' +
      '<button type="button" class="btn ghost" id="wifiRevert">Отменить</button>' +
      '</div></form>';
    root.innerHTML = html;

    var form = root.querySelector("#wifiForm");
    bindDirty(form);
    form.addEventListener("submit", function (event) {
      event.preventDefault();
      dirty = false;
      post("wifi.save", { values: collect(form) });
    });
    root.querySelector("#wifiRevert").addEventListener("click", function () {
      dirty = false;
      fillFields();
    });
    updateWifiCards();
  }

  function updateWifiCards() {
    var values = state.values || {};
    var stateNode = document.getElementById("wifiState");
    var ipNode = document.getElementById("wifiIp");
    var modeNode = document.getElementById("wifiMode");
    var rssiNode = document.getElementById("wifiRssi");
    if (stateNode) stateNode.textContent = values.wifiText || "—";
    if (ipNode) ipNode.textContent = values.ip || "—";
    if (modeNode) modeNode.textContent = values.apActive ? "AP" : values.staConnected ? "STA" : "—";
    if (rssiNode) rssiNode.textContent = values.rssi == null ? "—" : values.rssi + " dBm";
  }

  function benchSensor(id) {
    var sensors = state.bench && state.bench.sensors ? state.bench.sensors : [];
    for (var i = 0; i < sensors.length; i++) {
      if (sensors[i].id === id) return sensors[i];
    }
    return null;
  }

  function updateBench() {
    var enabled = !!(state.bench && state.bench.enabled);
    var chip = document.getElementById("benchChip");
    var toggle = document.getElementById("benchToggle");
    if (chip) {
      chip.textContent = enabled ? "СТЕНД ВКЛ" : "СТЕНД ВЫКЛ";
      chip.className = "bench-chip" + (enabled ? " on" : "");
    }
    if (toggle) toggle.textContent = enabled ? "Выключить стенд" : "Включить стенд";

    var inputs = root.querySelectorAll("[data-bench-apply]");
    inputs.forEach(function (button) {
      var id = button.dataset.benchApply;
      var sensor = benchSensor(id);
      var valueNode = document.getElementById("benchVal-" + id);
      var fault = !!(sensor && sensor.fault);
      if (valueNode) {
        valueNode.textContent = sensor && sensor.value != null ? sensor.value + " °C" : fault ? "обрыв" : "—";
        valueNode.className = "bench-value" + (fault ? " fault" : "");
      }
      var faultButton = root.querySelector('[data-bench-fault="' + id + '"]');
      if (faultButton) faultButton.textContent = fault ? "Восстановить" : "Обрыв";
    });
  }

  function bindBench() {
    var toggle = document.getElementById("benchToggle");
    if (toggle) {
      toggle.addEventListener("click", function () {
        var nextBench = !(state.bench && state.bench.enabled);
        post("bench.set", { enabled: nextBench, value: nextBench });
      });
    }
    root.querySelectorAll("[data-bench-apply]").forEach(function (button) {
      button.addEventListener("click", function () {
        var id = button.dataset.benchApply;
        var input = document.getElementById("benchInput-" + id);
        var value = Number(input && input.value);
        if (!Number.isFinite(value)) return;
        post("bench.temperature", { sensor: id, value: value });
      });
    });
    root.querySelectorAll("[data-bench-fault]").forEach(function (button) {
      button.addEventListener("click", function () {
        var id = button.dataset.benchFault;
        var sensor = benchSensor(id);
        post("bench.fault", { sensor: id, enabled: !(sensor && sensor.fault) });
      });
    });
    updateBench();
  }

  function bindDiagnostics() {
    root.querySelectorAll("[data-diag]").forEach(function (button) {
      button.addEventListener("click", function () {
        post(button.dataset.diag, {});
      });
    });
  }

  function buildKey() {
    return (state.section || "settings") + "|" + (state.ui ? state.ui.caseId || "ui" : "none");
  }

  function build() {
    builtKey = buildKey();
    dirty = false;
    if (!state.ui) {
      root.innerHTML = '<div class="empty">HMI-сервер проекта не отвечает</div>';
      return;
    }
    if (state.section === "wifi") buildWifi();
    else buildSettings();
  }

  function update() {
    if (buildKey() !== builtKey) {
      build();
      return;
    }
    if (!state.ui) return;
    if (state.section === "wifi") {
      fillFields();
      updateWifiCards();
    } else {
      fillFields();
      updateBench();
    }
  }

  window.addEventListener("message", function (event) {
    var message = event.data;
    if (!message || message.source !== "sia-scene" || message.type !== "values") return;
    var values = message.values || {};
    Object.keys(values).forEach(function (key) { state[key] = values[key]; });
    update();
  });

  build();

  siaWidgetJsonFetch()
    .then(function (response) { return response.json(); })
    .then(function (widget) {
      var params = (widget && widget.params) || {};
      Object.keys(params).forEach(function (key) {
        if (state[key] === undefined) state[key] = params[key];
      });
      update();
    })
    .catch(function () {});
})();
