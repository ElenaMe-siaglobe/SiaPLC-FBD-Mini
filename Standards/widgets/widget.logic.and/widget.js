/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio / SiaPLC-FBD-Bench (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Гибрид «И»: тот же логический блок, но живой — входы нажимаются, результат виден.
   Два вида: «с текстом» (как раньше, с подписями) и «компактный» (только пины и 0/1).
   Вид выбирает человек маленькой кнопкой в углу; выбор запоминается. */
(function () {
  var VARIANTS = ["text", "compact"];

  var state = { title: "И", variant: "text", in1: false, in2: false, q: false, human: null };

  function el(id) { return document.getElementById(id); }

  function bool(value) {
    if (value === true || value === 1) return true;
    if (value === false || value === 0 || value == null) return false;
    var text = String(value).toLowerCase();
    return text === "1" || text === "true" || text === "on" || text === "yes";
  }

  function draw() {
    state.q = !!(state.in1 && state.in2);
    var compact = state.variant === "compact";

    var card = el("card");
    if (card) card.setAttribute("data-variant", state.variant);

    paintInput("in1", state.in1, compact);
    paintInput("in2", state.in2, compact);

    var out = el("out");
    if (out) out.classList.toggle("on", state.q);
    var valOut = out && out.querySelector(".and-val-out");
    if (valOut) valOut.textContent = compact ? (state.q ? "1" : "0") : (state.q ? "ВКЛ" : "ВЫКЛ");

    if (state.human) {
      var p = el("tipProblem"), h = el("tipHow"), t = el("tipTip");
      if (p) p.textContent = state.human.problem || "";
      if (h) h.textContent = state.human.how || "";
      if (t) t.textContent = state.human.tip || "";
    }
  }

  function paintInput(id, on, compact) {
    var button = el(id);
    if (!button) return;
    button.classList.toggle("on", on);
    var value = button.querySelector(".and-val");
    if (value) value.textContent = compact ? (on ? "1" : "0") : (on ? "ВКЛ" : "ВЫКЛ");
  }

  function post(action, payload) {
    try {
      window.parent.postMessage({
        source: "sia-widget",
        type: "action",
        action: action,
        payload: payload || {}
      }, "*");
    } catch (error) { /* виджет может жить и в одиночку */ }
  }

  function toggle(pin) {
    state[pin] = !state[pin];
    draw();
    post("and.input", { pin: pin, value: state[pin] });
    post("and.result", { q: state.q });
  }

  function cycleVariant() {
    var index = VARIANTS.indexOf(state.variant);
    state.variant = VARIANTS[(index + 1) % VARIANTS.length];
    try { localStorage.setItem("widget.logic.and.variant", state.variant); } catch (error) { /* без памяти */ }
    draw();
    post("and.variant", { variant: state.variant });
  }

  function wire() {
    var b1 = el("in1"), b2 = el("in2"), swap = el("swapBtn"), info = el("infoBtn");
    if (b1) b1.addEventListener("click", function () { toggle("in1"); });
    if (b2) b2.addEventListener("click", function () { toggle("in2"); });
    if (swap) swap.addEventListener("click", cycleVariant);
    if (info) info.addEventListener("click", function () {
      var tip = el("tip");
      if (tip) tip.hidden = !tip.hidden;
    });
  }

  function applyValues(values) {
    Object.keys(values || {}).forEach(function (key) {
      if (key === "in1" || key === "in2") state[key] = bool(values[key]);
      else if (key === "q") state.q = bool(values[key]);
      else if (key === "variant" && VARIANTS.indexOf(String(values[key])) >= 0) state.variant = String(values[key]);
      else if (key === "title") state.title = String(values[key]);
    });
    draw();
  }

  function run() {
    var query = new URLSearchParams(window.location.search || "");
    if (query.get("variant") && VARIANTS.indexOf(query.get("variant")) >= 0) state.variant = query.get("variant");
    if (query.get("title")) state.title = query.get("title");
    try {
      var saved = localStorage.getItem("widget.logic.and.variant");
      if (saved && VARIANTS.indexOf(saved) >= 0) state.variant = saved;
    } catch (error) { /* без памяти */ }

    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene") return;
      if (message.type === "values") applyValues(message.values);
      if (message.type === "params") applyValues(message.params);
    });

    var loader = window.__siaEmbedded
      ? Promise.resolve({ ok: false, json: function () { return Promise.resolve({}); } })
      : fetch("widget.json", { cache: "no-store" });

    loader
      .then(function (r) { return r.json(); })
      .then(function (widget) {
        var p = (widget && (widget.params || widget.demo)) || {};
        if (p.title != null) state.title = p.title;
        if (p.variant && VARIANTS.indexOf(p.variant) >= 0) state.variant = p.variant;
        if (p.in1 != null) state.in1 = bool(p.in1);
        if (p.in2 != null) state.in2 = bool(p.in2);
        state.human = (widget && widget.human) || null;
      })
      .catch(function () { /* параметров нет — работаем на значениях по умолчанию */ })
      .then(function () { wire(); draw(); });
  }

  if (document.readyState !== "loading") run();
  else document.addEventListener("DOMContentLoaded", run);
})();
