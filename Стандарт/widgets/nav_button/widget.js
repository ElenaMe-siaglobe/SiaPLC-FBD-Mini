/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Кнопка перехода: значок-контур (SVG-путь 24×24) и одно действие — сообщение
   панели «перейди на страницу». Список страниц виджет не хранит: цель выбрана
   в «Параметрах» панели, а переход выполняет пульт. */
function siaWidgetJsonFetch() {
  if (window.__siaEmbedded) {
    // Встроенный виджет: параметры приходят сообщением из панели.
    return Promise.resolve({
      ok: false,
      json: function () { return Promise.resolve({}); }
    });
  }
  return fetch("widget.json", { cache: "no-store" });
}
(function () {
  // Значки — контуры 24×24, а не глифы шрифта: на встроенном экране глиф
  // зависит от шрифта платы, а путь рисуется одинаково и не «плывёт».
  var ICONS = {
    gear: [
      "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z",
      "M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 0 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 " +
        "1.65 1.65 0 0 0-1 1.51V21a2 2 0 0 1-4 0v-.09a1.65 1.65 0 0 0-1.08-1.51 1.65 1.65 0 0 0-1.82.33l-.06.06" +
        "a2 2 0 0 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 0 1 0-4h.09" +
        "a1.65 1.65 0 0 0 1.51-1.08 1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 0 1 2.83-2.83l.06.06" +
        "a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 0 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 " +
        "1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 0 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9" +
        "a1.65 1.65 0 0 0 1.51 1H21a2 2 0 0 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"
    ],
    back: ["M19 12H5", "M12 19l-7-7 7-7"],
    home: ["M3 10.5 12 3l9 7.5", "M5.5 10.5V21h13V10.5"]
  };
  var TITLES = {
    gear: "Настройки",
    back: "Назад",
    home: "На главную"
  };

  function clampNumber(value, min, max, fallback) {
    var n = Number(value);
    if (!isFinite(n)) { return fallback; }
    return Math.max(min, Math.min(max, n));
  }

  // Цвет подложки приходит как #rrggbb, а прозрачность — отдельным числом.
  // Так значок остаётся ярким, а «полупрозрачной» выглядит именно плитка.
  function rgba(color, alpha) {
    var text = String(color == null ? "" : color).trim();
    var match = /^#?([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(text);
    var a = clampNumber(alpha, 0, 1, 1);
    if (!match) { return text || "rgba(13, 25, 43, " + a + ")"; }
    var hex = match[1];
    if (hex.length === 3) { hex = hex[0] + hex[0] + hex[1] + hex[1] + hex[2] + hex[2]; }
    var r = parseInt(hex.slice(0, 2), 16);
    var g = parseInt(hex.slice(2, 4), 16);
    var b = parseInt(hex.slice(4, 6), 16);
    return "rgba(" + r + ", " + g + ", " + b + ", " + a + ")";
  }

  function drawIcon(name) {
    var svg = document.getElementById("icon");
    if (!svg) { return; }
    var paths = ICONS[name] || ICONS.gear;
    svg.innerHTML = "";
    paths.forEach(function (d) {
      var path = document.createElementNS("http://www.w3.org/2000/svg", "path");
      path.setAttribute("d", d);
      svg.appendChild(path);
    });
  }

  function apply(demo) {
    var btn = document.getElementById("btn");
    if (!btn) { return; }
    var icon = String(demo.icon || "gear");
    drawIcon(icon);
    var label = demo.label == null ? "" : String(demo.label);
    var labelEl = document.getElementById("label");
    if (labelEl) { labelEl.textContent = label; }
    btn.classList.toggle("has-label", label.length > 0);
    btn.style.background = rgba(demo.bg, demo.opacity);
    btn.style.borderRadius = clampNumber(demo.radius, 0, 40, 16) + "px";
    // «Окно» кадра красим в цвет того, на чём кнопка лежит: полупрозрачная
    // плитка просвечивает, а вокруг неё не остаётся белого прямоугольника.
    var backdrop = rgba(demo.backdrop, 1, 1);
    document.documentElement.style.background = backdrop;
    document.body.style.background = backdrop;
    var page = String(demo.targetPage == null ? "" : demo.targetPage);
    btn.title = page ? ((TITLES[icon] || "Перейти") + " · " + page) : (TITLES[icon] || "Перейти");
    btn.setAttribute("aria-label", btn.title);
    btn.dataset.page = page;
  }

  function run() {
    var demo = {
      icon: "gear", targetPage: "", label: "",
      bg: "#0d192b", backdrop: "#0a1322", radius: 16, opacity: 0.8, z: 50
    };
    var query = new URLSearchParams(window.location.search || "");
    var queryHas = {};
    var liveHas = {};

    function takeQuery() {
      Object.keys(demo).forEach(function (key) {
        if (query.get(key) == null) { return; }
        demo[key] = query.get(key);
        queryHas[key] = true;
      });
    }

    takeQuery();

    var btn = document.getElementById("btn");
    if (btn) {
      btn.addEventListener("click", function () {
        // Переход выполняет панель: у виджета нет доступа к её страницам.
        var page = btn.dataset.page || "";
        if (!page) { return; }
        try {
          window.parent.postMessage({
            source: "sia-widget",
            type: "navigate",
            page: page
          }, "*");
        } catch (e) {}
      });
    }

    window.addEventListener("message", function (event) {
      var msg = event.data;
      if (!msg || msg.source !== "sia-scene" || msg.type !== "values") { return; }
      var values = msg.values || {};
      Object.keys(values).forEach(function (key) {
        demo[key] = values[key];
        liveHas[key] = true;
      });
      apply(demo);
    });

    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var params = (w && (w.params || w.demo)) || {};
      // Живые значения и параметры панели не затираем демо-настройками виджета.
      Object.keys(params).forEach(function (key) {
        if (!queryHas[key] && !liveHas[key]) { demo[key] = params[key]; }
      });
      takeQuery();
      apply(demo);
    }).catch(function () { apply(demo); });
  }

  if (document.readyState !== "loading") { run(); }
  else { document.addEventListener("DOMContentLoaded", run); }
})();
