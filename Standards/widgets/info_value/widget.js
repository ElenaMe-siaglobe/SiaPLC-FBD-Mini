/* SiaGlobe: параметры виджета. В srcdoc-встраивании (панель/HMI) widget.json
   запрашивать нельзя — относительный URL уходит в корень и даёт 404;
   параметры приходят сообщением из панели. */
function siaWidgetJsonFetch() {
  if (window.__siaEmbedded || window.parent !== window) {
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
  function apply(demo) {
    var card = document.getElementById("card");
    var label = document.getElementById("label");
    var value = document.getElementById("value");
    var unit = document.getElementById("unit");
    var hint = document.getElementById("hint");
    if (card) {
      card.style.visibility = "";
      card.setAttribute("data-tone", demo.tone || "normal");
      if (demo.size) { card.setAttribute("data-size", demo.size); }
      else { card.removeAttribute("data-size"); }
      var p = Number(demo.padding);
      if (!isNaN(p)) card.style.padding = Math.max(0, p) + "px";
      var pl = Number(demo.paddingLeft);
      if (!isNaN(pl)) card.style.paddingLeft = Math.max(0, pl) + "px";
    }
    if (label) label.textContent = demo.label != null ? demo.label : "";
    if (value) value.textContent = demo.value != null ? demo.value : "—";
    if (unit) unit.textContent = demo.unit != null ? demo.unit : "";
    if (hint) hint.textContent = demo.hint != null ? demo.hint : "";
  }
  function run() {
    var isEmbedded = !!(window.__siaEmbedded || window.parent !== window);
    var demo = { label: "Цель", value: "121", unit: "°C", hint: "по программе", tone: "normal", padding: 6, paddingLeft: 6 };
    var query = new URLSearchParams(window.location.search || "");
    var queryHas = {};
    var liveHas = {};
    function applyQuery() {
      ["label", "value", "unit", "hint", "tone", "size", "padding", "paddingLeft"].forEach(function (k) {
        if (query.get(k) != null) { demo[k] = query.get(k); queryHas[k] = true; }
      });
    }
    applyQuery();
    var card = document.getElementById("card");
    if (isEmbedded) {
      // Не рисуем «Цель 121 °C» до прихода значений от Пульта.
      if (card) card.style.visibility = "hidden";
    } else {
      apply(demo);
    }
    window.addEventListener("message", function (event) {
      var msg = event.data;
      if (!msg || msg.source !== "sia-scene" || msg.type !== "values") return;
      var v = msg.values || {};
      Object.keys(v).forEach(function (k) { demo[k] = v[k]; liveHas[k] = true; });
      apply(demo);
    });
    if (isEmbedded) {
      try { window.parent.postMessage({ source: "sia-widget", type: "ready" }, "*"); } catch (e) {}
      return;
    }
    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      Object.keys(p).forEach(function (k) { if (!queryHas[k] && !liveHas[k]) demo[k] = p[k]; });
      apply(demo);
    }).catch(function () { /* defaults/query already applied */ });
  }
  if (document.readyState !== "loading") run(); else document.addEventListener("DOMContentLoaded", run);
})();
