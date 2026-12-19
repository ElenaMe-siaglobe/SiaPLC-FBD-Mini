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
/* Универсальный выбор режима: кнопки из options, активная по значению bind. */
(function () {
  var demo = { title: "РЕЖИМ", options: ["Режим 1", "Режим 2"], value: 0, columns: 2, action: "mode" };
  var root, grid, title;
  var programItems = null;
  var programFields = null;
  var activeProgramId = "";

  function escapeHtml(text) {
    return String(text == null ? "" : text)
      .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function validColor(value) {
    return /^#[0-9a-fA-F]{6}$/.test(String(value || "")) ? String(value) : "";
  }

  /* Подзаголовок плитки: значения полей программы (эффект, яркость, скорость…)
     по схеме fields, без ручного перечисления параметров. Таймер 0 не печатаем. */
  function programMeta(program) {
    var parts = [];
    (programFields || []).forEach(function (field) {
      if (!field || !field.id || field.id === "name") return;
      var type = String(field.type || "string").toLowerCase();
      if (type === "color") return;
      var value = program[field.id];
      if (value == null || value === "") return;
      if (type === "select") {
        var options = field.options || [];
        var label = options[Number(value)];
        if (label == null) return;
        parts.push(typeof label === "string" ? label : (label.label || ""));
        return;
      }
      var number = Number(value);
      if (!isFinite(number)) { parts.push(String(value)); return; }
      if (number === 0 && (field.unit === "мин" || field.id === "minutes")) return;
      parts.push(field.unit ? number + " " + field.unit : String(number));
    });
    return parts.join(" · ");
  }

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

  /* Источник «Программы»: список и подписи берём из programs.json — того же файла,
     что открывает вкладка «Программы». Переименовали программу — кнопка обновится. */
  function stateCase() {
    var fromSelf = new URLSearchParams(window.location.search || "").get("case") || "";
    if (fromSelf) return fromSelf;
    try {
      return new URL(document.referrer || "").searchParams.get("case") || "";
    } catch (e) {
      return "";
    }
  }

  /* Кэш только списка программ: ключ на устройство (host) и проект.
     Статусы платы и сама страница не кэшируются — они всегда живые. */
  function cacheKey() {
    var host = "";
    try { host = window.location.host || ""; } catch (e) {}
    if (!host) {
      try { host = new URL(document.referrer || "").host || ""; } catch (e) {}
    }
    return "sia.programs.v1:" + (host || "device") + ":" + (stateCase() || "-");
  }

  function readCache() {
    try {
      var raw = localStorage.getItem(cacheKey());
      if (!raw) return null;
      var data = JSON.parse(raw);
      if (!data || !Array.isArray(data.programs)) return null;
      return data;
    } catch (e) {
      return null;
    }
  }

  function writeCache(programs, fields) {
    try {
      localStorage.setItem(cacheKey(), JSON.stringify({
        programs: programs || [],
        fields: fields || []
      }));
    } catch (e) {}
  }

  function sameList(a, b) {
    try { return JSON.stringify(a || []) === JSON.stringify(b || []); } catch (e) { return false; }
  }

  function loadPrograms() {
    if (!demo || demo.source !== "programs") return;
    var caseParam = stateCase();
    var suffix = caseParam ? "?case=" + encodeURIComponent(caseParam) : "";
    var candidates = ["/api/state" + suffix, "/hmi/api/state" + suffix];
    var index = 0;

    function next() {
      if (index >= candidates.length) return Promise.resolve(false);
      return fetch(candidates[index++], { cache: "no-store" })
        .then(function (response) { return response.ok ? response.json() : null; })
        .then(function (json) {
          if (json && json.programsData && Array.isArray(json.programsData.programs)) {
            var nextPrograms = json.programsData.programs;
            var nextFields = json.programsData.fields || [];
            var nextActive = String((json.values && json.values.activeProgram) || "");
            var changed = !sameList(programItems, nextPrograms) || !sameList(programFields, nextFields);
            var activeChanged = nextActive !== activeProgramId;
            programItems = nextPrograms;
            programFields = nextFields;
            activeProgramId = nextActive;
            writeCache(programItems, programFields);
            if (changed || activeChanged || !grid.querySelector("button")) {
              renderPrograms();
            }
            return true;
          }
          return next();
        })
        .catch(function () { return next(); });
    }

    next();
  }

  function renderPrograms() {
    if (!grid || !programItems) return;
    grid.innerHTML = "";
    programItems.forEach(function (program) {
      var button = document.createElement("button");
      button.type = "button";
      var meta = programMeta(program);
      var color = validColor(program.color);
      button.className = "mode-btn rich" + (String(program.id) === activeProgramId ? " active" : "");
      button.innerHTML =
        (color ? '<span class="mode-dot" style="background:' + color + '"></span>' : "") +
        '<span class="mode-text">' +
          '<span class="mode-name">' + escapeHtml(program.name || program.id) + "</span>" +
          (meta ? '<span class="mode-meta">' + escapeHtml(meta) + "</span>" : "") +
        "</span>";
      button.addEventListener("click", function () {
        post(demo.action || "program", {
          id: program.id,
          effect: program.effect,
          brightness: program.brightness,
          speed: program.speed,
          color: program.color || ""
        });
        activeProgramId = String(program.id);
        renderPrograms();
      });
      grid.appendChild(button);
    });
  }

  function render() {
    if (!grid) return;
    title.textContent = demo.title == null ? "РЕЖИМ" : demo.title;
    grid.style.setProperty("--cols", Math.max(1, Number(demo.columns) || 2));
    if (demo.source === "programs") {
      renderPrograms();
      return;
    }
    var rawOptions = demo.options;
    var options = Array.isArray(rawOptions)
        ? rawOptions
        : String(rawOptions == null ? "" : rawOptions)
            .split(/[|,]/).map(function (x) { return x.trim(); }).filter(Boolean);
    demo.options = options;
    var active = Number(demo.value);
    if (!isFinite(active)) active = 0;
    grid.innerHTML = "";
    options.forEach(function (label, index) {
      var button = document.createElement("button");
      button.type = "button";
      button.className = "mode-btn" + (index === active ? " active" : "");
      button.textContent = String(label);
      button.addEventListener("click", function () {
        post(demo.action || "mode", { index: index, value: index, label: String(label) });
      });
      grid.appendChild(button);
    });
  }

  function apply(values) {
    if (!values) return;
    Object.keys(values).forEach(function (key) { demo[key] = values[key]; });
    render();
  }

  function start() {
    root = document.getElementById("root");
    grid = document.getElementById("grid");
    title = document.getElementById("title");

    // Мгновенный старт: если список программ уже сохранён локально — рисуем его
    // сразу, не дожидаясь ответа платы. Дефолтные «Режим 1/2» остаются только
    // при самом первом открытии, когда кэша ещё нет.
    var cached = readCache();
    if (cached) {
      demo.source = "programs";
      programItems = cached.programs;
      programFields = cached.fields || [];
    }

    render();
    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene" || message.type !== "values") return;
      apply(message.values || {});
    });
    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      Object.keys(p).forEach(function (key) { demo[key] = p[key]; });
      render();
      loadPrograms();
    }).catch(function () {});

    // Программы могли переименовать или добавить — список подтягиваем сам.
    setInterval(loadPrograms, 3000);
    window.addEventListener("focus", loadPrograms);
  }

  if (document.readyState !== "loading") start(); else document.addEventListener("DOMContentLoaded", start);
})();