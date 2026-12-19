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
  function isOff(v) {
    if (v === false || v === 0 || v == null) return true;
    var t = String(v).toLowerCase();
    return t === "0" || t === "false" || t === "no" || t === "off";
  }
  function apply(demo) {
    var btn = document.getElementById("btn");
    if (!btn) return;
    btn.style.visibility = "";
    btn.textContent = demo.label != null ? demo.label : "Кнопка";
    var kind = demo.kind || "ghost";
    btn.className = "action-btn kind-" + kind;
    btn.disabled = !isOff(demo.disabled) && !!demo.disabled && String(demo.disabled) !== "false" && demo.disabled !== "0";
  }
  function run() {
    var isEmbedded = !!(window.__siaEmbedded || window.parent !== window);
    var demo = { label: "Старт", kind: "primary", disabled: false, action: "" };
    var query = new URLSearchParams(window.location.search || "");
    var queryHas = {};
    var liveHas = {};
    function applyQuery() {
      if (query.get("label") != null) { demo.label = query.get("label"); queryHas.label = true; }
      if (query.get("kind") != null) { demo.kind = query.get("kind"); queryHas.kind = true; }
      if (query.get("disabled") != null) { demo.disabled = query.get("disabled"); queryHas.disabled = true; }
      if (query.get("action") != null) { demo.action = query.get("action"); queryHas.action = true; }
    }
    applyQuery();
    var btn = document.getElementById("btn");
    if (btn && isEmbedded && !Object.keys(queryHas).length) {
      // Встроены в панель: не показываем «Старт», пока не пришёл пакет значений.
      btn.style.visibility = "hidden";
    }
    if (btn) {
      btn.addEventListener("click", function () {
        if (btn.disabled) return;
        try {
          window.parent.postMessage({
            source: "sia-widget",
            type: "action",
            action: demo.action || "pulse",
            payload: { key: demo.targetKey || demo.bind || "" }
          }, "*");
        } catch (e) {}
      });
    }
    window.addEventListener("message", function (event) {
      var msg = event.data;
      if (!msg || msg.source !== "sia-scene" || msg.type !== "values") return;
      var v = msg.values || {};
      Object.keys(v).forEach(function (k) { demo[k] = v[k]; liveHas[k] = true; });
      apply(demo);
    });
    if (isEmbedded) {
      // Готовы и ждём первый sia-scene:values от Пульта.
      try { window.parent.postMessage({ source: "sia-widget", type: "ready" }, "*"); } catch (e) {}
      if (Object.keys(queryHas).length) apply(demo);
      return;
    }
    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      // Живые значения и параметры панели не затираем демо-настройками виджета:
      // на медленной плате widget.json приходит позже первого пакета значений.
      Object.keys(p).forEach(function (k) { if (!queryHas[k] && !liveHas[k]) demo[k] = p[k]; });
      applyQuery(); apply(demo);
    }).catch(function () { apply(demo); });
  }
  if (document.readyState !== "loading") run(); else document.addEventListener("DOMContentLoaded", run);
})();
