/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Поле числа: точный ввод с клавиатуры и шаги − / +. Значение — по bind, отправка — setNumber. */
(function () {
  "use strict";

  var demo = { title: "ЧИСЛО", value: 0, min: 0, max: 99999999, step: 1, unit: "", action: "setNumber" };
  var root, titleNode, unitNode, input, minus, plus;
  var liveHas = {};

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

  function limits() {
    var min = Number(demo.min);
    var max = Number(demo.max);
    if (!isFinite(min)) min = 0;
    if (!isFinite(max)) max = 99999999;
    if (max < min) max = min;
    var step = Number(demo.step);
    if (!isFinite(step) || step <= 0) step = 1;
    return { min: min, max: max, step: step };
  }

  function clamp(value) {
    var l = limits();
    if (!isFinite(value)) value = l.min;
    return Math.min(l.max, Math.max(l.min, value));
  }

  function show() {
    if (!input) return;
    var l = limits();
    input.min = String(l.min);
    input.max = String(l.max);
    input.step = String(l.step);
    titleNode.textContent = demo.title == null ? "ЧИСЛО" : demo.title;
    unitNode.textContent = demo.unit ? String(demo.unit) : "";
    if (document.activeElement !== input) {
      input.value = String(clamp(Number(demo.value)));
    }
  }

  function send(value) {
    var value2 = clamp(value);
    demo.value = value2;
    if (document.activeElement !== input) { input.value = String(value2); }
    post(demo.action || "setNumber", { value: value2, key: demo.targetKey || "" });
  }

  function start() {
    root = document.getElementById("root");
    titleNode = document.getElementById("title");
    unitNode = document.getElementById("unit");
    input = document.getElementById("value");
    minus = document.getElementById("minus");
    plus = document.getElementById("plus");

    minus.addEventListener("click", function () { send(Number(input.value) - limits().step); });
    plus.addEventListener("click", function () { send(Number(input.value) + limits().step); });

    input.addEventListener("change", function () { send(Number(input.value)); });
    input.addEventListener("keydown", function (event) {
      if (event.key === "Enter") { input.blur(); send(Number(input.value)); }
    });

    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene" || message.type !== "values") return;
      var values = message.values || {};
      Object.keys(values).forEach(function (key) { demo[key] = values[key]; liveHas[key] = true; });
      show();
    });

    show();
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", start);
  } else {
    start();
  }
})();
