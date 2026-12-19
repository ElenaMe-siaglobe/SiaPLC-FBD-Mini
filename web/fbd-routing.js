/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Геометрия и трассировка проводов. */
(function (FBD) {
  'use strict';

  // Общие данные из предыдущих модулей.
  const canvas = FBD.el.canvas;
  const blocksEl = FBD.el.blocksEl;
  const state = FBD.state;
  const GRID = FBD.GRID;

  function portCenter(blockId, portId, dir) {
    // Участник свёрнутого узла: его контакт живёт на макроблоке. Ключ контакта
    // включает исходный блок и порт, поэтому два одинаковых «in» не сливаются.
    const group = typeof FBD.groupForBlock === 'function' ? FBD.groupForBlock(blockId) : null;
    if (group) {
      portId = dir + ':' + blockId + '.' + portId;
      blockId = group.id;
    }
    const port = blocksEl.querySelector('.fbd-port[data-block="' + CSS.escape(blockId) + '"][data-port="' + CSS.escape(portId) + '"][data-dir="' + dir + '"]');
    if (!port) return null;
    const canvasRect = canvas.getBoundingClientRect();
    const r = port.getBoundingClientRect();
    return {
      x: (r.left + r.width / 2 - canvasRect.left) / state.zoom,
      y: (r.top + r.height / 2 - canvasRect.top) / state.zoom
    };
  }


  function wireColor(type) {
    if (type === 'bool') return 'var(--blue)';
    if (type === 'string') return 'var(--warn)';
    if (type === 'int') return 'var(--int)';
    return 'var(--green)';
  }


  // ── ортогональная трассировка проводов ─────────────────────────────────
  // Геометрия проводов не зависит от сетки блоков: отступ от карточки и шаг между
  // параллельными линиями — фиксированные, поэтому на сетке 8 линии не слипаются,
  // а на сетке 24 не разлетаются.
  // stub — вылет прямо от порта: чем длиннее, тем позже линия загибается.
  // lane — шаг между параллельными линиями: по нему же выравниваются коридоры,
  // иначе две линии из соседних пинов идут в 2–4 px друг от друга и слипаются.
  const ROUTE = { stub: 26, clear: 16, track: 12, lane: 12, radius: 8 };

  const laneUse = new Map();

  // Занятые вертикальные коридоры: по ним видно, какая линия уже прошла рядом.
  const verticalUse = [];

  function takeLane(key) {
    const used = laneUse.get(key) || 0;
    laneUse.set(key, used + 1);
    return used * ROUTE.lane;
  }

  const snapLane = (value) => Math.round(value / ROUTE.lane) * ROUTE.lane;

  const spansOverlap = (y1, y2, a1, a2) => Math.min(y2, a2) - Math.max(y1, a1) > 0;

  // Развести вертикаль с уже нарисованными: сдвигаем на шаг, пока не станет свободно.
  function separateVertical(x, y1, y2, free) {
    const top = Math.min(y1, y2);
    const bottom = Math.max(y1, y2);
    const candidates = [x, x + ROUTE.lane, x - ROUTE.lane, x + ROUTE.lane * 2, x - ROUTE.lane * 2];

    for (const candidate of candidates) {
      if (!free(candidate)) continue;
      const clash = verticalUse.some((used) =>
        Math.abs(used.x - candidate) < ROUTE.lane - 2 && spansOverlap(top, bottom, used.y1, used.y2));
      if (!clash) {
        verticalUse.push({ x: candidate, y1: top, y2: bottom });
        return candidate;
      }
    }

    verticalUse.push({ x, y1: top, y2: bottom });
    return x;
  }

  // Магистраль почти на высоте порта — прижимаем к порту: без лишнего зигзага.
  function snapTrack(ty, portY) {
    return Math.abs(ty - portY) <= 6 ? portY : ty;
  }


  function blockRects() {
    return [...blocksEl.querySelectorAll('.fbd-block')]
      .map((el) => ({
        id: el.getAttribute('data-id') || '',
        x: el.offsetLeft,
        y: el.offsetTop,
        w: el.offsetWidth,
        h: el.offsetHeight
      }))
      .filter((rect) => rect.id && rect.w > 0 && rect.h > 0);
  }


  function obstacles(rects, skip, margin) {
    const pad = margin === undefined ? ROUTE.clear : margin;
    return rects
      .filter((rect) => !skip.has(rect.id))
      .map((rect) => ({
        x: rect.x - pad,
        y: rect.y - pad,
        w: rect.w + pad * 2,
        h: rect.h + pad * 2
      }));
  }


  function hFree(obs, x1, x2, y) {
    const left = Math.min(x1, x2);
    const right = Math.max(x1, x2);
    return !obs.some((o) => y > o.y && y < o.y + o.h && right > o.x && left < o.x + o.w);
  }


  function vFree(obs, x, y1, y2) {
    const top = Math.min(y1, y2);
    const bottom = Math.max(y1, y2);
    return !obs.some((o) => x > o.x && x < o.x + o.w && bottom > o.y && top < o.y + o.h);
  }


  function orthPath(points, radius) {
    const clean = [];
    points.forEach((point) => {
      const last = clean[clean.length - 1];
      if (last && Math.abs(last[0] - point[0]) < 0.05 && Math.abs(last[1] - point[1]) < 0.05) return;
      clean.push([point[0], point[1]]);
    });
    for (let i = clean.length - 2; i > 0; i--) {
      const prev = clean[i - 1];
      const cur = clean[i];
      const next = clean[i + 1];
      const flatX = Math.abs(prev[0] - cur[0]) < 0.05 && Math.abs(cur[0] - next[0]) < 0.05;
      const flatY = Math.abs(prev[1] - cur[1]) < 0.05 && Math.abs(cur[1] - next[1]) < 0.05;
      if (flatX || flatY) clean.splice(i, 1);
    }
    if (clean.length < 2) return '';
    const n = (v) => v.toFixed(1);
    let d = 'M ' + n(clean[0][0]) + ' ' + n(clean[0][1]);
    for (let i = 1; i < clean.length - 1; i++) {
      const x0 = clean[i - 1][0], y0 = clean[i - 1][1];
      const x1 = clean[i][0], y1 = clean[i][1];
      const x2 = clean[i + 1][0], y2 = clean[i + 1][1];
      const inLen = Math.hypot(x1 - x0, y1 - y0) || 1;
      const outLen = Math.hypot(x2 - x1, y2 - y1) || 1;
      const r = Math.min(radius, inLen / 2, outLen / 2);
      d += ' L ' + n(x1 - ((x1 - x0) / inLen) * r) + ' ' + n(y1 - ((y1 - y0) / inLen) * r) +
        ' Q ' + n(x1) + ' ' + n(y1) + ' ' + n(x1 + ((x2 - x1) / outLen) * r) + ' ' + n(y1 + ((y2 - y1) / outLen) * r);
    }
    const last = clean[clean.length - 1];
    return d + ' L ' + n(last[0]) + ' ' + n(last[1]);
  }


  // Маршрут провода: кандидаты — горизонтали на комфортном отступе от карточек и
  // вертикальные коридоры с фиксированным шагом; берём самый короткий свободный.
  function routePoints(a, b, fromRect, toRect, rects, skip) {
    const obs = obstacles(rects, skip, ROUTE.clear);            // чужие карточки, отступ 16
    const trackAll = obstacles(rects, new Set(), ROUTE.track);  // все карточки, включая свои, 12

    const sx = fromRect ? Math.max(a.x + ROUTE.stub, fromRect.x + fromRect.w + ROUTE.clear) : a.x + ROUTE.stub;
    const tx = toRect ? Math.min(b.x - ROUTE.stub, toRect.x - ROUTE.clear) : b.x - ROUTE.stub;
    const start = [a.x, a.y];
    const end = [b.x, b.y];

    // порты на одной высоте и между ними пусто — одна горизонталь.
    // Вылеты от портов идут по чужим карточкам, середина — по всем, включая свои.
    if (Math.abs(a.y - b.y) < 1) {
      const dir = b.x >= a.x ? 1 : -1;
      const mid1 = a.x + dir * ROUTE.stub;
      const mid2 = b.x - dir * ROUTE.stub;
      if (hFree(obs, a.x, mid1, a.y) && hFree(obs, mid2, b.x, a.y) && hFree(trackAll, mid1, mid2, a.y)) {
        return [start, end];
      }
    }

    // горизонтали: на высоте портов, в 12 px над и под каждой карточкой, посередине полос
    const heights = new Set([a.y, b.y]);
    for (const rect of rects) {
      heights.add(rect.y - ROUTE.track);
      heights.add(rect.y + rect.h + ROUTE.track);
    }
    const edges = [...new Set(rects.flatMap((r) => [r.y, r.y + r.h]))].sort((p, q) => p - q);
    for (let i = 0; i + 1 < edges.length; i++) {
      if (edges[i + 1] - edges[i] > ROUTE.track * 3) heights.add((edges[i] + edges[i + 1]) / 2);
    }

    const steps = (base, dir) => {
      const list = [];
      for (let k = 0; k <= 6; k++) list.push(base + dir * k * ROUTE.lane);
      return list;
    };
    // Коридоры выравниваем по шагу линий: иначе соседние провода идут в 2–4 px.
    const align = (list) => [...new Set(list.map(snapLane))];
    const srcs = align(steps(sx, 1));
    const dsts = align(steps(tx, -1));

    let best = null;
    let bestLen = Infinity;
    for (const ty of heights) {
      for (const cx of srcs) {
        // Вылет от выходного порта — сквозь свою карточку можно, сквозь чужие нет.
        if (!hFree(obs, a.x, cx, a.y)) continue;
        // Магистраль не пересекает ни одной карточки, включая свою и карточку приёмника.
        if (!vFree(trackAll, cx, a.y, ty)) continue;
        for (const dx of dsts) {
          if (!hFree(obs, dx, b.x, b.y)) continue;
          if (!vFree(trackAll, dx, b.y, ty)) continue;
          if (!hFree(trackAll, cx, dx, ty)) continue;
          const len = Math.abs(cx - a.x) + Math.abs(ty - a.y) + Math.abs(dx - cx) + Math.abs(b.y - ty) + Math.abs(b.x - dx);
          if (len < bestLen) {
            bestLen = len;
            best = [start, [cx, a.y], [cx, ty], [dx, ty], [dx, b.y], end];
          }
        }
      }
    }

    if (best) {
      // 1. Магистраль: сначала прижимаем к высоте порта (убираем мелкий зигзаг у пина),
      //    потом разводим по высоте, если эта горизонталь уже занята другой линией.
      let ty = snapTrack(snapTrack(best[2][1], a.y), b.y);
      const dir = ty < (a.y + b.y) / 2 ? -1 : 1;
      const lane = takeLane('h' + Math.round(ty / ROUTE.lane));
      if (lane !== 0) {
        const shifted = ty + dir * lane;
        if (hFree(trackAll, best[2][0], best[3][0], shifted) &&
            vFree(trackAll, best[2][0], a.y, shifted) &&
            vFree(trackAll, best[3][0], b.y, shifted)) {
          ty = shifted;
        }
      }

      // 2. Вертикали разводим по горизонтали: рядом идущие провода получают зазор.
      const minSrc = a.x + ROUTE.stub * 0.5;
      const maxDst = b.x - ROUTE.stub * 0.5;
      const cx = separateVertical(best[2][0], a.y, ty,
        (v) => v >= minSrc && vFree(trackAll, v, a.y, ty));
      const dx = separateVertical(best[3][0], b.y, ty,
        (v) => v <= maxDst && vFree(trackAll, v, b.y, ty));
      return [start, [cx, a.y], [cx, ty], [dx, ty], [dx, b.y], end];
    }

    // совсем тесно — короткий зигзаг между портами
    const corridor = Math.min(Math.max((sx + tx) / 2, Math.min(sx, tx)), Math.max(sx, tx));
    return [start, [corridor, a.y], [corridor, b.y], end];
  }


  function resetLanes() {
    laneUse.clear();
    verticalUse.length = 0;
  }


  Object.assign(FBD, {
    portCenter, wireColor, ROUTE, laneUse, takeLane, blockRects, obstacles, hFree, vFree, orthPath, routePoints, resetLanes
  });
})(window.FBD = window.FBD || {});
