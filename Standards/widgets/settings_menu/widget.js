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
(function () {
  function parseItems(raw) {
    if (Array.isArray(raw)) {
      return raw.map(function (it, i) {
        if (typeof it === "string") return { id: it, label: it };
        return { id: it.id != null ? String(it.id) : String(i), label: it.label != null ? String(it.label) : String(it.id || i) };
      });
    }
    var text = raw == null ? "" : String(raw);
    if (!text) return [];
    return text.split("|").map(function (part) {
      var p = part.trim();
      if (!p) return null;
      var idx = p.indexOf(":");
      if (idx === -1) return { id: p, label: p };
      return { id: p.slice(0, idx).trim(), label: p.slice(idx + 1).trim() || p.slice(0, idx).trim() };
    }).filter(Boolean);
  }

  function apply(demo) {
    var titleEl = document.getElementById("title");
    var list = document.getElementById("list");
    if (titleEl) {
      titleEl.textContent = demo.title || "Настройки";
      titleEl.style.display = demo.title ? "" : "none";
    }
    if (!list) return;

    var items = parseItems(demo.items);
    if (!items.length) items = [{ id: "general", label: "Общие" }];
    var active = demo.active != null ? String(demo.active) : items[0].id;
    var found = false;
    for (var i = 0; i < items.length; i++) { if (String(items[i].id) === active) { found = true; break; } }
    if (!found) active = items[0].id;

    list.innerHTML = "";
    items.forEach(function (item) {
      var btn = document.createElement("button");
      btn.type = "button";
      btn.setAttribute("role", "tab");
      var isActive = String(item.id) === active;
      btn.className = isActive ? "active" : "";
      btn.setAttribute("aria-selected", isActive ? "true" : "false");

      var label = document.createElement("span");
      label.className = "label";
      label.textContent = item.label;
      var chev = document.createElement("span");
      chev.className = "chev";
      chev.textContent = "›";
      btn.appendChild(label);
      btn.appendChild(chev);

      btn.addEventListener("click", function () {
        demo.active = item.id;
        apply(demo);
        try {
          window.parent.postMessage({ source: "sia-widget", type: "navigate", page: item.id, active: item.id }, "*");
        } catch (e) {}
      });
      list.appendChild(btn);
    });
  }

  function run() {
    var demo = { title: "Настройки", items: "general:Общие|limits:Уставки и пределы|network:Сеть / WiFi|service:Сервис", active: "general" };
    var query = new URLSearchParams(window.location.search || "");
    function applyQuery() {
      ["title", "items", "active"].forEach(function (k) { if (query.get(k) != null) demo[k] = query.get(k); });
    }
    applyQuery();

    window.addEventListener("message", function (event) {
      var msg = event.data;
      if (!msg || msg.source !== "sia-scene" || msg.type !== "values") return;
      var v = msg.values || {};
      Object.keys(v).forEach(function (k) { if (demo[k] !== undefined) demo[k] = v[k]; });
      apply(demo);
    });

    siaWidgetJsonFetch()
      .then(function (r) { return r.json(); })
      .then(function (w) {
        var p = (w && (w.params || w.demo)) || {};
        Object.keys(p).forEach(function (k) { demo[k] = p[k]; });
        applyQuery();
        apply(demo);
      })
      .catch(function () { apply(demo); });
  }

  if (document.readyState !== "loading") run(); else document.addEventListener("DOMContentLoaded", run);
})();
