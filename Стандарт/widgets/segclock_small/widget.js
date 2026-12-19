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
  var SEG_MAP = {
    "0": "abcdef", "1": "bc", "2": "abged", "3": "abgcd", "4": "fgbc", "5": "afgcd",
    "6": "afgedc", "7": "abc", "8": "abcdefg", "9": "abcdfg", "-": "g", " ": ""
  };

  var state = {
    format: "HH:MM:SS",
    // Секунды: auto — как записано в формате (старые панели), yes/no — выбор человека.
    seconds: "auto",
    seconds_small: true,
    // Демо-часы: учебное время для сборки панели, схема в этом режиме не участвует.
    demo: false,
    blink: true,
    size: 150,
    color: "#ffd166",
    deviceTime: ""
  };

  function pad(n) { return String(n).padStart(2, "0"); }

  function localTime() {
    var d = new Date();
    return pad(d.getHours()) + ":" + pad(d.getMinutes()) + ":" + pad(d.getSeconds());
  }

  // Демонстрационное время: начинается с 10:09:30 и идёт, чтобы панель выглядела живой.
  var demoBase = Date.now();
  var DEMO_START = 10 * 3600 + 9 * 60 + 30;
  function demoTime() {
    var total = (DEMO_START + Math.floor((Date.now() - demoBase) / 1000)) % 86400;
    return pad(Math.floor(total / 3600)) + ":" + pad(Math.floor(total / 60) % 60) + ":" + pad(total % 60);
  }

  // Время платы важнее часов браузера: по нему видно, что NTP сработал.
  function currentTime() {
    if (state.demo === true) { return demoTime(); }
    var t = String(state.deviceTime || "");
    return /^\d\d:\d\d:\d\d$/.test(t) ? t : localTime();
  }

  function cell(ch) {
    if (ch === ":") { return '<div class="seg-digit seg-colon"></div>'; }
    if (ch === ".") { return '<div class="seg-digit seg-dot"></div>'; }
    var lit = SEG_MAP[ch] != null ? SEG_MAP[ch] : "";
    var bars = "";
    ["a", "b", "c", "d", "e", "f", "g"].forEach(function (s) {
      bars += '<i class="seg-bar seg-' + s + (lit.indexOf(s) >= 0 ? " on" : "") + '"></i>';
    });
    return '<div class="seg-digit">' + bars + "</div>";
  }

  function cells(str) {
    return String(str || "").split("").map(cell).join("");
  }

  // Секунды: человек может прямо сказать «да» или «нет»; пока не сказал — решает формат.
  function secondsPref() {
    var value = String(state.seconds == null ? "auto" : state.seconds).toLowerCase();
    if (value === "yes" || value === "true" || value === "1" || value === "да") { return "yes"; }
    if (value === "no" || value === "false" || value === "0" || value === "нет") { return "no"; }
    return "auto";
  }

  // Формат строки: HH:MM — только часы и минуты, HH:MM:SS — с секундами.
  function showSeconds() {
    var pref = secondsPref();
    if (pref === "no") { return false; }
    if (pref === "yes") { return true; }
    return String(state.format || "").toUpperCase().indexOf("SS") >= 0;
  }

  // Размер считаем от карточки: цифры + двоеточие (+ секунды, если они есть).
  // Никаких transform-пересчётов на каждый тик — поэтому картинка не дёргается.
  function fitSize() {
    var host = document.getElementById("wb");
    if (!host) { return; }
    var w = host.clientWidth || 0;
    var h = host.clientHeight || 0;
    if (w <= 0 || h <= 0) { return; }
    var sec = showSeconds();
    var small = !!state.seconds_small;
    var big = sec && !small ? 8 : 4;
    var colons = sec && !small ? 2 : 1;
    // Ширина карточки: цифры, двоеточия, зазоры между сегментами и поля 12+12.
    var units = big + colons * 0.18 + (big + colons - 1) * 0.20 + (sec && small ? 1.45 : 0);
    var byWidth = (w - 24 - (sec && small ? 14 : 0)) / units;
    // Высота: цифра = px*1.7, плюс поля карточки (8 сверху и снизу) и рамка.
    var byHeight = (h - 18) / 1.7;
    var px = Math.floor(Math.min(byWidth, byHeight));
    if (px < 24) { px = 24; }
    if (px > 240) { px = 240; }
    state.size = px;
  }

  function render() {
    var host = document.getElementById("wb");
    if (!host) { return; }

    var time = currentTime();
    fitSize();
    var px = parseFloat(state.size);
    if (!(px > 0)) { px = 150; }
    px = Math.round(px);

    // Один блок: часы и секунды не могут разъехаться по строкам.
    // Секунды справа и меньше — через zoom, чтобы они занимали меньше места в раскладке.
    var wrapStyle = "display:inline-flex;flex-wrap:nowrap;align-items:center;justify-content:center;" +
      "gap:12px;margin:0 auto;white-space:nowrap;max-width:none;" +
      "--seg-color:" + state.color + ";--seg-w:" + px + "px;--seg-h:" + Math.round(px * 1.7) + "px";
    var bigStyle = "flex:0 0 auto";
    var smallStyle = "flex:0 0 auto;align-self:center;zoom:0.55;margin-left:-4px";
    var sec = showSeconds();
    var smallSec = !!state.seconds_small;
    var text = "";
    if (sec && !smallSec) {
      // Формат с полными секундами: одна карточка, все цифры одного роста.
      text = '<div class="seg-display" style="' + bigStyle + '">' + cells(time.slice(0, 8)) + "</div>";
    } else if (sec) {
      text = '<div class="seg-display" style="' + bigStyle + '">' + cells(time.slice(0, 5)) + "</div>" +
        '<span class="seg-display seg-small" style="' + smallStyle + '">' + cells(time.slice(6)) + "</span>";
    } else {
      // Тихие домашние часы: только часы и минуты, без бегущих секунд.
      text = '<div class="seg-display" style="' + bigStyle + '">' + cells(time.slice(0, 5)) + "</div>";
    }
    var inner = '<div class="seg-wrap' + (state.blink ? " seg-blink" : "") + '" style="' + wrapStyle + '">' +
      text +
      "</div>";    if (host.dataset.rendered !== inner) {
      host.dataset.rendered = inner;
      host.innerHTML = inner;
    }
  }

  function apply(demo) {
    var wasDemo = state.demo === true;
    var host = document.getElementById("wb");
    if (host) { host.style.visibility = ""; }
    ["format", "seconds", "seconds_small", "demo", "blink", "size", "color"].forEach(function (k) {
      if (demo[k] != null) { state[k] = demo[k]; }
    });
    if (typeof state.seconds_small === "string") {
      state.seconds_small = state.seconds_small === "true" || state.seconds_small === "1";
    }
    if (typeof state.blink === "string") {
      state.blink = state.blink === "true" || state.blink === "1";
    }
    if (typeof state.demo === "string") {
      state.demo = state.demo === "true" || state.demo === "1" || state.demo === "да";
    }
    // Демо включили — отсчёт начинается заново с учебного времени.
    if (state.demo === true && !wasDemo) { demoBase = Date.now(); }
    render();
  }

  function run() {
    var isEmbedded = !!(window.__siaEmbedded || window.parent !== window);
    // Встроены в панель: не рисуем часы, пока Пульт не прислал format/значения.
    var readyToRender = !isEmbedded;
    var demo = {
      format: "HH:MM:SS", seconds: "auto", seconds_small: true, demo: false,
      blink: true, size: 150, color: "#ffd166"
    };
    var query = new URLSearchParams(window.location.search || "");
    var queryHas = {};
    var liveHas = {};

    ["format", "seconds", "seconds_small", "demo", "blink", "size", "color", "bind"].forEach(function (k) {
      if (query.get(k) != null) { demo[k] = query.get(k); queryHas[k] = true; readyToRender = true; }
    });
    if (readyToRender) {
      apply(demo);
    } else {
      var hidden = document.getElementById("wb");
      if (hidden) hidden.style.visibility = "hidden";
    }

    window.addEventListener("message", function (event) {
      var msg = event.data;
      if (!msg || msg.source !== "sia-scene" || msg.type !== "values") { return; }
      var v = msg.values || {};
      // Время берём только по выбранному «Источнику» (bind) — без скрытой
      // привязки к ключу time. Нет источника — нет времени с платы.
      var bound = String(v.bind || "").trim();
      Object.keys(v).forEach(function (k) {
        if (bound && k === bound && /^\d\d:\d\d:\d\d$/.test(String(v[k]))) { state.deviceTime = String(v[k]); }
        demo[k] = v[k];
        liveHas[k] = true;
      });
      readyToRender = true;
      apply(demo);
    });

    if (isEmbedded) {
      try { window.parent.postMessage({ source: "sia-widget", type: "ready" }, "*"); } catch (e) {}
    } else {
      siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
        var p = (w && (w.params || w.demo)) || {};
        Object.keys(p).forEach(function (k) { if (!queryHas[k] && !liveHas[k]) { demo[k] = p[k]; } });
        readyToRender = true;
        apply(demo);
      }).catch(function () { /* остаются значения по умолчанию */ });
    }

    // Секунды идут и без прихода состояния: время платы обновляется, когда приходит.
    window.addEventListener("resize", function () { if (readyToRender) render(); });
    // Первый расчёт — после того как кадр получил размер.
    setTimeout(function () { if (readyToRender) render(); }, 50);
    // Дальше ровно по границе секунды, чтобы не мигало и не дёргалось.
    (function tick() {
      if (readyToRender) render();
      var now = Date.now();
      setTimeout(tick, 1000 - (now % 1000) + 10);
    })();
  }

  if (document.readyState !== "loading") { run(); } else { document.addEventListener("DOMContentLoaded", run); }
})();
