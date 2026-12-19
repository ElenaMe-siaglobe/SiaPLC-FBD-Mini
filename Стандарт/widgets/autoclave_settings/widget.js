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
  function boolish(v) {
    if (v === true || v === 1) return true;
    if (v === false || v === 0 || v == null) return false;
    var t = String(v).toLowerCase();
    return t === "1" || t === "true" || t === "on" || t === "yes";
  }
  function fmt(v, dec) {
    var n = num(v, null); if (n == null) return "—";
    var d = dec == null ? 1 : dec;
    return n.toFixed(d).replace(/\.0+$/, "").replace(/(\.\d*?)0+$/, "$1").replace(".", ",");
  }
  function setText(id, text) { var el = document.getElementById(id); if (el) el.textContent = text; }
  function apply(demo) {
    var bench = boolish(demo.benchMode);
    setText("title", demo.title != null ? demo.title : "Настройки автоклава");
    setText("targetTemp", fmt(demo.targetTemp, 1) + " °C");
    setText("holdMinutes", Math.round(num(demo.holdMinutes, 0)) + " мин");
    setText("kp", fmt(demo.kp, 2));
    setText("ki", fmt(demo.ki, 2));
    setText("kd", fmt(demo.kd, 2));
    var off = num(demo.tempOffset, 0);
    setText("tempOffset", (off > 0 ? "+" : "") + fmt(off, 1) + " °C");
    setText("wifiMode", demo.wifiMode != null ? demo.wifiMode : "STA");
    setText("wifiSsid", demo.wifiSsid ? String(demo.wifiSsid) : "—");
    setText("benchMode", bench ? "Вкл" : "Выкл");
    var badge = document.getElementById("benchBadge");
    if (badge) badge.className = "as-badge" + (bench ? " on" : "");
  }
  function run() {
    var demo = { title: "Настройки автоклава", targetTemp: 121, holdMinutes: 20, kp: 2.0, ki: 0.1, kd: 0.5, tempOffset: 0, wifiSsid: "", wifiMode: "STA", benchMode: false };
    var query = new URLSearchParams(window.location.search || "");
    var queryHas = {}, liveHas = {};
    function applyQuery() {
      Object.keys(demo).forEach(function (k) { if (query.get(k) != null) { demo[k] = query.get(k); queryHas[k] = true; } });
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
