/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Вкладка «Стенд»: виртуальные датчики и имитация аварий. Данные — из /api/state
// (плата) или /hmi/api/state (демо-студия); команды идут через родительскую панель.
(function () {
  "use strict";

  var state = null;
  var apiBase = "";
  var caseParam = "";
  var pollTimer = 0;

  function el(id) { return document.getElementById(id); }

  function esc(value) {
    return String(value == null ? "" : value)
      .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function post(action, payload) {
    try {
      window.parent.postMessage({ source: "sia-widget", type: "action", action: action, payload: payload || {} }, "*");
    } catch (e) {}
  }

  function setStatus(text, tone) {
    var node = el("bp-status");
    if (!node) return;
    node.textContent = text || "";
    node.className = "bp-status" + (tone ? " " + tone : "");
  }

  function detectCase() {
    var fromSelf = new URLSearchParams(window.location.search || "").get("case") || "";
    if (fromSelf) return fromSelf;
    try {
      return new URL(document.referrer || "").searchParams.get("case") || "";
    } catch (e) {
      return "";
    }
  }

  function withCase(path) {
    if (!caseParam) return path;
    return path + (path.indexOf("?") >= 0 ? "&" : "?") + "case=" + encodeURIComponent(caseParam);
  }

  var lastBenchSignature = null;   // чтобы не перерисовывать DOM без изменений

  function load() {

    var unchanged = false;
    var candidates = ["/api", "/hmi/api"];
    var index = 0;

    function next() {
      if (index >= candidates.length) {
        setStatus("Нет связи с платой/демо-сервером", "bad");
        return Promise.resolve(false);
      }

      var base = candidates[index++];
      return fetch(withCase(base + "/state"), { cache: "no-store" })
        .then(function (response) {
          if (!response.ok) return null;
          return response.json();
        })
        .then(function (json) {
          // Стенд может быть отключён и без списка датчиков — это не ошибка.
          if (json && json.bench) {
            state = json;
            apiBase = base;
            // Одинаковое состояние не перерисовываем: иначе виджет «дёргается» каждые 3 с.
            var signature = JSON.stringify(json.bench);
            if (signature === lastBenchSignature) { unchanged = true; return true; }
            lastBenchSignature = signature;
            return true;
          }
          return next();
        })
        .catch(function () { return next(); });
    }

    return next().then(function (ok) {
      // Перерисовываем только когда данные реально изменились.
      if (ok && !unchanged) { render(); }
      return ok;
    });
  }

  function benchEnabled() {
    return !!(state && state.bench && state.bench.enabled);
  }

  function sensors() {
    return (state && state.bench && state.bench.sensors) || [];
  }

  function values() {
    return (state && state.values) || {};
  }

  function renderToggle() {
    var button = el("bp-toggle");
    var warn = el("bp-warn");
    var guard = el("bp-guard");
    var hasSensors = sensors().length > 0;
    if (button) {
      // Без виртуальных датчиков переключать нечего — стенд для этого устройства не нужен.
      button.hidden = !hasSensors;
      if (hasSensors) {
        var on = benchEnabled();
        button.textContent = on ? "СТЕНД ВКЛЮЧЁН" : "СТЕНД ВЫКЛ";
        button.className = "bp-toggle" + (on ? " on" : "");
      }
    }
    if (warn) warn.hidden = !hasSensors || !benchEnabled();
    if (guard) guard.hidden = !hasSensors;
  }

  function renderSensors() {
    var node = el("bp-sensors");
    if (!node) return;
    var list = sensors();
    if (!list.length) {
      node.innerHTML = '<div class="bp-hint">Для этого устройства виртуальные датчики не используются — стенд не нужен.</div>';
      return;
    }

    var current = values();
    node.innerHTML = list.map(function (sensor) {
      var id = String(sensor.id || "");
      var faulted = !!sensor.fault;
      var raw = sensor.value;
      if (raw == null && id === "ntc1") raw = current.temperature;
      var shown = faulted ? "обрыв/КЗ" : (raw == null ? "—" : Number(raw).toFixed(1) + " °C");
      return '<div class="bp-sensor" data-sensor="' + esc(id) + '">' +
        '<div class="bp-sensor-head"><span class="bp-sensor-name">' + esc(sensor.label || id) + "</span>" +
        '<span class="bp-sensor-kind">' + esc(sensor.kind || "датчик") + "</span>" +
        '<span class="bp-sensor-value' + (faulted ? " bad" : "") + '">' + esc(shown) + "</span></div>" +
        '<div class="bp-sensor-row">' +
          '<input type="number" inputmode="decimal" step="' + esc(sensor.step == null ? 0.5 : sensor.step) + '"' +
            ' min="' + esc(sensor.min == null ? -40 : sensor.min) + '" max="' + esc(sensor.max == null ? 200 : sensor.max) + '"' +
            ' value="' + esc(raw == null ? 25 : raw) + '" data-temp="' + esc(id) + '" aria-label="Температура ' + esc(id) + '">' +
          '<button class="bp-btn primary" type="button" data-apply="' + esc(id) + '">Задать</button>' +
          '<button class="bp-btn ' + (faulted ? "bad" : "danger") + '" type="button" data-fault="' + esc(id) + '" data-on="' + (faulted ? "0" : "1") + '">' +
            (faulted ? "Исправить" : "Обрыв/КЗ") +
          "</button>" +
        "</div></div>";
    }).join("");
  }

  function renderState() {
    var node = el("bp-state");
    if (!node) return;
    node.hidden = sensors().length === 0;
    var v = values();
    var parts = [];
    parts.push("Состояние: " + (v.stageText || v.stage || "—"));
    if (v.temperature != null) parts.push("датчик " + Number(v.temperature).toFixed(1) + " °C");
    if (v.fault) parts.push("АВАРИЯ: " + (v.faultText || "сработала защита"));
    node.textContent = parts.join(" · ");
  }

  function render() {
    renderToggle();
    renderSensors();
    renderState();
  }

  function refreshSoon() {
    setTimeout(function () { load(); }, 600);
  }

  function onClick(event) {
    var target = event.target;
    if (!target || !target.closest) return;

    if (target.closest("#bp-toggle")) {
      var enabled = !benchEnabled();
      post("bench.set", { enabled: enabled });
      setStatus(enabled ? "Стенд включается…" : "Стенд выключается…", "");
      refreshSoon();
      return;
    }

    if (target.closest("#bp-reset")) {
      post("reset", {});
      setStatus("Сброс защиты…", "");
      refreshSoon();
      return;
    }

    var apply = target.closest("[data-apply]");
    if (apply) {
      var id = apply.getAttribute("data-apply");
      var input = document.querySelector('[data-temp="' + id + '"]');
      var value = input ? Number(String(input.value || "").replace(",", ".")) : NaN;
      if (!isFinite(value)) {
        setStatus("Нужна температура числом", "bad");
        return;
      }
      post("bench.temperature", { sensor: id, value: value });
      setStatus("Задано " + value + " °C", "ok");
      refreshSoon();
      return;
    }

    var fault = target.closest("[data-fault]");
    if (fault) {
      var sensorId = fault.getAttribute("data-fault");
      var enable = fault.getAttribute("data-on") === "1";
      post("bench.fault", { sensor: sensorId, enabled: enable });
      setStatus(enable ? "Имитация обрыва включена" : "Имитация обрыва выключена", "");
      refreshSoon();
    }
  }

  function init() {
    caseParam = detectCase();
    document.addEventListener("click", onClick);
    load();
    pollTimer = setInterval(load, 3000);
    var lastIncomingState = null;   // защита от перерисовки на каждое сообщение панели
    window.addEventListener("message", function (event) {
      var data = event.data || {};
      if (data.source === "sia-scene" && data.state) {
        var incoming = JSON.stringify(data.state);
        if (incoming === lastIncomingState) { return; }
        lastIncomingState = incoming;
        state = data.state;
        render();
      }
    });
  }

  init();
})();
