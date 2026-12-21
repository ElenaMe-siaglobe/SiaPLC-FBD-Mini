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
  function parseSteps(raw) {
    if (Array.isArray(raw)) {
      return raw.map(function (s) {
        if (typeof s === "string") return { id: s, label: s };
        return { id: s.id != null ? s.id : s.label, label: s.label != null ? s.label : String(s.id) };
      });
    }
    var text = raw == null ? "" : String(raw);
    if (!text) return [];
    return text.split("|").map(function (p) { var t = p.trim(); return { id: t, label: t }; }).filter(function (s) { return s.label; });
  }
  function apply(demo) {
    var root = document.getElementById("timeline");
    if (!root) return;
    var steps = parseSteps(demo.steps);
    if (!steps.length) steps = [{id:"Ожидание",label:"Ожидание"}];
    var fault = !!demo.fault && String(demo.fault) !== "0" && String(demo.fault).toLowerCase() !== "false";
    var active = demo.active != null ? String(demo.active) : steps[0].id;
    var activeIndex = -1;
    for (var i = 0; i < steps.length; i++) {
      if (String(steps[i].id) === active || String(steps[i].label) === active || String(i) === active) { activeIndex = i; break; }
    }
    if (activeIndex < 0) activeIndex = 0;
    root.className = "timeline" + (fault ? " fault" : "");
    root.innerHTML = "";
    steps.forEach(function (step, index) {
      var node = document.createElement("div");
      var cls = "step";
      if (!fault) {
        if (index < activeIndex) cls += " done";
        else if (index === activeIndex) cls += " active";
      }
      node.className = cls;
      var dot = document.createElement("i"); dot.className = "dot";
      var label = document.createElement("span"); label.className = "label"; label.textContent = step.label; label.title = step.label;
      node.appendChild(dot); node.appendChild(label); root.appendChild(node);
    });
  }
  function run() {
    var demo = { steps: "Ожидание|Продувка|Нагрев|Стерилизация|Готово", active: "Ожидание", fault: false };
    var query = new URLSearchParams(window.location.search || "");
    function applyQuery() {
      if (query.get("steps") != null) demo.steps = query.get("steps");
      if (query.get("active") != null) demo.active = query.get("active");
      if (query.get("fault") != null) demo.fault = query.get("fault");
    }
    applyQuery();
    window.addEventListener("message", function (event) {
      var msg = event.data; if (!msg || msg.source !== "sia-scene" || msg.type !== "values") return;
      var v = msg.values || {}; Object.keys(v).forEach(function (k) { demo[k] = v[k]; }); apply(demo);
    });
    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      if (p.steps != null) demo.steps = p.steps;
      if (p.active != null) demo.active = p.active;
      if (p.fault != null) demo.fault = p.fault;
      applyQuery(); apply(demo);
    }).catch(function () { apply(demo); });
  }
  if (document.readyState !== "loading") run(); else document.addEventListener("DOMContentLoaded", run);
})();
