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
  function esc(value) {
    return String(value == null ? "" : value)
      .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
  }

  function numeric(value) {
    if (value == null || value === "") {
      return null;
    }

    var number = Number(String(value).replace(",", "."));
    return isFinite(number) ? number : null;
  }

  function format(value, decimals) {
    var number = numeric(value);
    if (number == null) {
      return "—";
    }

    var digits = decimals == null ? 1 : Number(decimals);
    if (!isFinite(digits) || digits < 0) { digits = 1; }
    if (digits > 3) { digits = 3; }

    return number.toFixed(digits).replace(".", ",");
  }

  function isOff(value) {
    if (value == null) {
      return false;
    }

    var text = String(value).toLowerCase();
    return text === "0" || text === "false" || text === "no" || text === "off";
  }

  function applyChrome(demo, query) {
    var root = document.querySelector(".temperature-big");
    var card = demo.card !== false;
    var background = demo.background !== false;

    if (query.get("card") != null) {
      card = !isOff(query.get("card"));
    }
    var bg = query.get("background");
    if (bg == null) { bg = query.get("bg"); }
    if (bg != null) {
      background = !isOff(bg);
    }
    if (isOff(query.get("chrome"))) {
      card = false;
      background = false;
    }

    if (root) { root.classList.toggle("no-card", !card); }
    document.body.classList.toggle("no-background", !background);
  }

  function apply(demo, query) {
    var number = numeric(demo.value);
    var text = format(demo.value, demo.decimals);
    var label = document.getElementById("label");
    var node = document.getElementById("value");
    var unit = document.getElementById("unit");

    if (label) { label.textContent = demo.title || "ТЕМПЕРАТУРА"; }
    if (node) { node.innerHTML = text; }
    if (unit) { unit.textContent = demo.unit || "°C"; }

    var root = document.querySelector(".temperature-big");
    if (root) {
      root.style.visibility = "";
      // Пороги приходят из props панели (warnHigh/alarmHigh), а демо и живой
      // режим могут прислать короткие warn/alarm. Понимаем оба имени.
      var warnRaw = demo.warn != null && demo.warn !== "" ? demo.warn : demo.warnHigh;
      var alarmRaw = demo.alarm != null && demo.alarm !== "" ? demo.alarm : demo.alarmHigh;
      var alarm = demo.sensorValid === false || number == null
        || (alarmRaw != null && alarmRaw !== "" && number >= Number(alarmRaw));
      var warn = !alarm && warnRaw != null && warnRaw !== "" && number >= Number(warnRaw);
      root.classList.toggle("alarm", !!alarm);
      root.classList.toggle("warn", !!warn);
      // Тепло — цветом: рамка и единицы измерения становятся тёплыми, пока
      // нагреватель включён. Без сигнала heating класс просто отсутствует.
      var heating = demo.heating === true || demo.heating === 1
        || demo.heating === "1" || demo.heating === "true";
      root.classList.toggle("heating", heating);
    }

    applyChrome(demo, query);
  }

  function applyQuery(demo, query) {
    if (query.get("value") != null) { demo.value = query.get("value"); }
    if (query.get("title") != null) { demo.title = query.get("title"); }
    if (query.get("unit") != null) { demo.unit = query.get("unit"); }

    var decimals = query.get("decimals");
    if (decimals != null && decimals !== "") { demo.decimals = Number(decimals); }

    var warn = query.get("warnHigh");
    if (warn != null && warn !== "") { demo.warn = Number(warn); }

    var alarm = query.get("alarmHigh");
    if (alarm != null && alarm !== "") { demo.alarm = Number(alarm); }
  }

  function run() {
    var isEmbedded = !!(window.__siaEmbedded || window.parent !== window);
    var demo = {
      type: "temperature_big",
      title: "ТЕМПЕРАТУРА",
      value: 22.2,
      unit: "°C",
      decimals: 1,
      card: true,
      background: true
    };
    var query = new URLSearchParams(window.location.search || "");
    applyQuery(demo, query);

    if (isEmbedded) {
      // До первого sia-scene:values не показываем «ТЕМПЕРАТУРА 22,2 °C».
      var hidden = document.querySelector(".temperature-big");
      if (hidden) hidden.style.visibility = "hidden";
    }

    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene" || message.type !== "values") { return; }
      var values = message.values || {};
      demo.__live = demo.__live || {};
      Object.keys(values).forEach(function (key) {
        demo[key] = values[key];
        demo.__live[key] = values[key];
      });
      apply(demo, query);
    });

    if (isEmbedded) {
      try { window.parent.postMessage({ source: "sia-widget", type: "ready" }, "*"); } catch (e) {}
      return;
    }

    siaWidgetJsonFetch()
      .then(function (response) { return response.json(); })
      .then(function (widget) {
        if (widget && widget.demo) {
          demo.title = widget.demo.title || demo.title;
          demo.value = widget.demo.value != null ? widget.demo.value : demo.value;
          demo.unit = widget.demo.unit || demo.unit;
          demo.decimals = widget.demo.decimals != null ? widget.demo.decimals : demo.decimals;
          demo.card = widget.demo.card !== false;
          demo.background = widget.demo.background !== false;
        }
        if (widget && widget.params) {
          var parameters = widget.params;
          if (parameters.title) { demo.title = parameters.title; }
          if (parameters.unit) { demo.unit = parameters.unit; }
          if (parameters.decimals != null) { demo.decimals = parameters.decimals; }
          if (parameters.warnHigh != null) { demo.warn = parameters.warnHigh; }
          if (parameters.alarmHigh != null) { demo.alarm = parameters.alarmHigh; }
        }
        if (demo.__live) {
          Object.keys(demo.__live).forEach(function (key) { demo[key] = demo.__live[key]; });
        }
        applyQuery(demo, query);
        apply(demo, query);
      })
      .catch(function () {
        if (demo.__live) {
          Object.keys(demo.__live).forEach(function (key) { demo[key] = demo.__live[key]; });
        }
        applyQuery(demo, query);
        apply(demo, query);
      });
  }

  if (document.readyState !== "loading") {
    run();
  } else {
    document.addEventListener("DOMContentLoaded", run);
  }
})();
