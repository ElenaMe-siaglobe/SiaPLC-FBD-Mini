/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* SiaGlobe: параметры виджета. В srcdoc-встраивании (панель/HMI) widget.json
   запрашивать нельзя — относительный путь уходит в корень и даёт 404;
   параметры приходят сообщением из панели. */
function siaWidgetJsonFetch() {
  if (window.__siaEmbedded || window.parent !== window) {
    return Promise.resolve({
      ok: false,
      json: function () { return Promise.resolve({}); }
    });
  }
  return fetch("widget.json", { cache: "no-store" });
}
/* Настройки диагностической матрицы MAX7219: читает state[bind] и шлёт settings.set/reset. */
(function () {
  var DEFAULTS = {
    pattern: "text",
    map: "row",
    flipColumns: false,
    flipRows: false,
    reverseModules: false,
    brightness: 3,
    auto: false
  };
  var PATTERNS = {
    text: "Строка времени и даты",
    dot: "Точка в верхнем левом углу",
    outline: "Рамка 64×8",
    rows: "Полосы по строкам",
    columns: "Полосы по столбцам",
    diagonal: "Диагональ по модулям",
    modules: "Кресты в каждом модуле",
    checker: "Шахматка",
    walk: "Бегущая точка"
  };
  var MAPS = {
    row: "Строки в регистрах (AlexGyver)",
    column: "Столбцы в регистрах (Generic 8×8)"
  };

  var settings = Object.assign({}, DEFAULTS);
  var bindKey = "matrix_probe";
  var controls = {};
  var messageTimer = 0;
  var brightnessTimer = 0;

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

  function toBool(value, fallback) {
    if (value === true || value === false) return value;
    if (typeof value === "number") return value !== 0;
    if (typeof value === "string") {
      var text = value.trim().toLowerCase();
      if (text === "true" || text === "1" || text === "on" || text === "yes" || text === "да") return true;
      if (text === "false" || text === "0" || text === "off" || text === "no" || text === "нет") return false;
    }
    return fallback;
  }

  function normalize(raw) {
    if (!raw || typeof raw !== "object") return;
    if (raw.pattern !== undefined && PATTERNS[String(raw.pattern)] !== undefined) {
      settings.pattern = String(raw.pattern);
    }
    if (raw.map !== undefined && MAPS[String(raw.map)] !== undefined) {
      settings.map = String(raw.map);
    }
    ["flipColumns", "flipRows", "reverseModules", "auto"].forEach(function (key) {
      if (raw[key] !== undefined) settings[key] = toBool(raw[key], settings[key]);
    });
    if (raw.brightness !== undefined && isFinite(Number(raw.brightness))) {
      settings.brightness = Math.max(0, Math.min(15, Math.round(Number(raw.brightness))));
    }
  }

  function showMessage(text, isError) {
    var node = document.getElementById("message");
    if (!node) return;
    node.textContent = text || "";
    node.className = "mp-message" + (isError ? " error" : "");
    if (messageTimer) clearTimeout(messageTimer);
    messageTimer = setTimeout(function () { node.textContent = ""; }, 2400);
  }

  function variantText() {
    var parts = [MAPS[settings.map] || settings.map];
    var flags = [];
    if (settings.flipColumns) flags.push("зеркало X");
    if (settings.flipRows) flags.push("зеркало Y");
    if (settings.reverseModules) flags.push("обратный порядок");
    if (settings.auto) flags.push("авто");
    if (flags.length) parts.push(flags.join(", "));
    return parts.join(" · ");
  }

  function syncControls() {
    if (controls.map) controls.map.value = settings.map;
    if (controls.pattern) controls.pattern.value = settings.pattern;
    if (controls.brightness) controls.brightness.value = String(settings.brightness);
    var valueNode = document.getElementById("brightnessValue");
    if (valueNode) valueNode.textContent = String(settings.brightness);
    ["flipColumns", "flipRows", "reverseModules", "auto"].forEach(function (key) {
      if (controls[key]) controls[key].checked = !!settings[key];
    });
    var variant = document.getElementById("variant");
    if (variant) variant.textContent = MAPS[settings.map] || settings.map;
    var patternName = document.getElementById("patternName");
    if (patternName) patternName.textContent = PATTERNS[settings.pattern] || settings.pattern;
  }

  function sendField(field, value) {
    var text = typeof value === "boolean" ? (value ? "1" : "0") : String(value);
    post("settings.set", { key: bindKey, field: field, value: text });
  }

  function start() {
    controls.map = document.getElementById("map");
    controls.pattern = document.getElementById("pattern");
    controls.brightness = document.getElementById("brightness");
    ["flipColumns", "flipRows", "reverseModules", "auto"].forEach(function (key) {
      controls[key] = document.getElementById(key);
    });

    if (controls.map) {
      controls.map.addEventListener("change", function () {
        var next = String(controls.map.value || "row");
        settings.map = next === "column" ? "column" : "row";
        syncControls();
        sendField("map", settings.map);
        showMessage("Раскладка отправлена на плату");
      });
    }
    if (controls.pattern) {
      controls.pattern.addEventListener("change", function () {
        var next = String(controls.pattern.value || "text");
        settings.pattern = PATTERNS[next] !== undefined ? next : "text";
        syncControls();
        sendField("pattern", settings.pattern);
        showMessage("Узор отправлен на плату");
      });
    }
    ["flipColumns", "flipRows", "reverseModules", "auto"].forEach(function (key) {
      if (!controls[key]) return;
      controls[key].addEventListener("change", function () {
        settings[key] = !!controls[key].checked;
        syncControls();
        sendField(key, settings[key]);
        showMessage(settings[key] ? "Переключатель включён" : "Переключатель выключен");
      });
    });
    if (controls.brightness) {
      controls.brightness.addEventListener("input", function () {
        settings.brightness = Math.max(0, Math.min(15, Math.round(Number(controls.brightness.value) || 0)));
        var valueNode = document.getElementById("brightnessValue");
        if (valueNode) valueNode.textContent = String(settings.brightness);
        if (brightnessTimer) clearTimeout(brightnessTimer);
        brightnessTimer = setTimeout(function () { sendField("brightness", settings.brightness); }, 160);
      });
    }

    var next = document.getElementById("next");
    if (next) {
      next.addEventListener("click", function () {
        post("settings.set", { key: bindKey, field: "next", value: "1" });
        showMessage("Следующий вариант раскладки");
      });
    }
    var reset = document.getElementById("reset");
    if (reset) {
      reset.addEventListener("click", function () {
        settings = Object.assign({}, DEFAULTS);
        syncControls();
        post("settings.reset", { key: bindKey });
        showMessage("Настройки сброшены");
      });
    }

    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene" || message.type !== "values") return;
      var values = message.values || {};
      if (values.bind) bindKey = String(values.bind);
      if (values.title) {
        var titleNode = document.getElementById("title");
        if (titleNode) titleNode.textContent = String(values.title);
      }
      if (values.hint) {
        var hintNode = document.getElementById("hint");
        if (hintNode) hintNode.textContent = String(values.hint);
      }
      if (values[bindKey] && typeof values[bindKey] === "object") {
        normalize(values[bindKey]);
      } else if (values.matrix_probe && typeof values.matrix_probe === "object") {
        normalize(values.matrix_probe);
      }
      syncControls();
    });

    var isEmbedded = !!(window.__siaEmbedded || window.parent !== window);
    if (isEmbedded) {
      syncControls();
      try { window.parent.postMessage({ source: "sia-widget", type: "ready" }, "*"); } catch (e) {}
      return;
    }

    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      var title = document.getElementById("title");
      var hint = document.getElementById("hint");
      if (p.title && title) title.textContent = String(p.title);
      if (p.hint && hint) hint.textContent = String(p.hint);
      if (p.bind) bindKey = String(p.bind);
      syncControls();
    }).catch(function () { syncControls(); });
    syncControls();
  }

  if (document.readyState !== "loading") start();
  else document.addEventListener("DOMContentLoaded", start);
})();
