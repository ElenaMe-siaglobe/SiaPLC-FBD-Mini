/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// «Программы и очередь»: живой programs.json из LittleFS (плата) или файла проекта (демо).
// Данные берутся HTTP-запросом (/api/state или /hmi/api/state), правки сохраняются
// POST-ом в тот же API, который пишет файл. Вшитых копий нет.
(function () {
  "use strict";

  var MAX_TEMP = 140;
  var MAX_HOLD = 600;

  var state = null;
  var apiBase = "";
  var groupFilter = "all";
  var editingId = null;
  var creating = false;

  var root = document.getElementById("root") || document.body;

  // Имя проекта: из своего query или из адреса родительской страницы (демо-студия).
  function detectCase() {
    var fromSelf = new URLSearchParams(window.location.search || "").get("case") || "";
    if (fromSelf) return fromSelf;
    try {
      var parentQuery = new URL(document.referrer || "").searchParams;
      return parentQuery.get("case") || "";
    } catch (e) {
      return "";
    }
  }

  var caseParam = detectCase();
  function withCase(path) {
    if (!caseParam) return path;
    return path + (path.indexOf("?") >= 0 ? "&" : "?") + "case=" + encodeURIComponent(caseParam);
  }

  function el(id) { return document.getElementById(id); }

  function esc(value) {
    return String(value == null ? "" : value)
      .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function post(action, payload) {
    try {
      window.parent.postMessage({ source: "sia-widget", type: "action", action: action, payload: payload || {} }, "*");
    } catch (e) {}
  }

  function setStatus(text, tone) {
    var node = el("pb-status");
    if (!node) return;
    node.textContent = text || "";
    node.className = "pb-status" + (tone ? " " + tone : "");
  }

  function setModalStatus(text, tone) {
    var node = el("pb-modal-status");
    if (!node) return;
    node.textContent = text || "";
    node.className = "pb-status" + (tone ? " " + tone : "");
  }

  function programs() { return (state && state.programsData && state.programsData.programs) || []; }
  function profiles() { return (state && state.programsData && state.programsData.purgeProfiles) || []; }
  function groups() { return (state && state.programsData && state.programsData.groups) || []; }
  function queue() { return (state && state.programsData && state.programsData.queue) || []; }
  function queueEnabled() { return state && state.programsData && state.programsData.queueEnabled !== false; }

  /* Поля программ — из programs.json → fields. Никаких своих колонок:
     у ленты эффект/яркость/скорость, у автоклава температура/выдержка. */
  function fields() { return (state && state.programsData && state.programsData.fields) || []; }

  function optionLabel(opt, idx) { return typeof opt === "string" ? opt : ((opt && opt.label) || String(idx)); }
  function optionValue(opt, idx) { return typeof opt === "string" ? idx : (opt && opt.value != null ? opt.value : idx); }
  function isNumeric(type) { return type === "number" || type === "temperature" || type === "duration"; }

  function displayValue(field, program) {
    var value = program[field.id];
    if (value == null || value === "") return "";
    var type = String(field.type || "string").toLowerCase();
    if (type === "select") {
      var list = field.options || [];
      for (var i = 0; i < list.length; i++) {
        if (String(optionValue(list[i], i)) === String(value)) return optionLabel(list[i], i);
      }
      return String(value);
    }
    if (type === "profile") return profileName(value);
    var text = String(value);
    return field.unit ? text + " " + field.unit : text;
  }

  function programMeta(program) {
    var parts = fields().filter(function (field) { return field.id !== "name"; })
      .map(function (field) { return displayValue(field, program); })
      .filter(function (text) { return text !== ""; });
    return parts.join(" · ");
  }

  function profileName(id) {
    var list = profiles();
    for (var i = 0; i < list.length; i++) {
      if (String(list[i].id) === String(id)) return list[i].name || list[i].id;
    }
    return id || "без продувки";
  }

  function programById(id) {
    var list = programs();
    for (var i = 0; i < list.length; i++) {
      if (String(list[i].id) === String(id)) return list[i];
    }
    return null;
  }

  function activeProgramId() {
    var presets = (state && state.presets) || [];
    for (var i = 0; i < presets.length; i++) {
      if (presets[i].active) return String(presets[i].id);
    }
    return (state && state.values && state.values.activePreset) || "";
  }

  function api(path, options) {
    return fetch(apiBase + path, options).then(function (response) {
      return response.text().then(function (text) {
        var json = null;
        try { json = text ? JSON.parse(text) : null; } catch (e) { json = null; }
        return { ok: response.ok, status: response.status, json: json, text: text };
      });
    });
  }

  function load() {
    var candidates = ["/api", "/hmi/api"];
    var index = 0;

    function next() {
      if (index >= candidates.length) {
        setStatus("Нет данных программ: сервер не ответил", "bad");
        return Promise.resolve(false);
      }

      var base = candidates[index++];
      return fetch(withCase(base + "/state"), { cache: "no-store" })
        .then(function (response) {
          if (!response.ok) return null;
          return response.json();
        })
        .then(function (json) {
          if (json && json.programsData && Array.isArray(json.programsData.programs)) {
            state = json;
            apiBase = base;
            return true;
          }
          return next();
        })
        .catch(function () { return next(); });
    }

    return next().then(function (ok) {
      if (ok) render();
      return ok;
    });
  }

  function savePatch(patch, statusTarget, successText) {
    return api(withCase("/programs/save"), {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(patch)
    }).then(function (result) {
      if (result.ok && result.json && result.json.ok) {
        if (statusTarget) statusTarget(result.json.message || successText || "Сохранено", "ok");
        return load().then(function () { return true; });
      }

      var message = (result.json && result.json.message) || ("HTTP " + result.status);
      if (statusTarget) statusTarget(message, "bad");
      return false;
    }).catch(function (error) {
      if (statusTarget) statusTarget("Ошибка сети: " + error.message, "bad");
      return false;
    });
  }

  function renderGroups() {
    var node = el("pb-groups");
    if (!node) return;
    var html = '<button type="button" class="pb-group' + (groupFilter === "all" ? " on" : "") + '" data-group="all">Все программы</button>';
    groups().forEach(function (group) {
      var id = String(group.id || "");
      html += '<button type="button" class="pb-group' + (groupFilter === id ? " on" : "") + '" data-group="' + esc(id) + '">' +
        esc(group.name || id) + "</button>";
    });
    node.innerHTML = html;
  }

  function filteredPrograms() {
    if (groupFilter === "all") return programs();
    var group = null;
    groups().forEach(function (item) { if (String(item.id) === groupFilter) group = item; });
    if (!group) return programs();
    var ids = (group.programIds || []).map(String);
    return programs().filter(function (program) { return ids.indexOf(String(program.id)) >= 0; });
  }

  function renderCards() {
    var node = el("pb-grid");
    if (!node) return;
    var current = activeProgramId();
    var list = filteredPrograms();

    if (!list.length) {
      node.innerHTML = '<div class="pb-meta">В этой группе нет программ</div>';
      return;
    }

    node.innerHTML = list.map(function (program) {
      var id = String(program.id);
      var active = id === current ? " active" : "";
      return '<article class="pb-card' + active + '" data-id="' + esc(id) + '">' +
        '<div class="pb-card-head"><span class="pb-no">' + esc(program.no || "") + "</span>" +
        '<span class="pb-name">' + esc(program.name || id) + "</span></div>" +
        '<div class="pb-meta">' + esc(programMeta(program)) + "</div>" +
        '<div class="pb-actions">' +
          '<button class="pb-btn primary" data-act="start" data-id="' + esc(id) + '" type="button">Запустить</button>' +
          '<button class="pb-btn" data-act="queue" data-id="' + esc(id) + '" type="button">+ В очередь</button>' +
          '<button class="pb-btn" data-act="edit" data-id="' + esc(id) + '" type="button">Изменить</button>' +
        "</div></article>";
    }).join("");
  }

  function renderQueue() {
    var node = el("pb-queue");
    if (!node) return;
    var list = queue();
    if (!queueEnabled()) {
      node.innerHTML = '<li class="pb-meta">Очередь выключена в шаблоне</li>';
      return;
    }
    if (!list.length) {
      node.innerHTML = '<li class="pb-meta">Очередь пуста — добавьте программы</li>';
      return;
    }

    node.innerHTML = list.map(function (step, index) {
      var program = programById(step.programId);
      var name = step.kind === "program" ? (program ? program.name : step.programId) : "Профиль";
      var meta = program ? programMeta(program) : "";
      return '<li class="pb-qrow">' +
        '<span class="pb-qno">' + (index + 1) + "</span>" +
        '<span class="pb-qname">' + esc(name) + ' <span class="pb-qmeta">' + meta + "</span></span>" +
        '<button class="pb-qbtn" data-act="q-up" data-qi="' + index + '" type="button">↑</button>' +
        '<button class="pb-qbtn" data-act="q-down" data-qi="' + index + '" type="button">↓</button>' +
        '<button class="pb-qbtn" data-act="q-del" data-qi="' + index + '" type="button">×</button>' +
        "</li>";
    }).join("");
  }

  function render() {
    renderGroups();
    renderCards();
    renderQueue();
  }

  /* Поля редактора рисуются по схеме fields: тип, подпись, единица, границы. */
  function fieldControl(field, value) {
    var type = String(field.type || "string").toLowerCase();
    var attrs = ' id="pb-f-' + esc(field.id) + '" data-field="' + esc(field.id) + '"';

    if (type === "select") {
      var options = (field.options || []).map(function (opt, idx) {
        var val = optionValue(opt, idx);
        var selected = String(val) === String(value) ? " selected" : "";
        return '<option value="' + esc(val) + '"' + selected + ">" + esc(optionLabel(opt, idx)) + "</option>";
      }).join("");
      return "<select" + attrs + ">" + options + "</select>";
    }

    if (type === "profile") {
      var profilesHtml = profiles().map(function (profile) {
        var selected = String(profile.id) === String(value) ? " selected" : "";
        return '<option value="' + esc(profile.id) + '"' + selected + ">" + esc(profile.name || profile.id) + "</option>";
      }).join("");
      return "<select" + attrs + ">" + profilesHtml + "</select>";
    }

    if (type === "color") {
      var text = value == null ? "" : String(value);
      var pick = /^#[0-9a-fA-F]{6}$/.test(text) ? text : "#ffd696";
      return '<span class="pb-color">' +
        '<input type="color" data-color-pick="' + esc(field.id) + '" value="' + esc(pick) + '">' +
        '<input' + attrs + ' type="text" maxlength="9" placeholder="#rrggbb" value="' + esc(text) + '">' +
        "</span>";
    }

    if (isNumeric(type)) {
      var limits = "";
      if (field.min != null) { limits += ' min="' + esc(field.min) + '"'; }
      if (field.max != null) { limits += ' max="' + esc(field.max) + '"'; }
      if (field.step != null) { limits += ' step="' + esc(field.step) + '"'; }
      return '<input' + attrs + ' type="number" inputmode="decimal"' + limits +
        ' value="' + esc(value == null ? "" : value) + '">';
    }

    return '<input' + attrs + ' type="text" maxlength="40" value="' + esc(value == null ? "" : value) + '">';
  }

  function renderEditorFields(program) {
    var node = el("pb-fields");
    if (!node) return;
    node.innerHTML = fields().map(function (field) {
      var label = esc(field.label || field.id) +
        (field.unit ? ' <span class="pb-unit">' + esc(field.unit) + "</span>" : "");
      return '<label class="pb-field">' + label + fieldControl(field, program ? program[field.id] : field.value) + "</label>";
    }).join("");
  }

  function readEditorFields() {
    var values = {};
    fields().forEach(function (field) {
      var node = el("pb-f-" + field.id);
      if (!node) return;
      var type = String(field.type || "string").toLowerCase();
      if (isNumeric(type)) {
        var number = Number(String(node.value || "").replace(",", "."));
        if (!isFinite(number)) { number = field.min != null ? Number(field.min) : 0; }
        if (field.min != null && number < Number(field.min)) { number = Number(field.min); }
        if (field.max != null && number > Number(field.max)) { number = Number(field.max); }
        values[field.id] = number;
      } else {
        values[field.id] = node.value;
      }
    });
    return values;
  }

  function bindColorPickers() {
    var nodes = document.querySelectorAll("[data-color-pick]");
    Array.prototype.forEach.call(nodes, function (picker) {
      var field = picker.getAttribute("data-color-pick");
      var text = el("pb-f-" + field);
      if (!text) return;
      picker.addEventListener("input", function () {
        text.value = String(picker.value || "").toLowerCase();
      });
      text.addEventListener("input", function () {
        var value = String(text.value || "").trim();
        if (/^#[0-9a-fA-F]{6}$/.test(value)) {
          picker.value = value;
        }
      });
    });
  }

  function openEditor(id) {
    editingId = id;
    creating = id == null;
    var program = creating ? { id: nextId() } : programById(id);
    if (!program) return;

    el("pb-modal-title").textContent = creating ? "Новая программа" : "Программа " + (program.no || "");
    renderEditorFields(program);
    bindColorPickers();

    setModalStatus("", "");
    el("pb-modal").hidden = false;
  }

  function closeEditor() {
    el("pb-modal").hidden = true;
    editingId = null;
    creating = false;
  }

  function nextId() {
    var max = 0;
    programs().forEach(function (program) {
      var match = /^p(\d+)$/.exec(String(program.id || ""));
      if (match) max = Math.max(max, Number(match[1]));
    });
    return "p" + (max + 1);
  }

  function saveEditor() {
    var values = readEditorFields();
    var hasName = fields().some(function (field) { return field.id === "name"; });
    if (hasName && !String(values.name == null ? "" : values.name).trim()) {
      setModalStatus("Нужно название программы", "bad");
      return;
    }

    var id = creating ? nextId() : editingId;
    var list = programs().map(function (program) { return Object.assign({}, program); });
    var entry = null;
    list.forEach(function (program) { if (String(program.id) === String(id)) entry = program; });
    if (!entry) entry = { id: id };

    fields().forEach(function (field) { entry[field.id] = values[field.id]; });

    var replaced = false;
    list = list.map(function (program) {
      if (String(program.id) === String(id)) { replaced = true; return entry; }
      return program;
    });
    if (!replaced) list.push(entry);

    setModalStatus("Сохранение…", "");
    savePatch({ programs: list }, setModalStatus, "Сохранено")
      .then(function (ok) { if (ok) closeEditor(); });
  }

  function deleteProgram() {
    if (creating || !editingId) return;
    var id = String(editingId);
    var list = programs().filter(function (program) { return String(program.id) !== id; })
      .map(function (program) { return Object.assign({}, program); });
    var nextGroups = groups().map(function (group) {
      return {
        id: group.id,
        name: group.name,
        programIds: (group.programIds || []).filter(function (programId) { return String(programId) !== id; })
      };
    });
    var nextQueue = queue().filter(function (step) { return String(step.programId) !== id; });

    setModalStatus("Удаление…", "");
    savePatch({ programs: list, groups: nextGroups, queue: nextQueue }, setModalStatus, "Удалено")
      .then(function (ok) { if (ok) closeEditor(); });
  }

  function queueDeepCopy() {
    return queue().map(function (step) {
      return step.kind === "program"
        ? { kind: "program", programId: step.programId }
        : { kind: step.kind, profile: step.profile };
    });
  }

  function saveQueue(next) {
    savePatch({ queue: next }, setStatus, "Очередь сохранена");
  }

  function onClick(event) {
    var target = event.target;
    if (!target || !target.closest) return;

    var groupButton = target.closest("[data-group]");
    if (groupButton) {
      groupFilter = String(groupButton.getAttribute("data-group"));
      render();
      return;
    }

    var actionButton = target.closest("[data-act]");
    if (!actionButton) return;

    var action = actionButton.getAttribute("data-act");
    var id = actionButton.getAttribute("data-id");
    var qi = Number(actionButton.getAttribute("data-qi"));

    if (action === "start") {
      // Одиночный запуск = очередь из одного элемента (единая логика с очередью).
      setStatus("Запуск: " + ((programById(id) || {}).name || id), "ok");
      savePatch({ queue: [{ kind: "program", programId: id }] }, null, "").then(function (ok) {
        if (!ok) return;
        post("selectPreset", { id: id });
        setTimeout(function () { post("start", {}); }, 150);
      });
      return;
    }

    if (action === "queue") {
      var next = queueDeepCopy();
      next.push({ kind: "program", programId: id });
      saveQueue(next);
      return;
    }

    if (action === "edit") { openEditor(id); return; }

    if (action === "q-up" && qi > 0) {
      var up = queueDeepCopy();
      var itemUp = up.splice(qi, 1)[0];
      up.splice(qi - 1, 0, itemUp);
      saveQueue(up);
      return;
    }

    if (action === "q-down" && qi >= 0) {
      var down = queueDeepCopy();
      if (qi < down.length - 1) {
        var itemDown = down.splice(qi, 1)[0];
        down.splice(qi + 1, 0, itemDown);
        saveQueue(down);
      }
      return;
    }

    if (action === "q-del") {
      var removed = queueDeepCopy();
      removed.splice(qi, 1);
      saveQueue(removed);
    }
  }

  function init() {
    if (el("pb-new")) el("pb-new").addEventListener("click", function () { openEditor(null); });
    if (el("pb-save")) el("pb-save").addEventListener("click", saveEditor);
    if (el("pb-delete")) el("pb-delete").addEventListener("click", deleteProgram);
    if (el("pb-cancel")) el("pb-cancel").addEventListener("click", closeEditor);
    if (el("pb-cancel2")) el("pb-cancel2").addEventListener("click", closeEditor);

    if (el("pb-clear")) el("pb-clear").addEventListener("click", function () { saveQueue([]); });

    if (el("pb-group-add")) {
      el("pb-group-add").addEventListener("click", function () {
        if (groupFilter === "all") {
          setStatus("Сначала выберите группу, затем «+ Группу»", "bad");
          return;
        }
        var group = null;
        groups().forEach(function (item) { if (String(item.id) === groupFilter) group = item; });
        if (!group) return;
        if (!queueEnabled()) { setStatus("Очередь выключена в шаблоне", "bad"); return; }
        var next = queueDeepCopy();
        (group.programIds || []).forEach(function (programId) {
          if (programById(programId)) next.push({ kind: "program", programId: programId });
        });
        saveQueue(next);
      });
    }

    // Сенсорные − / +: меняем значение шагом 1 без вызова клавиатуры.
    root.addEventListener("click", function (event) {
      var step = event.target && event.target.closest ? event.target.closest("[data-step]") : null;
      if (!step) return;
      var input = el(step.getAttribute("data-step"));
      if (!input) return;
      var delta = Number(step.getAttribute("data-delta")) || 0;
      var min = Number(input.getAttribute("min"));
      var max = Number(input.getAttribute("max"));
      var value = Number(String(input.value || "").replace(",", "."));
      if (!isFinite(value)) value = isFinite(min) ? min : 0;
      value = Math.min(max, Math.max(min, value + delta));
      input.value = String(value);
      input.dispatchEvent(new Event("input", { bubbles: true }));
      setModalStatus("", "");
      event.preventDefault();
    });

    root.addEventListener("click", onClick);
    var loaded = load();
    // ?edit=p1 — открыть редактор сразу (удобно для проверки и для ссылок).
    var editParam = new URLSearchParams(window.location.search || "").get("edit");
    if (editParam) {
      loaded.then(function (ok) { if (ok) openEditor(editParam); });
    }
  }

  init();
})();
