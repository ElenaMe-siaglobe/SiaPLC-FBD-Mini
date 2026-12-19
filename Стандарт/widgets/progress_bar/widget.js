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
  function apply(demo) {
    var max = num(demo.max, 100); if (max <= 0) max = 100;
    var val = num(demo.value, 0);
    var pct = Math.max(0, Math.min(100, (val / max) * 100));
    var title = document.getElementById("title");
    var v = document.getElementById("val");
    var hint = document.getElementById("hint");
    var fill = document.getElementById("fill");
    if (title) title.textContent = demo.title || "Прогресс";
    if (v) v.textContent = Math.round(pct) + (demo.unit || "%");
    if (hint) hint.textContent = demo.hint != null ? demo.hint : "";
    if (fill) fill.style.width = pct + "%";
  }
  function run() {
    var demo = { title: "Программа", value: 0, max: 100, unit: "%", hint: "ожидание" };
    var query = new URLSearchParams(window.location.search || "");
    function applyQuery() { ["title","value","max","unit","hint"].forEach(function(k){ if (query.get(k)!=null) demo[k]=query.get(k); }); }
    applyQuery();
    window.addEventListener("message", function (e) {
      var m = e.data; if (!m || m.source !== "sia-scene" || m.type !== "values") return;
      var v = m.values || {}; Object.keys(v).forEach(function(k){ demo[k]=v[k]; }); apply(demo);
    });
    siaWidgetJsonFetch().then(function(r){return r.json();}).then(function(w){
      var p=(w&&(w.params||w.demo))||{}; Object.keys(p).forEach(function(k){ demo[k]=p[k]; }); applyQuery(); apply(demo);
    }).catch(function(){ apply(demo); });
  }
  if (document.readyState !== "loading") run(); else document.addEventListener("DOMContentLoaded", run);
})();
