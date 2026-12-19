/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* SiaGlobe: таблица из массива объектов. В srcdoc-встраивании (панель/HMI)
   widget.json не запрашивается — данные приходят сообщением из панели. */
function siaWidgetJsonFetch() {
  if (window.__siaEmbedded) {
    return Promise.resolve({
      ok: false,
      json: function () { return Promise.resolve({}); }
    });
  }
  return fetch("widget.json", { cache: "no-store" });
}

(function () {
  "use strict";

  var titleNode = document.getElementById("title");
  var countNode = document.getElementById("count");
  var headNode = document.getElementById("head");
  var bodyNode = document.getElementById("body");
  var emptyNode = document.getElementById("empty");

  var lastState = null;

  function cellText(value) {
    if (value === null || value === undefined) return "";
    if (typeof value === "object") {
      try { return JSON.stringify(value); } catch (error) { return String(value); }
    }
    return String(value);
  }

  function columnList(state, rows) {
    var text = String(state.columns || "").trim();
    if (text.length > 0) {
      return text.split(",").map(function (item) { return item.trim(); }).filter(function (item) { return item.length > 0; });
    }
    if (rows.length > 0 && rows[0] && typeof rows[0] === "object") {
      return Object.keys(rows[0]);
    }
    return [];
  }

  function render(state) {
    lastState = state || {};
    var rows = Array.isArray(lastState.rows) ? lastState.rows : [];
    var limit = Number(lastState.limit || 0);
    if (limit > 0 && rows.length > limit) rows = rows.slice(0, limit);
    var columns = columnList(lastState, rows);

    titleNode.textContent = String(lastState.title || "Таблица");
    countNode.textContent = String(rows.length);

    headNode.textContent = "";
    bodyNode.textContent = "";
    if (columns.length === 0 || rows.length === 0) {
      emptyNode.classList.add("visible");
      emptyNode.textContent = rows.length === 0 ? "нет данных" : "нет колонок";
      return;
    }
    emptyNode.classList.remove("visible");

    var headRow = document.createElement("tr");
    columns.forEach(function (column) {
      var th = document.createElement("th");
      th.textContent = column;
      headRow.appendChild(th);
    });
    headNode.appendChild(headRow);

    rows.forEach(function (row) {
      var tr = document.createElement("tr");
      columns.forEach(function (column) {
        var td = document.createElement("td");
        td.textContent = cellText(row ? row[column] : "");
        tr.appendChild(td);
      });
      bodyNode.appendChild(tr);
    });
  }

  window.addEventListener("message", function (event) {
    var message = event.data;
    if (!message || message.source !== "sia-scene" || message.type !== "values") return;
    render(message.values || {});
  });

  // Демо для редактора: пока нет живого сообщения, показываем строки из widget.json.
  siaWidgetJsonFetch()
    .then(function (response) { return response.json(); })
    .then(function (widget) {
      if (lastState) return;
      var demo = widget && (widget.demo || widget.params);
      if (demo && Array.isArray(demo.rows)) render(demo);
    })
    .catch(function () {});
})();
