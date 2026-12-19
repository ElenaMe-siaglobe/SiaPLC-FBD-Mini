/* SiaGlobe: параметры виджета. В srcdoc-встраивании (панель/HMI) widget.json
   запрашивать нельзя — относительный URL уходит в корень и даёт 404;
   параметры приходят сообщением из панели. */
function siaWidgetJsonFetch() {
  if (window.__siaEmbedded) {
    return Promise.resolve({
      ok: false,
      json: function () { return Promise.resolve({}); }
    });
  }
  return fetch("widget.json", { cache: "no-store" });
}
/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
(function () {
  var COUNT = 30;
  var props = {
    title: "МОЩНОСТЬ",
    value: 42,
    unit: "%",
    min: 0,
    max: 100,
    decimals: 0,
    warnHigh: 70,
    alarmHigh: 90,
    holdMs: 1800,
    decay: 0.7,
    showPeakFrom: 0
  };
  var peak = 0;
  var peakAt = 0;
  var segs = [];

  function num(value, fallback) {
    var n = Number(String(value == null ? "" : value).replace(",", "."));
    return isFinite(n) ? n : fallback;
  }

  function clamp(n, lo, hi) {
    return Math.max(lo, Math.min(hi, n));
  }

  function normalize(value) {
    var min = num(props.min, 0);
    var max = num(props.max, 100);
    if (max <= min) { max = min + 1; }
    var v = clamp(num(value, min), min, max);
    return ((v - min) / (max - min)) * 100;
  }

  function build() {
    var scale = document.getElementById("scale");
    if (!scale || segs.length) { return; }
    for (var i = 0; i < COUNT; i += 1) {
      var seg = document.createElement("div");
      seg.className = "peak-seg";
      scale.appendChild(seg);
      segs.push(seg);
    }
  }

  function zoneOf(index) {
    var warn = clamp(num(props.warnHigh, 70), 1, 99);
    var alarm = clamp(num(props.alarmHigh, 90), warn + 1, 100);
    var green = Math.round((warn / 100) * COUNT);
    var yellow = Math.round((alarm / 100) * COUNT);
    if (index < green) { return 0; }
    return index < yellow ? 1 : 2;
  }

  function render() {
    var title = document.getElementById("title");
    var valueEl = document.getElementById("value");
    var unitEl = document.getElementById("unit");
    var range = document.getElementById("range");
    var label = document.getElementById("peakLabel");
    var marker = document.getElementById("marker");
    if (!valueEl || !marker) { return; }

    var pct = normalize(props.value);
    var decimals = clamp(Math.round(num(props.decimals, 0)), 0, 3);
    var shown = num(props.value, 0);

    if (title) { title.textContent = props.title || "МОЩНОСТЬ"; }
    if (unitEl) { unitEl.textContent = props.unit || ""; }
    valueEl.textContent = shown.toFixed(decimals).replace(".", ",");
    if (range) {
      range.textContent = String(num(props.min, 0)) + "–" + String(num(props.max, 100)) + " " + (props.unit || "");
    }

    var lit = Math.round((pct / 100) * COUNT);
    segs.forEach(function (seg, index) {
      seg.className = "peak-seg z" + zoneOf(index) + (index < lit ? " on" : "");
    });

    if (pct >= peak) {
      peak = pct;
      peakAt = Date.now();
    } else if (peakAt > 0 && Date.now() - peakAt > num(props.holdMs, 1800)) {
      peak = Math.max(pct, peak - num(props.decay, 0.7));
    }

    var peakIndex = clamp(Math.round((peak / 100) * COUNT) - 1, 0, COUNT - 1);
    if (peak > 0.5 && segs[peakIndex]) { segs[peakIndex].classList.add("peak"); }

    var showFrom = num(props.showPeakFrom, 0);
    if (peak > 0.5 && peak >= showFrom) {
      marker.style.display = "block";
      marker.style.left = clamp(peak, 0, 100) + "%";
    } else {
      marker.style.display = "none";
    }

    if (label) {
      if (peak <= 0.5) {
        label.textContent = "ПИК —";
        label.className = "quiet";
      } else {
        var peakValue = num(props.min, 0) + (num(props.max, 100) - num(props.min, 0)) * peak / 100;
        label.textContent = "ПИК " + peakValue.toFixed(decimals).replace(".", ",") + " " + (props.unit || "");
        label.className = "";
      }
    }
  }

  function run() {
    build();
    var query = new URLSearchParams(window.location.search || "");
    ["title", "value", "unit", "min", "max", "decimals", "warnHigh", "alarmHigh",
      "holdMs", "decay", "showPeakFrom"].forEach(function (key) {
      if (query.get(key) != null) { props[key] = query.get(key); }
    });

    var card = document.getElementById("card");
    if (card) {
      card.addEventListener("click", function () {
        peak = normalize(props.value);
        peakAt = 0;
        render();
      });
    }

    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene" || message.type !== "values") { return; }
      var values = message.values || {};
      Object.keys(values).forEach(function (key) { props[key] = values[key]; });
      render();
    });

    siaWidgetJsonFetch()
      .then(function (r) { return r.json(); })
      .then(function (widget) {
        var p = (widget && (widget.params || widget.demo)) || {};
        Object.keys(p).forEach(function (key) { props[key] = p[key]; });
        render();
      })
      .catch(function () { render(); });

    setInterval(render, 120);
    render();
  }

  if (document.readyState !== "loading") { run(); }
  else { document.addEventListener("DOMContentLoaded", run); }
})();
