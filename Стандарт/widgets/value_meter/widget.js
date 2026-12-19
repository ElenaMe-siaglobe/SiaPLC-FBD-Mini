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
(function () {
  function num(value, fallback) {
    var n = Number(String(value == null ? "" : value).replace(",", "."));
    return isFinite(n) ? n : fallback;
  }

  function apply(demo) {
    var min = num(demo.min, 0);
    var max = num(demo.max, 100);
    if (max <= min) max = min + 1;
    var value = num(demo.value, min);
    var decimals = Math.max(0, Math.min(3, Math.round(num(demo.decimals, 0))));
    var clamped = Math.max(min, Math.min(max, value));
    var pct = ((clamped - min) / (max - min)) * 100;

    var title = document.getElementById("title");
    var valueEl = document.getElementById("value");
    var unitEl = document.getElementById("unit");
    var fill = document.getElementById("fill");
    var minEl = document.getElementById("min");
    var maxEl = document.getElementById("max");

    if (title) title.textContent = demo.title || "Значение";
    if (valueEl) valueEl.textContent = value.toFixed(decimals).replace(".", ",");
    if (unitEl) unitEl.textContent = demo.unit || "";
    if (fill) fill.style.width = pct + "%";
    if (minEl) minEl.textContent = String(min);
    if (maxEl) maxEl.textContent = String(max);
  }

  function run() {
    var demo = { title: "Уровень", value: 42, unit: "%", min: 0, max: 100, decimals: 0 };
    var query = new URLSearchParams(window.location.search || "");

    function applyQuery() {
      ["title", "value", "unit", "min", "max", "decimals"].forEach(function (key) {
        if (query.get(key) != null) demo[key] = query.get(key);
      });
    }
    applyQuery();

    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene" || message.type !== "values") return;
      var values = message.values || {};
      Object.keys(values).forEach(function (key) { demo[key] = values[key]; });
      apply(demo);
    });

    siaWidgetJsonFetch()
      .then(function (r) { return r.json(); })
      .then(function (widget) {
        var p = (widget && (widget.params || widget.demo)) || {};
        Object.keys(p).forEach(function (key) { if (demo[key] !== undefined || key in demo) demo[key] = p[key]; });
        applyQuery();
        apply(demo);
      })
      .catch(function () { apply(demo); });
  }

  if (document.readyState !== "loading") run();
  else document.addEventListener("DOMContentLoaded", run);
})();
