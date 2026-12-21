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
/* Универсальный ползунок: значение из bind, отправка action по отпускании. */
(function () {
  var demo = { title: "ЗНАЧЕНИЕ", value: 50, min: 0, max: 100, step: 1, unit: "", action: "value" };
  var root, title, range, output, dragging = false;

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

  function show() {
    if (!range || !output) return;
    var min = Number(demo.min == null ? 0 : demo.min);
    var max = Number(demo.max == null ? 100 : demo.max);
    if (max <= min) max = min + 1;
    range.min = String(min);
    range.max = String(max);
    range.step = String(Number(demo.step == null ? 1 : demo.step) || 1);
    title.textContent = demo.title == null ? "ЗНАЧЕНИЕ" : demo.title;
    if (!dragging) {
      var value = Number(demo.value);
      if (!isFinite(value)) value = min;
      value = Math.min(max, Math.max(min, value));
      range.value = String(value);
    }
    output.textContent = String(range.value) + (demo.unit ? " " + demo.unit : "");
  }

  function start() {
    root = document.getElementById("root");
    title = document.getElementById("title");
    range = document.getElementById("range");
    output = document.getElementById("value");
    range.addEventListener("pointerdown", function () { dragging = true; });
    range.addEventListener("input", function () {
      dragging = true;
      output.textContent = String(range.value) + (demo.unit ? " " + demo.unit : "");
    });
    range.addEventListener("change", function () {
      dragging = false;
      post(demo.action || "setNumber", { value: Number(range.value), key: demo.targetKey || "" });
    });
    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene" || message.type !== "values") return;
      var values = message.values || {};
      Object.keys(values).forEach(function (key) { demo[key] = values[key]; });
      show();
    });
    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      Object.keys(p).forEach(function (key) { demo[key] = p[key]; });
      show();
    }).catch(function () { show(); });
  }

  if (document.readyState !== "loading") start(); else document.addEventListener("DOMContentLoaded", start);
})();