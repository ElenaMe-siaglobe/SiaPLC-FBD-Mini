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
/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Настройки часов MAX7219: читает state[bind] с платы и сохраняет поля settings.set. */
(function () {
  var DEFAULTS = {
    brightness: 8,
    showSeconds: true,
    secondsSmall: true,
    blinkColon: true,
    secondsColon: true,
    alternate: true,
    timeSeconds: 55,
    dateSeconds: 5,
    dateFormat: "date_word",
    showYear: false,
    padHour: true
  };
  var MONTHS = ["января", "февраля", "марта", "апреля", "мая", "июня",
    "июля", "августа", "сентября", "октября", "ноября", "декабря"];
  var MONTHS_SHORT = ["янв", "фев", "мар", "апр", "май", "июн",
    "июл", "авг", "сен", "окт", "ноя", "дек"];
  var WEEKDAYS = ["понедельник", "вторник", "среда", "четверг", "пятница", "суббота", "воскресенье"];
  var WEEKDAYS_SHORT = ["пн", "вт", "ср", "чт", "пт", "сб", "вс"];
  var FORMATS = ["date_dot", "date_space", "date_word", "weekday", "weekday_short"];

  var settings = Object.assign({}, DEFAULTS);
  var bindKey = "clock";
  var messageTimer = 0;
  var brightnessTimer = 0;
  var controls = {};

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
    if (raw.brightness !== undefined && isFinite(Number(raw.brightness))) {
      settings.brightness = Math.max(0, Math.min(15, Math.round(Number(raw.brightness))));
    }
    ["showSeconds", "secondsSmall", "blinkColon", "secondsColon", "alternate", "showYear", "padHour"].forEach(function (key) {
      if (raw[key] !== undefined) settings[key] = toBool(raw[key], settings[key]);
    });
    ["timeSeconds", "dateSeconds"].forEach(function (key) {
      if (raw[key] !== undefined && isFinite(Number(raw[key]))) {
        settings[key] = Math.max(1, Math.min(3600, Math.round(Number(raw[key]))));
      }
    });
    if (raw.dateFormat !== undefined && FORMATS.indexOf(String(raw.dateFormat)) >= 0) {
      settings.dateFormat = String(raw.dateFormat);
    }
  }

  function showMessage(text, isError) {
    var node = document.getElementById("message");
    if (!node) return;
    node.textContent = text || "";
    node.className = "cs-message" + (isError ? " error" : "");
    if (messageTimer) clearTimeout(messageTimer);
    messageTimer = setTimeout(function () { node.textContent = ""; }, 2200);
  }

  function syncControls() {
    if (controls.brightness) {
      controls.brightness.value = String(settings.brightness);
      var valueNode = document.getElementById("brightnessValue");
      if (valueNode) valueNode.textContent = String(settings.brightness);
    }
    ["showSeconds", "secondsSmall", "blinkColon", "secondsColon", "alternate", "showYear", "padHour"].forEach(function (key) {
      if (controls[key]) controls[key].checked = !!settings[key];
    });
    if (controls.timeSeconds) controls.timeSeconds.value = String(settings.timeSeconds);
    if (controls.dateSeconds) controls.dateSeconds.value = String(settings.dateSeconds);
    if (controls.dateFormat) controls.dateFormat.value = settings.dateFormat;
    renderPreview();
  }

  function pad2(n) { return n < 10 ? "0" + n : String(n); }

  function previewTime() {
    var text = (settings.padHour ? pad2(9) : "9") + ":05";
    if (settings.showSeconds) {
      text += settings.secondsColon ? ":" : " "; 
      text += "45";
    }
    return text;
  }

  function previewDate() {
    var format = settings.dateFormat;
    if (format === "weekday_short") return WEEKDAYS_SHORT[1];
    if (format === "weekday") return WEEKDAYS[1];
    if (format === "date_dot") return "16.12" + (settings.showYear ? ".26" : "");
    if (format === "date_space") return "16 12" + (settings.showYear ? " 26" : "");
    var full = "16 " + MONTHS[11];
    return full.length > 10 ? "16 " + MONTHS_SHORT[11] : full;
  }

  function renderPreview() {
    var timeNode = document.getElementById("previewTime");
    var dateNode = document.getElementById("previewDate");
    if (timeNode) timeNode.textContent = previewTime();
    if (dateNode) {
      dateNode.textContent = previewDate();
      dateNode.classList.toggle("off", !settings.alternate);
    }
  }

  function sendField(field, value) {
    var text = typeof value === "boolean" ? (value ? "1" : "0") : String(value);
    post("settings.set", { key: bindKey, field: field, value: text });
    showMessage("Сохранено на плате");
  }

  function start() {
    controls.brightness = document.getElementById("brightness");
    controls.timeSeconds = document.getElementById("timeSeconds");
    controls.dateSeconds = document.getElementById("dateSeconds");
    controls.dateFormat = document.getElementById("dateFormat");
    ["showSeconds", "secondsSmall", "blinkColon", "secondsColon", "alternate", "showYear", "padHour"].forEach(function (key) {
      controls[key] = document.getElementById(key);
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

    ["showSeconds", "secondsSmall", "blinkColon", "secondsColon", "alternate", "showYear", "padHour"].forEach(function (key) {
      if (!controls[key]) return;
      controls[key].addEventListener("change", function () {
        settings[key] = !!controls[key].checked;
        renderPreview();
        sendField(key, settings[key]);
      });
    });

    ["timeSeconds", "dateSeconds"].forEach(function (key) {
      if (!controls[key]) return;
      controls[key].addEventListener("change", function () {
        var raw = Math.round(Number(controls[key].value));
        if (!isFinite(raw)) raw = DEFAULTS[key];
        settings[key] = Math.max(1, Math.min(3600, raw));
        controls[key].value = String(settings[key]);
        renderPreview();
        sendField(key, settings[key]);
      });
    });

    if (controls.dateFormat) {
      controls.dateFormat.addEventListener("change", function () {
        var value = String(controls.dateFormat.value || "");
        if (FORMATS.indexOf(value) < 0) value = "date_word";
        settings.dateFormat = value;
        renderPreview();
        sendField("dateFormat", settings.dateFormat);
      });
    }

    var reset = document.getElementById("reset");
    if (reset) {
      reset.addEventListener("click", function () {
        settings = Object.assign({}, DEFAULTS);
        syncControls();
        post("settings.reset", { key: bindKey });
        showMessage("Сброшено к умолчаниям");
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
      if (values.clock && typeof values.clock === "object") {
        normalize(values.clock);
      } else if (values[bindKey] && typeof values[bindKey] === "object") {
        normalize(values[bindKey]);
      } else {
        normalize(values);
      }
      syncControls();
    });

    var title = document.getElementById("title");
    var hint = document.getElementById("hint");

    var isEmbedded = !!(window.__siaEmbedded || window.parent !== window);
    if (isEmbedded) {
      syncControls();
      try { window.parent.postMessage({ source: "sia-widget", type: "ready" }, "*"); } catch (e) {}
      return;
    }

    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      if (p.title && title) title.textContent = String(p.title);
      if (p.hint && hint) hint.textContent = String(p.hint);
      if (p.bind) bindKey = String(p.bind);
      if (p.clock) normalize(p.clock);
      syncControls();
    }).catch(function () { syncControls(); });
    syncControls();
  }

  if (document.readyState !== "loading") start();
  else document.addEventListener("DOMContentLoaded", start);
})();
