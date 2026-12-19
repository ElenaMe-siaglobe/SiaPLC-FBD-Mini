/* SiaGlobe: параметры виджета. В srcdoc-встраивании (панель/HMI) widget.json
   запрашивать нельзя — относительный URL уходит в корень и даёт 404; параметры
   приходят сообщением из панели. */
function siaWidgetJsonFetch() {
  if (window.__siaEmbedded || window.parent !== window) {
    return Promise.resolve({
      ok: false,
      json: function () { return Promise.resolve({}); }
    });
  }
  return fetch("widget.json", { cache: "no-store" });
}
/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
(function () {
  var isEmbedded = !!(window.__siaEmbedded || window.parent !== window);
  var demo = {
    title: "Пульт", status: "", alarm: false, connected: false, sim: false,
    showClock: true, showModes: true, showSim: true, mode: "auto", lang: "ru"
  };
  var liveHas = {};
  var modeSignature = "";

  var TXT = {
    ru: { sim: "▶ Симуляция", stop: "■ Остановить", phone: "Смартфон", tablet: "Планшет", auto: "Авто" },
    en: { sim: "▶ Simulation", stop: "■ Stop", phone: "Phone", tablet: "Tablet", auto: "Auto" },
    zh: { sim: "▶ 仿真", stop: "■ 停止", phone: "手机", tablet: "平板", auto: "自动" }
  };

  function T() { return TXT[demo.lang] || TXT.ru; }

  function esc(value) { return String(value == null ? "" : value); }

  // Список экранов приходит от пульта из Standards\screen_presets.json:
  // шапка рисует кнопки по нему, а не по трём зашитым видам.
  function renderModes() {
    var box = document.getElementById("modes");
    if (!box) return;
    var modes = Array.isArray(demo.modes) ? demo.modes : null;
    if (!modes || !modes.length) return;
    var list = modes.filter(function (item) { return item && item.id; });
    if (!list.some(function (item) { return String(item.id) === "auto"; })) {
      list.push({ id: "auto", label: T().auto });
    }
    var signature = list.map(function (item) { return item.id + ":" + item.label; }).join("|");
    if (signature === modeSignature) return;
    modeSignature = signature;
    box.innerHTML = "";
    list.forEach(function (item) {
      var button = document.createElement("button");
      button.type = "button";
      button.setAttribute("data-mode", String(item.id));
      button.textContent = esc(item.label || item.id);
      box.appendChild(button);
    });
  }

  function apply() {
    var header = document.getElementById("hdr");
    var dot = document.getElementById("dot");
    var title = document.getElementById("title");
    var status = document.getElementById("status");
    var simBtn = document.getElementById("simBtn");
    var modes = document.getElementById("modes");

    if (header) {
      header.style.visibility = "";
      header.classList.toggle("alarm", !!demo.alarm);
    }
    if (dot) {
      dot.className = "hdr-dot" + (demo.connected ? " on" : " off");
      dot.title = demo.connected ? "связь с платой есть" : "связи с платой нет";
    }
    if (title) title.textContent = esc(demo.title || "Пульт");
    if (status) status.textContent = esc(demo.status || "");

    if (simBtn) {
      simBtn.style.display = demo.showSim === false ? "none" : "";
      simBtn.classList.toggle("on", !!demo.sim);
      simBtn.textContent = demo.sim ? T().stop : T().sim;
    }

    if (modes) {
      modes.style.display = demo.showModes === false ? "none" : "";
      renderModes();
      Array.prototype.forEach.call(modes.querySelectorAll("button[data-mode]"), function (button) {
        var code = button.getAttribute("data-mode");
        // Подписи пресетов — свои («Квадрат 480×480»), переводятся только старые
        // служебные id, если шапка открыта без списка от пульта.
        if (!Array.isArray(demo.modes) || !demo.modes.length) {
          button.textContent = T()[code] || code;
        }
        button.classList.toggle("on", String(demo.mode || "auto") === code);
      });
    }
  }

  function tickClock() {
    var clock = document.getElementById("clock");
    if (!clock) return;
    if (demo.showClock === false) { clock.style.display = "none"; return; }
    clock.style.display = "";
    var now = new Date();
    var p2 = function (n) { return n < 10 ? "0" + n : String(n); };
    clock.textContent = p2(now.getHours()) + ":" + p2(now.getMinutes());
  }

  function post(message) {
    try {
      window.parent.postMessage(Object.assign({ source: "sia-widget" }, message), "*");
    } catch (e) {}
  }

  function start() {
    if (isEmbedded) {
      // Не показываем «Пульт» и «▶ Симуляция», пока Пульт не прислал значения.
      var hidden = document.getElementById("hdr");
      if (hidden) hidden.style.visibility = "hidden";
    }
    var modes = document.getElementById("modes");
    if (modes) {
      // Один обработчик на контейнер: кнопки экранов пересоздаются, когда
      // пульт присылает новый список пресетов.
      modes.addEventListener("click", function (event) {
        var button = event.target && event.target.closest ? event.target.closest("button[data-mode]") : null;
        if (!button) return;
        post({ type: "mode", mode: button.getAttribute("data-mode") });
      });
    }

    var simBtn = document.getElementById("simBtn");
    if (simBtn) simBtn.addEventListener("click", function () { post({ type: "sim-toggle" }); });

    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene" || message.type !== "values") return;
      var values = message.values || {};
      Object.keys(values).forEach(function (key) { demo[key] = values[key]; liveHas[key] = true; });
      apply();
    });

    if (isEmbedded) {
      try { post({ type: "ready" }); } catch (e) {}
      tickClock();
      setInterval(tickClock, 1000);
      return;
    }

    siaWidgetJsonFetch()
      .then(function (r) { return r.json(); })
      .then(function (widget) {
        var params = (widget && (widget.params || widget.demo)) || {};
        Object.keys(params).forEach(function (key) { if (!liveHas[key]) demo[key] = params[key]; });
        apply();
      })
      .catch(function () { apply(); });

    tickClock();
    setInterval(tickClock, 1000);
    apply();
  }

  if (document.readyState !== "loading") start();
  else document.addEventListener("DOMContentLoaded", start);
})();
