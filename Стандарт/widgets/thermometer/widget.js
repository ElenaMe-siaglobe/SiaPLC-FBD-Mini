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
  function num(v, fb) { var n = Number(String(v == null ? "" : v).replace(",", ".")); return isFinite(n) ? n : fb; }
  function clamp(v, a, b) { return Math.max(a, Math.min(b, v)); }
  function fmt(v, d) {
    var n = num(v, null); if (n == null) return "—";
    var dec = num(d, 1); dec = Math.max(0, Math.min(3, Math.round(dec)));
    return n.toFixed(dec).replace(".", ",");
  }
  function apply(demo) {
    var title = document.getElementById("title");
    var value = document.getElementById("value");
    var unit = document.getElementById("unit");
    var merc = document.getElementById("merc");
    var minLabel = document.getElementById("minLabel");
    var maxLabel = document.getElementById("maxLabel");
    var mn = num(demo.min, 0), mx = num(demo.max, 140);
    if (mx <= mn) mx = mn + 1;
    var v = num(demo.value, mn);
    var p = clamp((v - mn) / (mx - mn) * 100, 0, 100);
    if (title) title.textContent = demo.title != null ? demo.title : "";
    if (value) value.textContent = fmt(v, demo.decimals);
    if (unit) unit.textContent = demo.unit != null ? demo.unit : "";
    if (merc) merc.style.height = Math.max(4, p) + "%";
    if (minLabel) minLabel.textContent = fmt(mn, 0);
    if (maxLabel) maxLabel.textContent = fmt(mx, 0);
  }
  function run() {
    var demo = { title: "Температура", value: 22, unit: "°C", min: 0, max: 140, decimals: 1 };
    var query = new URLSearchParams(window.location.search || "");
    var queryHas = {}, liveHas = {};
    function applyQuery() {
      ["title","value","unit","min","max","decimals"].forEach(function (k) {
        if (query.get(k) != null) { demo[k] = query.get(k); queryHas[k] = true; }
      });
    }
    applyQuery(); apply(demo);
    window.addEventListener("message", function (event) {
      var msg = event.data;
      if (!msg || msg.source !== "sia-scene" || msg.type !== "values") return;
      var v = msg.values || {};
      Object.keys(v).forEach(function (k) { demo[k] = v[k]; liveHas[k] = true; });
      apply(demo);
    });
    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      Object.keys(p).forEach(function (k) { if (!queryHas[k] && !liveHas[k]) demo[k] = p[k]; });
      apply(demo);
    }).catch(function () { apply(demo); });
  }
  if (document.readyState !== "loading") run(); else document.addEventListener("DOMContentLoaded", run);
})();
