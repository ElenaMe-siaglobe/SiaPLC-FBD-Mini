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
  var NS = "http://www.w3.org/2000/svg";
  function svg(t, a) { var e = document.createElementNS(NS, t); for (var k in a) e.setAttribute(k, a[k]); return e; }
  function esc(s) { return String(s == null ? "" : s).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;"); }
  function num(v, fb) { var n = Number(String(v == null ? "" : v).replace(",", ".")); return isFinite(n) ? n : fb; }

  function makeMano(cfg) {
    cfg = cfg || {};
    var vmin = num(cfg.min, 0), vmax = num(cfg.max, 10), unit = cfg.unit || "бар";
    var warn = num(cfg.warn, 6), alarm = num(cfg.alarm, 8);
    var cx = 100, cy = 100;
    function pol(r, a) { var t = a * Math.PI / 180; return [cx + r * Math.sin(t), cy - r * Math.cos(t)]; }
    function arc(r, a0, a1) { var p0 = pol(r, a0), p1 = pol(r, a1), lg = (a1 - a0) > 180 ? 1 : 0; return "M" + p0[0].toFixed(2) + " " + p0[1].toFixed(2) + " A" + r + " " + r + " 0 " + lg + " 1 " + p1[0].toFixed(2) + " " + p1[1].toFixed(2); }
    function ang(v) { return -135 + ((v - vmin) / ((vmax - vmin) || 1)) * 270; }
    var wrap = document.createElement("div"); wrap.className = "pgw";
    var head = document.createElement("div"); head.className = "mhead";
    head.innerHTML = '<span class="mtitle"></span><span class="mmod"></span>';
    wrap.appendChild(head);
    var s = svg("svg", { viewBox: "0 0 200 200", "class": "mdial" });
    var defs = svg("defs", {});
    function lg(id, stops, x1, y1, x2, y2) { var g = svg("linearGradient", { id: id, x1: x1, y1: y1, x2: x2, y2: y2 }); stops.forEach(function (st) { g.appendChild(svg("stop", { offset: st[0], "stop-color": st[1] })); }); defs.appendChild(g); }
    function rg(id, stops, ccx, ccy, rr) { var g = svg("radialGradient", { id: id, cx: ccx, cy: ccy, r: rr }); stops.forEach(function (st) { g.appendChild(svg("stop", { offset: st[0], "stop-color": st[1] })); }); defs.appendChild(g); }
    lg("mgBez", [["0%", "#eef1f7"], ["30%", "#9aa3b2"], ["55%", "#5b6472"], ["82%", "#c3cad6"], ["100%", "#6f7787"]], "0%", "0%", "100%", "100%");
    rg("mgFace", [["0%", "#fcf9ef"], ["70%", "#f2eddb"], ["100%", "#dcd4bb"]], "50%", "36%", "78%");
    rg("mgHub", [["0%", "#f8fafc"], ["55%", "#cdd6e2"], ["100%", "#475569"]], "35%", "32%", "75%");
    lg("mgGlare", [["0%", "rgba(255,255,255,.55)"], ["60%", "rgba(255,255,255,.12)"], ["100%", "rgba(255,255,255,0)"]], "0%", "0%", "0%", "100%");
    s.appendChild(defs);
    s.appendChild(svg("circle", { cx: cx, cy: cy, r: 96, "class": "mbezel" }));
    s.appendChild(svg("circle", { cx: cx, cy: cy, r: 85, "class": "mface" }));
    var zonesGroup = svg("g", {});
    s.appendChild(zonesGroup);
    for (var i = 0; i <= 10; i++) {
      var vv = vmin + (vmax - vmin) * i / 10, a = ang(vv);
      var o1 = pol(78, a), o2 = pol(66, a);
      s.appendChild(svg("line", { x1: o1[0].toFixed(2), y1: o1[1].toFixed(2), x2: o2[0].toFixed(2), y2: o2[1].toFixed(2), "class": "mtickM" }));
      if (i < 10) { var a2 = ang(vv + (vmax - vmin) / 20); var m1 = pol(78, a2), m2 = pol(72, a2); s.appendChild(svg("line", { x1: m1[0].toFixed(2), y1: m1[1].toFixed(2), x2: m2[0].toFixed(2), y2: m2[1].toFixed(2), "class": "mtickm" })); }
      var tp = pol(55, a); var tx = svg("text", { x: tp[0].toFixed(2), y: tp[1].toFixed(2), "class": "mnum", "text-anchor": "middle", "dominant-baseline": "middle" }); tx.textContent = String(Math.round(vv)); s.appendChild(tx);
    }
    var tu = svg("text", { x: cx, y: 133, "class": "munit", "text-anchor": "middle" }); s.appendChild(tu);
    var tb = svg("text", { x: cx, y: 148, "class": "mbrand", "text-anchor": "middle" }); s.appendChild(tb);
    var g = svg("g", { "class": "mneedle" });
    g.appendChild(svg("polygon", { points: "100,36 96.6,104 103.4,104" }));
    g.appendChild(svg("polygon", { points: "97.6,102 102.4,102 100,117" }));
    s.appendChild(g);
    s.appendChild(svg("circle", { cx: cx, cy: cy, r: 7, "class": "mhub" }));
    s.appendChild(svg("ellipse", { cx: 74, cy: 70, rx: 52, ry: 27, "class": "mglare", transform: "rotate(-24 74 70)" }));
    wrap.appendChild(s);
    var val = document.createElement("div"); val.className = "mval";
    val.innerHTML = '<span class="dv">0.0</span><span class="u"></span>';
    wrap.appendChild(val);
    var lab = document.createElement("div"); lab.className = "dlab"; wrap.appendChild(lab);

    var dv = val.querySelector(".dv"), uv = val.querySelector(".u");
    function drawZones() {
      while (zonesGroup.firstChild) zonesGroup.removeChild(zonesGroup.firstChild);
      var zs = [{ from: vmin, to: warn, cls: "mz-g" }, { from: warn, to: alarm, cls: "mz-y" }, { from: alarm, to: vmax, cls: "mz-r" }];
      zs.forEach(function (z) { var a0 = ang(Math.max(z.from, vmin)), a1 = ang(Math.min(z.to, vmax)); if (a1 > a0) zonesGroup.appendChild(svg("path", { d: arc(82, a0, a1), "class": "mzone " + z.cls })); });
    }
    function set(v) {
      var f = (v - vmin) / ((vmax - vmin) || 1); f = Math.max(0, Math.min(1, f));
      g.setAttribute("transform", "rotate(" + (-135 + f * 270).toFixed(2) + " " + cx + " " + cy + ")");
      var dec = num(cfg.decimals, 1); dec = Math.max(0, Math.min(3, Math.round(dec)));
      dv.textContent = (typeof v === "number" && isFinite(v)) ? v.toFixed(dec) : String(v);
      dv.style.color = (v >= alarm) ? "#f87171" : (v >= warn) ? "#fbbf24" : "#e2e8f0";
    }
    function update(c) {
      vmin = num(c.min, vmin); vmax = num(c.max, vmax); if (vmax <= vmin) vmax = vmin + 1;
      warn = num(c.warn, warn); alarm = num(c.alarm, alarm); unit = c.unit != null ? c.unit : unit;
      cfg.decimals = c.decimals != null ? c.decimals : cfg.decimals;
      wrap.querySelector(".mtitle").textContent = c.title != null ? c.title : "Давление";
      tu.textContent = String(unit).toUpperCase();
      tb.textContent = c.face != null ? c.face : "";
      uv.textContent = unit;
      lab.textContent = c.label != null ? c.label : (vmin + " … " + vmax + " " + unit);
      drawZones();
      set(num(c.value, vmin));
    }
    update(cfg);
    return { el: wrap, set: set, update: update };
  }

  function run() {
    var demo = { title: "Давление", value: 3.5, unit: "бар", min: 0, max: 10, warn: 6, alarm: 8, decimals: 1 };
    var query = new URLSearchParams(window.location.search || "");
    var queryHas = {}, liveHas = {};
    function applyQuery() {
      ["title","value","unit","min","max","warn","alarm","decimals","face","label"].forEach(function (k) {
        if (query.get(k) != null) { demo[k] = query.get(k); queryHas[k] = true; }
      });
    }
    applyQuery();
    var root = document.getElementById("wb");
    var gauge = makeMano(demo);
    root.appendChild(gauge.el);
    function apply() { gauge.update(demo); }
    window.addEventListener("message", function (event) {
      var msg = event.data;
      if (!msg || msg.source !== "sia-scene" || msg.type !== "values") return;
      var v = msg.values || {};
      Object.keys(v).forEach(function (k) { demo[k] = v[k]; liveHas[k] = true; });
      apply();
    });
    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      Object.keys(p).forEach(function (k) { if (!queryHas[k] && !liveHas[k]) demo[k] = p[k]; });
      apply();
    }).catch(function () { apply(); });
  }
  if (document.readyState !== "loading") run(); else document.addEventListener("DOMContentLoaded", run);
})();
