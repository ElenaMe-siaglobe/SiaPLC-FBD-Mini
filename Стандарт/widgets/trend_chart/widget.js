/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio / SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Живой тренд: запоминает полученные значения в браузере (не на плате), рисует
   температуру, цель и периоды работы нагревателя. Универсален для любых величин. */
(function () {
  'use strict';
  var demo = {
    title: 'ДИНАМИКА', value: null, unit: '°C', min: 20, max: 80, decimals: 1,
    reference: null, heating: false, windowSec: 45
  };
  var history = [];
  var title = document.getElementById('title');
  var valueEl = document.getElementById('value');
  var unitEl = document.getElementById('unit');
  var targetEl = document.getElementById('target');
  var svg = document.getElementById('chart');
  var plot = document.getElementById('trendPlot');
  var emptyEl = document.getElementById('empty');
  var stateEl = document.getElementById('stateText');
  var stateDot = document.getElementById('stateDot');
  var rangeEl = document.getElementById('range');

  function num(value) {
    if (value === null || value === undefined || value === '') return null;
    var n = Number(String(value).replace(',', '.'));
    return Number.isFinite(n) ? n : null;
  }
  function fmt(value, digits) {
    var n = num(value);
    if (n === null) return '—';
    var d = digits == null ? 1 : Number(digits);
    if (!Number.isFinite(d) || d < 0) d = 0;
    if (d > 2) d = 2;
    return n.toFixed(d).replace('.', ',');
  }
  function windowMs() {
    var sec = num(demo.windowSec);
    if (sec === null) sec = 45;
    return Math.max(5, Math.min(600, sec)) * 1000;
  }
  function sample() {
    var now = Date.now();
    var value = num(demo.value);
    if (value === null) return;
    history.push({ t: now, v: value, ref: num(demo.reference), heat: demo.heating === true });
    var cutoff = now - windowMs();
    while (history.length && history[0].t < cutoff) history.shift();
  }
  function esc(value) {
    return String(value).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
  }
  function draw() {
    var W = Math.round(plot.clientWidth || 0);
    var H = Math.round(plot.clientHeight || 0);
    if (W < 20 || H < 20) return;
    svg.setAttribute('viewBox', '0 0 ' + W + ' ' + H);
    var min = num(demo.min); if (min === null) min = 0;
    var max = num(demo.max); if (max === null || max <= min) max = min + 1;
    var now = Date.now();
    var span = windowMs();
    var t0 = now - span;
    var padL = 38, padR = 12, padT = 8, padB = 20;
    var pw = W - padL - padR;
    var ph = H - padT - padB;
    if (pw < 10 || ph < 10) return;
    var x = function (t) { return padL + Math.max(0, Math.min(1, (t - t0) / span)) * pw; };
    var y = function (v) { return padT + (1 - Math.max(0, Math.min(1, (v - min) / (max - min)))) * ph; };
    var parts = [];
    parts.push('<defs><linearGradient id="trendArea" x1="0" y1="0" x2="0" y2="1">' +
      '<stop offset="0%" class="trend-stop-top"></stop><stop offset="100%" class="trend-stop-bottom"></stop></linearGradient></defs>');
    // Горизонтальная сетка и подписи шкалы.
    for (var g = 0; g <= 4; g++) {
      var gv = min + (max - min) * g / 4;
      var gy = y(gv);
      parts.push('<line class="trend-grid" x1="' + padL + '" y1="' + gy + '" x2="' + (W - padR) + '" y2="' + gy + '"></line>');
      parts.push('<text class="trend-tick" x="' + (padL - 6) + '" y="' + (gy + 3) + '" text-anchor="end">' + esc(Math.round(gv)) + '°</text>');
    }
    // Временная сетка: понятно, что окно скользит вместе с временем.
    for (var k = 0; k <= 3; k++) {
      var gx = padL + pw * k / 3;
      parts.push('<line class="trend-grid" x1="' + gx + '" y1="' + padT + '" x2="' + gx + '" y2="' + (H - padB) + '"></line>');
    }
    // Оранжевые полосы: в эти интервалы нагреватель был включён.
    for (var i = 0; i + 1 < history.length; i++) {
      if (!history[i].heat) continue;
      var bx1 = x(history[i].t), bx2 = x(history[i + 1].t);
      if (bx2 > padL && bx1 < W - padR && bx2 > bx1) {
        parts.push('<rect class="trend-band" x="' + Math.max(padL, bx1) + '" y="' + padT + '" width="' + (Math.min(W - padR, bx2) - Math.max(padL, bx1)) + '" height="' + ph + '"></rect>');
      }
    }
    // Целевая линия — горизонталь на последней уставке.
    var ref = num(demo.reference);
    if (ref === null) {
      for (var r = history.length - 1; r >= 0; r--) { if (history[r].ref !== null) { ref = history[r].ref; break; } }
    }
    if (ref !== null && ref >= min && ref <= max) {
      var ry = y(ref);
      parts.push('<line class="trend-target" x1="' + padL + '" y1="' + ry + '" x2="' + (W - padR) + '" y2="' + ry + '"></line>');
    }
    var points = history.filter(function (p) { return p.t >= t0; });
    if (points.length) {
      var coords = points.map(function (p) { return x(p.t).toFixed(1) + ',' + y(p.v).toFixed(1); });
      var bottom = H - padB;
      parts.push('<path class="trend-area" d="M ' + x(points[0].t).toFixed(1) + ',' + bottom + ' L ' + coords.join(' L ') + ' L ' + x(points[points.length - 1].t).toFixed(1) + ',' + bottom + ' Z"></path>');
      parts.push('<polyline class="trend-temp" points="' + coords.join(' ') + '"></polyline>');
      var last = points[points.length - 1];
      parts.push('<circle class="trend-dot" cx="' + x(last.t).toFixed(1) + '" cy="' + y(last.v).toFixed(1) + '" r="4"></circle>');
      emptyEl.classList.add('hidden');
    } else {
      emptyEl.classList.remove('hidden');
    }
    svg.innerHTML = parts.join('');
  }
  function updateText() {
    title.textContent = demo.title || 'ДИНАМИКА';
    valueEl.textContent = fmt(demo.value, demo.decimals);
    unitEl.textContent = demo.unit || '°C';
    var ref = num(demo.reference);
    targetEl.textContent = ref === null ? '—' : fmt(ref, 0) + ' ' + (demo.unit || '°C');
    var v = num(demo.value);
    var on = demo.heating === true;
    stateDot.parentElement.className = 'trend-state' + (v === null ? '' : on ? ' heating' : (ref !== null && v > ref ? ' cooling' : ''));
    stateEl.textContent = v === null ? 'ожидание измерений'
      : on ? 'НАГРЕВ ВКЛЮЧЁН · тепло идёт в объект'
      : (ref !== null && v > ref ? 'НАГРЕВ ВЫКЛЮЧЕН · объект остывает' : 'НАГРЕВ ВЫКЛЮЧЕН · пауза');
    rangeEl.textContent = fmt(demo.min, 0) + '…' + fmt(demo.max, 0) + ' ' + (demo.unit || '°C') + ' · ' + Math.round(windowMs() / 1000) + ' с';
  }
  function refresh() { updateText(); draw(); }
  window.addEventListener('message', function (event) {
    var message = event.data;
    if (!message || message.source !== 'sia-scene' || message.type !== 'values') return;
    var values = message.values || {};
    Object.keys(values).forEach(function (key) { demo[key] = values[key]; });
    refresh();
  });
  setInterval(function () {
    sample(); updateText(); draw();
  }, 650);
  if (window.ResizeObserver) new ResizeObserver(function () { draw(); }).observe(plot);
  else window.addEventListener('resize', draw);
  refresh();
})();
