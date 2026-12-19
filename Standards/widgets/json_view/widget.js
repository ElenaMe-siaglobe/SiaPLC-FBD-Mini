/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Виджет «JSON проекта». Данные берутся ТОЛЬКО живым HTTP-запросом:
// GET /api/templates — список файлов (имя, путь, размер, источник),
// GET /api/template?file=... — текст выбранного файла.
// Вшитых копий нет: если LittleFS не прошит или файла нет — показываем путь, где искали.
(function () {
  "use strict";

  var titleEl = document.getElementById("jv-title");
  var filesEl = document.getElementById("jv-files");
  var metaEl = document.getElementById("jv-meta");
  var textEl = document.getElementById("jv-text");
  var refreshEl = document.getElementById("jv-refresh");

  var files = [];
  var current = "";

  function esc(value) {
    return String(value == null ? "" : value)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function setMeta(text, bad) {
    if (!metaEl) return;
    metaEl.textContent = text;
    metaEl.className = "jv-meta" + (bad ? " bad" : "");
  }

  function setText(text, bad) {
    if (!textEl) return;
    textEl.textContent = text;
    textEl.className = "jv-text" + (bad ? " bad" : "");
  }

  function renderFiles() {
    if (!filesEl) return;
    if (!files.length) {
      filesEl.innerHTML = '<span class="jv-empty">Файлов нет</span>';
      return;
    }

    filesEl.innerHTML = files.map(function (file) {
      var active = file.name === current ? " on" : "";
      return '<button type="button" class="jv-file' + active + '" data-file="' + esc(file.name) + '">' +
        esc(file.name) + "</button>";
    }).join("");
  }

  function boardPath(name) {
    return "LittleFS:/templates/" + name;
  }

  function loadFile(name) {
    current = name;
    renderFiles();
    if (!name) {
      setMeta("Файл не выбран", true);
      setText("Файл не найден в LittleFS: " + boardPath(""), true);
      return;
    }

    var item = files.filter(function (file) { return file.name === name; })[0] || {};
    var path = item.fsPath || boardPath(name);
    var source = item.source || "LittleFS";

    setMeta(source + " · " + path + (item.bytes ? " · " + item.bytes + " Б" : ""));
    setText("Загрузка…", false);

    fetch("/api/template?file=" + encodeURIComponent(name), {
      cache: "no-store",
      headers: { "Cache-Control": "no-store" }
    }).then(function (response) {
      if (!response.ok) {
        return response.json().then(function (data) {
          throw new Error((data && data.error) || ("HTTP " + response.status));
        }).catch(function () {
          throw new Error("Файл не найден в LittleFS: " + path);
        });
      }
      return response.text();
    }).then(function (text) {
      setText(text || "(пусто)", false);
    }).catch(function (error) {
      setMeta("Файл не найден в LittleFS · " + path, true);
      setText(String(error && error.message ? error.message : error), true);
    });
  }

  function loadIndex() {
    if (filesEl) filesEl.innerHTML = '<span class="jv-empty">Загрузка списка…</span>';
    setMeta("GET /api/templates", false);
    setText("Загрузка…", false);

    fetch("/api/templates", { cache: "no-store", headers: { "Cache-Control": "no-store" } })
      .then(function (response) { return response.json(); })
      .then(function (data) {
        files = Array.isArray(data && data.files) ? data.files : [];
        if (!files.length) {
          setMeta("Файлов нет · " + (data && data.folder ? data.folder : "LittleFS:/templates"), true);
          setText("Файл не найден в LittleFS: LittleFS:/templates", true);
          renderFiles();
          return;
        }

        setMeta((data.source || "LittleFS") + " · файлов: " + files.length +
          (data.folder ? " · " + data.folder : ""));
        renderFiles();
        loadFile(files[0].name);
      })
      .catch(function (error) {
        files = [];
        setMeta("Список не получен: " + (error && error.message ? error.message : error), true);
        setText("Файл не найден в LittleFS: LittleFS:/templates", true);
        renderFiles();
      });
  }

  if (filesEl) {
    filesEl.addEventListener("click", function (event) {
      var target = event.target && event.target.closest ? event.target.closest("[data-file]") : null;
      if (target) loadFile(target.getAttribute("data-file"));
    });
  }

  if (refreshEl) refreshEl.addEventListener("click", loadIndex);

  window.addEventListener("message", function (event) {
    var msg = event.data;
    if (!msg || msg.source !== "sia-scene" || msg.type !== "values") return;
    var values = msg.values || {};
    if (values.title && titleEl) titleEl.textContent = values.title;
  });

  loadIndex();
})();
