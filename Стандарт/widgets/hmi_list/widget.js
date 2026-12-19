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
/* Список HMI: программы стерилизации или журнал событий из /hmi/api/state.
   Программы можно править на месте: «Редактировать» → «Сохранить» (presets.save). */
(function () {
  var MAX_PRESETS = 12;
  var state = { kind: "presets", presets: [], log: [], canStop: false, limit: 0 };
  var filter = "all";
  var who = "all";
  var editing = false;
  var pendingSave = false;
  var draft = [];
  var notice = "";
  var saveTimer = 0;
  var root = document.getElementById("root");
  var lastSig = "";

  function esc(value) {
    return String(value == null ? "" : value)
      .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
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

  function pad2(value) {
    var n = Number(value) || 0;
    return (n < 10 ? "0" : "") + n;
  }

  function num(value, fallback) {
    var n = Number(String(value == null ? "" : value).replace(",", "."));
    return isFinite(n) ? n : fallback;
  }

  function durationText(seconds) {
    var total = Math.max(0, Math.round(Number(seconds) || 0));
    if (total < 60) {
      return total + " с";
    }
    var m = Math.floor(total / 60);
    var s = total % 60;
    return s === 0 ? m + " мин" : m + " мин " + s + " с";
  }

  function defaultPurgeTemperature(workTemperature, purgeEnabled) {
    if (!purgeEnabled) {
      return 0;
    }
    if (workTemperature > 105) {
      return 105;
    }
    return Math.max(1, workTemperature - 5);
  }

  function defaultPurgeSeconds(workTemperature) {
    return workTemperature <= 50 ? 5 : 60;
  }

  var STEP_TYPES = ["purge", "heat", "hold", "cool"];

  function stepTitle(type) {
    switch (type) {
      case "purge": return "Продувка";
      case "hold": return "Выдержка";
      case "cool": return "Охлаждение";
      default: return "Нагрев";
    }
  }

  function blankStep(type) {
    if (type === "purge") {
      return { type: "purge", enabled: true, targetC: 30, seconds: 5, doorSafeC: 0 };
    }
    if (type === "hold") {
      return { type: "hold", enabled: true, targetC: 0, seconds: 60, doorSafeC: 0 };
    }
    if (type === "cool") {
      return { type: "cool", enabled: true, targetC: 60, seconds: 0, doorSafeC: 60 };
    }
    return { type: "heat", enabled: true, targetC: 100, seconds: 0, doorSafeC: 0 };
  }

  /** Старый пресет без steps превращаем в эквивалентный список шагов. */
  function stepsFromPreset(p) {
    if (Array.isArray(p.steps) && p.steps.length) {
      return p.steps.map(function (step) {
        return {
          type: STEP_TYPES.indexOf(String(step.type || "")) >= 0 ? String(step.type) : "heat",
          enabled: step.enabled !== false,
          targetC: num(step.targetC, 0),
          seconds: Math.max(0, Math.round(num(step.seconds, 0))),
          doorSafeC: num(step.doorSafeC, 0)
        };
      });
    }

    var result = [];
    if (p.purge) {
      result.push({
        type: "purge",
        enabled: true,
        targetC: num(p.purgeTemperatureC, defaultPurgeTemperature(num(p.temperatureC, 100), true)),
        seconds: Math.max(0, Math.round(num(p.purgeSeconds, defaultPurgeSeconds(num(p.temperatureC, 100))))),
        doorSafeC: 0
      });
    }
    result.push({ type: "heat", enabled: true, targetC: num(p.temperatureC, 100), seconds: 0, doorSafeC: 0 });
    result.push({ type: "hold", enabled: true, targetC: 0, seconds: Math.max(1, Math.round(num(p.durationSeconds, 60))), doorSafeC: 0 });
    return result;
  }

  function copyPresets(list) {
    return (Array.isArray(list) ? list : []).map(function (p) {
      return {
        id: p.id == null ? "" : String(p.id),
        name: p.name == null ? "" : String(p.name),
        steps: stepsFromPreset(p)
      };
    });
  }

  function presetSummary(p) {
    var steps = p.steps || stepsFromPreset(p);
    var heat = steps.find(function (s) { return s.type === "heat"; });
    var hold = steps.find(function (s) { return s.type === "hold"; });
    var purge = steps.find(function (s) { return s.type === "purge"; });
    var cool = steps.find(function (s) { return s.type === "cool"; });
    var parts = [];
    if (heat) {
      parts.push(heat.targetC + " °C");
    }
    if (hold) {
      parts.push(durationText(hold.seconds));
    }
    if (purge) {
      parts.push("продувка " + purge.targetC + " °C / " + purge.seconds + " с");
    }
    if (cool) {
      parts.push("охлаждение до " + cool.targetC + " °C");
    }
    return parts.join(" · ");
  }

  function nextId() {
    var max = 0;
    (state.presets || []).concat(draft).forEach(function (p) {
      var m = /^p(\d+)$/.exec(String(p.id || ""));
      if (m) {
        max = Math.max(max, Number(m[1]) || 0);
      }
    });
    return "p" + (max + 1);
  }

  function blankPreset() {
    return {
      id: nextId(),
      name: "Новая программа",
      steps: [blankStep("heat"), blankStep("hold")]
    };
  }

  /** «Тест 100/30» + 30 мин → «Тест 100/30м»; 15 с → «Тест 100/15с». */
  function nameWithUnit(name, durationSeconds) {
    var text = String(name == null ? "" : name).trim();
    if (!/\/\d+$/.test(text)) {
      return text;
    }
    var unit = durationSeconds >= 60 && durationSeconds % 60 === 0 ? "м" : "с";
    return text + unit;
  }

  function samePresets(list) {
    var items = copyPresets(list);
    if (items.length !== draft.length) {
      return false;
    }
    for (var i = 0; i < items.length; i++) {
      if (items[i].id !== draft[i].id || items[i].name !== draft[i].name
        || JSON.stringify(items[i].steps) !== JSON.stringify(draft[i].steps)) {
        return false;
      }
    }
    return true;
  }

  function startEdit() {
    if (state.canStop || !(state.presets || []).length) {
      return;
    }
    editing = true;
    pendingSave = false;
    notice = "";
    draft = copyPresets(state.presets);
    render(true);
  }

  function cancelEdit() {
    editing = false;
    pendingSave = false;
    draft = [];
    notice = "";
    if (saveTimer) {
      clearTimeout(saveTimer);
      saveTimer = 0;
    }
    render(true);
  }

  function readDraft() {
    var rows = root.querySelectorAll(".edit-row");
    var items = [];
    for (var i = 0; i < rows.length; i++) {
      var row = rows[i];
      var steps = [];
      row.querySelectorAll(".step-row").forEach(function (stepRow) {
        steps.push({
          type: String(stepRow.querySelector(".s-type").value || "heat"),
          enabled: true,
          targetC: num(stepRow.querySelector(".s-target").value, 0),
          seconds: Math.max(0, Math.round(num(stepRow.querySelector(".s-seconds").value, 0))),
          doorSafeC: num(stepRow.querySelector(".s-door").value, 0)
        });
      });
      var hold = steps.find(function (step) { return step.type === "hold"; });
      items.push({
        id: row.dataset.id || "",
        name: nameWithUnit(row.querySelector(".f-name").value, hold ? hold.seconds : 0),
        steps: steps
      });
    }
    return items;
  }

  function collect() {
    var items = readDraft();
    if (!items.length) {
      return { ok: false, error: "Нужна хотя бы одна программа" };
    }
    if (items.length > MAX_PRESETS) {
      return { ok: false, error: "Не больше " + MAX_PRESETS + " программ" };
    }
    var ids = {};
    for (var i = 0; i < items.length; i++) {
      var item = items[i];
      if (!item.name) {
        return { ok: false, error: "Строка " + (i + 1) + ": пустое название" };
      }
      if (item.name.length > 31) {
        return { ok: false, error: "Строка " + (i + 1) + ": название длиннее 31 символа" };
      }
      if (!item.steps.length) {
        return { ok: false, error: "Строка " + (i + 1) + ": нужен хотя бы один шаг" };
      }

      var heat = item.steps.find(function (s) { return s.type === "heat"; });
      for (var j = 0; j < item.steps.length; j++) {
        var step = item.steps[j];
        var where = "Строка " + (i + 1) + ", шаг " + (j + 1) + ": ";
        if (STEP_TYPES.indexOf(step.type) < 0) {
          return { ok: false, error: where + "неизвестный тип шага" };
        }
        if (step.type === "heat" || step.type === "purge" || step.type === "cool") {
          if (!isFinite(step.targetC) || step.targetC < 0 || step.targetC > 140) {
            return { ok: false, error: where + "температура 0…140 °C" };
          }
        }
        if (step.type === "purge" || step.type === "hold" || step.type === "cool") {
          if (!isFinite(step.seconds) || step.seconds < 0 || step.seconds > 86400) {
            return { ok: false, error: where + "время 0…86400 с" };
          }
        }
        if (step.type === "cool") {
          if (!isFinite(step.doorSafeC) || step.doorSafeC < 0 || step.doorSafeC > 140) {
            return { ok: false, error: where + "T двери 0…140 °C" };
          }
        }
        if (step.type === "purge" && heat && step.targetC >= heat.targetC) {
          return { ok: false, error: where + "температура продувки должна быть ниже нагрева" };
        }
      }

      if (!item.id || ids[item.id]) {
        item.id = nextId();
      }
      ids[item.id] = true;
    }
    return { ok: true, items: items };
  }

  function saveEdit() {
    var result = collect();
    if (!result.ok) {
      notice = result.error;
      render(true);
      return;
    }
    draft = result.items;
    pendingSave = true;
    notice = "";
    post("presets.save", { items: draft.map(function (p, index) {
      return {
        id: p.id,
        no: index + 1,
        name: p.name,
        steps: p.steps
      };
    }) });
    if (saveTimer) {
      clearTimeout(saveTimer);
    }
    saveTimer = setTimeout(function () {
      if (!pendingSave) {
        return;
      }
      pendingSave = false;
      notice = "Не сохранено — смотрите сообщение внизу панели";
      render(true);
    }, 5000);
    render(true);
  }

  function renderPresets() {
    var list = Array.isArray(state.presets) ? state.presets : [];
    var doorHint = "";
    if (state.values && state.values.doorSafeText) {
      doorHint = " · дверь: " + state.values.doorSafeText;
    }
    var html = '<div class="head">' +
      '<div class="title">Программы стерилизации</div>' +
      '<div class="hint">' + (state.canStop ? "во время цикла выбор закрыт" : "выберите до пуска") + esc(doorHint) + '</div>' +
      '<button type="button" class="edit-btn" id="editPresets"' +
      (state.canStop || !list.length ? ' disabled title="Сначала остановите цикл"' : ' title="Изменить программы"') +
      '>Редактировать</button>' +
      '</div>';

    if (notice) {
      html += '<div class="notice">' + esc(notice) + '</div>';
    }

    html += '<div class="list">';
    if (!list.length) {
      html += '<div class="empty">Нет программ в проекте</div>';
    }

    list.forEach(function (preset) {
      var active = !!preset.active;
      var disabled = !!state.canStop;
      html += '<button type="button" class="preset' + (active ? " active" : "") + '"' +
        ' data-id="' + esc(preset.id) + '"' + (disabled ? " disabled" : "") + '>' +
        '<span class="no">' + pad2(preset.no) + '</span>' +
        '<span class="name"><b>' + esc(preset.name) + '</b>' +
        '<span>' + esc(presetSummary(preset)) + '</span></span>' +
        '<span class="action">' + (active ? "ВЫБРАНА" : "ВЫБРАТЬ") + '</span>' +
        '</button>';
    });

    html += '</div>';
    root.innerHTML = html;

    var editBtn = root.querySelector("#editPresets");
    if (editBtn) {
      editBtn.addEventListener("click", startEdit);
    }
    root.querySelectorAll(".preset").forEach(function (node) {
      node.addEventListener("click", function () {
        if (node.disabled) {
          return;
        }
        post("selectPreset", { id: node.dataset.id });
      });
    });
  }

  function renderEditor() {
    var html = '<div class="head">' +
      '<div class="title">Программы · редактирование</div>' +
      '<div class="hint">Шаги: продувка, нагрев, выдержка, охлаждение</div>' +
      '</div>';

    if (notice) {
      html += '<div class="notice">' + esc(notice) + '</div>';
    }

    html += '<div class="list edit-list">';
    draft.forEach(function (preset, index) {
      html += '<div class="edit-row" data-id="' + esc(preset.id) + '">' +
        '<span class="no">' + pad2(index + 1) + '</span>' +
        '<input class="f-name" type="text" maxlength="31" value="' + esc(preset.name) + '" aria-label="Название программы">' +
        '<button type="button" class="del" data-del="' + index + '" title="Удалить программу">×</button>' +
        '<div class="edit-fields"><div class="step-list">';

      preset.steps.forEach(function (step, stepIndex) {
        html += '<div class="step-row">' +
          '<select class="s-type" aria-label="Тип шага">' +
          STEP_TYPES.map(function (type) {
            return '<option value="' + type + '"' + (step.type === type ? ' selected' : '') + '>' + stepTitle(type) + '</option>';
          }).join('') +
          '</select>' +
          '<label class="fld"><input class="s-target" type="number" step="1" min="0" max="140" value="' +
          esc(Math.round(step.targetC)) + '"><span>°C</span></label>' +
          '<label class="fld"><input class="s-seconds" type="number" step="1" min="0" max="86400" value="' +
          esc(Math.round(step.seconds)) + '"><span>с</span></label>' +
          '<label class="fld"><input class="s-door" type="number" step="1" min="0" max="140" value="' +
          esc(Math.round(step.doorSafeC)) + '"><span>°C двери</span></label>' +
          '<button type="button" class="step-del" data-step-del="' + index + ':' + stepIndex + '" title="Удалить шаг">×</button>' +
          '</div>';
      });

      html += '<button type="button" class="add-step" data-add-step="' + index + '">+ шаг</button>' +
        '</div></div></div>';
    });
    html += '</div>';

    html += '<div class="edit-foot">' +
      '<button type="button" class="btn small" id="addPreset"' +
      (draft.length >= MAX_PRESETS ? " disabled" : "") + '>+ Программа</button>' +
      '<span class="grow"></span>' +
      '<button type="button" class="btn small ghost" id="cancelEdit">Отмена</button>' +
      '<button type="button" class="btn small primary" id="savePresets"' +
      (pendingSave ? " disabled" : "") + '>' + (pendingSave ? "Сохранение…" : "Сохранить") + '</button>' +
      '</div>';

    root.innerHTML = html;

    function syncStep(row) {
      var type = row.querySelector(".s-type").value;
      row.querySelector(".s-target").disabled = (type === "hold");
      row.querySelector(".s-seconds").disabled = (type === "heat");
      row.querySelector(".s-door").disabled = (type !== "cool");
    }

    root.querySelectorAll(".step-row").forEach(function (row) {
      row.querySelector(".s-type").addEventListener("change", function () { syncStep(row); });
      syncStep(row);
    });

    root.querySelectorAll("[data-step-del]").forEach(function (node) {
      node.addEventListener("click", function () {
        var parts = String(node.dataset.stepDel || "").split(":");
        var presetIndex = Number(parts[0]);
        var stepIndex = Number(parts[1]);
        var current = readDraft();
        if (current[presetIndex]) {
          current[presetIndex].steps.splice(stepIndex, 1);
        }
        draft = current;
        notice = "";
        render(true);
      });
    });

    root.querySelectorAll("[data-add-step]").forEach(function (node) {
      node.addEventListener("click", function () {
        var presetIndex = Number(node.dataset.addStep);
        var current = readDraft();
        if (current[presetIndex]) {
          current[presetIndex].steps.push(blankStep("heat"));
        }
        draft = current;
        notice = "";
        render(true);
      });
    });

    root.querySelectorAll("[data-del]").forEach(function (node) {
      node.addEventListener("click", function () {
        var current = readDraft();
        var index = Number(node.dataset.del);
        current.splice(index, 1);
        draft = current;
        notice = "";
        render(true);
      });
    });

    var addBtn = root.querySelector("#addPreset");
    if (addBtn) {
      addBtn.addEventListener("click", function () {
        draft = readDraft();
        if (draft.length >= MAX_PRESETS) {
          notice = "Не больше " + MAX_PRESETS + " программ";
          render(true);
          return;
        }
        draft.push(blankPreset());
        notice = "";
        render(true);
      });
    }

    var cancelBtn = root.querySelector("#cancelEdit");
    if (cancelBtn) {
      cancelBtn.addEventListener("click", cancelEdit);
    }

    var saveBtn = root.querySelector("#savePresets");
    if (saveBtn) {
      saveBtn.addEventListener("click", saveEdit);
    }
  }

  function renderEvents() {
    var log = Array.isArray(state.log) ? state.log : [];
    var people = state.people && typeof state.people === "object" ? state.people : {};
    var levels = { all: "Все", info: "Инфо", ok: "OK", warn: "Внимание", bad: "Ошибки" };
    var html = '<div class="head">' +
      '<div class="title">Журнал событий</div><div class="filters">';

    Object.keys(levels).forEach(function (key) {
      html += '<button type="button" class="filter' + (filter === key ? " active" : "") +
        '" data-filter="' + key + '">' + levels[key] + '</button>';
    });
    html += '</div></div>';

    // Фильтр по человеку/квартире: словарь код карты → кто это приходит от панели.
    var whoKeys = Object.keys(people);
    if (whoKeys.length) {
      html += '<div class="who"><select id="whoFilter">';
      html += '<option value="all"' + (who === "all" ? " selected" : "") + '>Все квартиры</option>';
      whoKeys.forEach(function (code) {
        html += '<option value="' + esc(code) + '"' + (who === String(code) ? " selected" : "") +
          '>' + esc(people[code]) + '</option>';
      });
      html += '</select></div>';
    }

    html += '<div class="list">';

    var rows = log.filter(function (entry) {
      if (filter !== "all" && entry.level !== filter) { return false; }
      if (who !== "all" && String(entry.key) !== who) { return false; }
      return true;
    });
    var limit = Number(state.limit) || 0;
    if (limit > 0) {
      rows = rows.slice(0, limit);
    }

    if (!rows.length) {
      html += '<div class="empty">Событий пока нет</div>';
    }

    rows.forEach(function (entry) {
      html += '<div class="row tone-' + esc(entry.level || "info") + '">' +
        '<span class="time">' + esc(entry.time || "") + '</span>' +
        '<span class="text">' + esc(entry.text || "") + '</span></div>';
    });

    html += '</div>';
    root.innerHTML = html;

    root.querySelectorAll(".filter").forEach(function (node) {
      node.addEventListener("click", function () {
        filter = node.dataset.filter || "all";
        render();
      });
    });

    var whoSelect = root.querySelector("#whoFilter");
    if (whoSelect) {
      whoSelect.addEventListener("change", function () {
        who = whoSelect.value || "all";
        render(true);
      });
    }
  }

  function signature() {
    return JSON.stringify({
      kind: state.kind,
      canStop: state.canStop,
      limit: state.limit,
      filter: filter,
      who: who,
      people: state.people,
      editing: editing,
      pendingSave: pendingSave,
      notice: notice,
      presets: state.presets,
      log: state.log
    });
  }

  function render(force) {
    var sig = signature();
    if (!force && sig === lastSig) {
      return;
    }
    lastSig = sig;
    if (state.kind === "events") {
      renderEvents();
    } else if (editing) {
      renderEditor();
    } else {
      renderPresets();
    }
  }

  function onValues(values) {
    Object.keys(values).forEach(function (key) {
      if (key === "presets" || key === "canStop" || key === "kind" || key === "limit" || key === "log" || key === "people") {
        state[key] = values[key];
      }
    });

    if (editing) {
      if (pendingSave && samePresets(state.presets)) {
        pendingSave = false;
        editing = false;
        draft = [];
        notice = "";
        if (saveTimer) {
          clearTimeout(saveTimer);
          saveTimer = 0;
        }
        render(true);
        return;
      }
      if (state.canStop) {
        pendingSave = false;
        editing = false;
        draft = [];
        notice = "";
        render(true);
        return;
      }
      return;
    }

    render();
  }

  window.addEventListener("message", function (event) {
    var message = event.data;
    if (!message || message.source !== "sia-scene" || message.type !== "values") {
      return;
    }
    onValues(message.values || {});
  });

  render(true);

  siaWidgetJsonFetch()
    .then(function (response) { return response.json(); })
    .then(function (widget) {
      var params = (widget && widget.params) || {};
      Object.keys(params).forEach(function (key) {
        if (state[key] === undefined) {
          state[key] = params[key];
        }
      });
      render(true);
    })
    .catch(function () {});
})();
