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
    var root = document.getElementById("menu");
    if (!root) return;
    var items = parseItems(demo.items);
    if (!items.length) items = [{ id: "main", label: "Главная" }];
    var active = demo.active != null ? String(demo.active) : (items[0] && items[0].id);
    // ensure active exists
    var found = false;
    for (var i = 0; i < items.length; i++) { if (String(items[i].id) === active) { found = true; break; } }
    if (!found) active = items[0].id;

    root.innerHTML = "";
    items.forEach(function (item) {
      var btn = document.createElement("button");
      btn.type = "button";
      btn.setAttribute("role", "tab");
      btn.dataset.id = item.id;
      btn.textContent = item.label;
      var isActive = String(item.id) === active;
      btn.className = isActive ? "active" : "";
      btn.setAttribute("aria-selected", isActive ? "true" : "false");
      btn.addEventListener("click", function () {
        demo.active = item.id;
        apply(demo);
        // Сообщить хосту (панели) о навигации, если виджет встроен в панель
        try {
          window.parent.postMessage({ source: "sia-widget", type: "navigate", page: item.id, active: item.id }, "*");
        } catch (e) {}
      });
      root.appendChild(btn);
    });

    // прокрутить активную вкладку в видимую область (полезно на узком экране)
    var activeBtn = root.querySelector("button.active");
    if (activeBtn && activeBtn.scrollIntoView) {
      try { activeBtn.scrollIntoView({ block: "nearest", inline: "nearest" }); } catch (e) {}
    }
  }

  function run() {
    var demo = { items: "status:Состояние|programs:Программы|settings:Настройки|wifi:WiFi|events:Журнал", active: "status" };
    var query = new URLSearchParams(window.location.search || "");
    function applyQuery() {
      if (query.get("items") != null) demo.items = query.get("items");
      if (query.get("active") != null) demo.active = query.get("active");
    }
    applyQuery();

    window.addEventListener("message", function (event) {
      var msg = event.data;
      if (!msg || msg.source !== "sia-scene" || msg.type !== "values") return;
      var v = msg.values || {};
      if (v.items != null) demo.items = v.items;
      if (v.active != null) demo.active = v.active;
      apply(demo);
    });

    siaWidgetJsonFetch()
      .then(function (r) { return r.json(); })
      .then(function (w) {
        var p = (w && (w.params || w.demo)) || {};
        if (p.items != null) demo.items = p.items;
        if (p.active != null) demo.active = p.active;
        applyQuery();
        apply(demo);
      })
      .catch(function () { apply(demo); });
  }

  if (document.readyState !== "loading") run(); else document.addEventListener("DOMContentLoaded", run);
})();
