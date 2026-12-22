/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Тема — внешние JSON в web/themes/: LUMA-1, VECTRA-9, KIBER-7, QUBIT-11.
   Одна тема управляет всем: нативным окном (C# ThemeManager) и холстом.
   C# присылает {"type":"cmd:theme","id":"qubit-11"}; выбор запоминает сам.
   Палитра кладётся в CSS-переменные, поэтому весь интерфейс следует теме. */
(function (FBD) {
  'use strict';

  const DEFAULT = 'qubit-11';
  const IDS = ['luma-1', 'vectra-9', 'kiber-7', 'qubit-11'];
  const catalog = new Map();
  let current = '';
  let loading = null;

  function parseHex(value) {
    let hex = String(value || '').trim().replace('#', '');
    if (hex.length === 8) hex = hex.slice(0, 6);
    if (hex.length === 3) hex = hex[0] + hex[0] + hex[1] + hex[1] + hex[2] + hex[2];
    if (!/^[0-9a-f]{6}$/i.test(hex)) return null;
    return [
      parseInt(hex.slice(0, 2), 16),
      parseInt(hex.slice(2, 4), 16),
      parseInt(hex.slice(4, 6), 16)
    ];
  }

  function toHex(rgb) {
    return '#' + rgb.map((value) => Math.max(0, Math.min(255, Math.round(value)))
      .toString(16).padStart(2, '0')).join('');
  }

  function mix(a, b, amount) {
    const first = parseHex(a);
    const second = parseHex(b);
    if (!first || !second) return a || b || '';
    return toHex(first.map((value, index) => value + (second[index] - value) * amount));
  }

  function luminance(color) {
    const rgb = parseHex(color);
    if (!rgb) return 0.5;
    const channels = rgb.map((value) => {
      const v = value / 255;
      return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4);
    });
    return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2];
  }

  function contrast(a, b) {
    const la = luminance(a);
    const lb = luminance(b);
    return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05);
  }

  /** Токен предупреждения остаётся собой, но на светлой теме его не приходится щурить. */
  function readable(color, background) {
    if (!parseHex(color) || !parseHex(background)) return color;
    const lightBackground = luminance(background) > 0.4;
    let result = color;
    for (let step = 0; step < 16 && contrast(result, background) < 4.5; step += 1) {
      result = mix(result, lightBackground ? '#000000' : '#ffffff', 0.08);
    }
    return result;
  }

  function apply(theme) {
    const colors = theme.colors || {};
    const geometry = theme.geometry || {};
    const fonts = theme.fonts || {};
    const root = document.documentElement;
    // Геометрия — тоже часть темы: VECTRA-9 строго прямоугольная, LUMA-1/KIBER-7 мягкие.
    root.style.setProperty('--radius-card', (Number(geometry.card_radius) || 0) + 'px');
    root.style.setProperty('--radius-button', (Number(geometry.button_radius) || 0) + 'px');

    const bg = colors.bg || '#0b1627';
    const panel = colors.panel || bg;
    const panel2 = colors.panel_alt || panel;
    const line = colors.line || '#1c304b';
    const strongLine = colors.line_strong || line;
    const text = colors.text || '#e4eefb';
    const muted = colors.muted || '#90a8c7';
    const accent = colors.accent || '#2f7bff';
    const accentHover = colors.accent_hover || accent;
    const accentSoft = colors.accent_soft || panel2;
    const accentText = colors.accent_text || '#ffffff';
    const green = colors.green || '#34d399';
    const warn = colors.warn || '#f5b73d';
    const alarm = colors.alarm || '#ff6b6b';
    const blue = colors.blue || accent;
    const grid = luminance(bg) > 0.45 ? 'rgba(40, 70, 120, .20)' : 'rgba(79, 140, 255, .07)';

    // Полная палитра темы для всего холста (fbd-base.css, fbd-canvas.css, fbd-overlays.css).
    root.style.setProperty('--bg', bg);
    root.style.setProperty('--panel', panel);
    root.style.setProperty('--panel2', panel2);
    root.style.setProperty('--line', line);
    root.style.setProperty('--line-strong', strongLine);
    root.style.setProperty('--border-block', colors.border_block || strongLine);
    root.style.setProperty('--text', text);
    root.style.setProperty('--text-soft', mix(text, muted, 0.35));
    root.style.setProperty('--muted', muted);
    root.style.setProperty('--muted-soft', mix(muted, bg, 0.35));
    root.style.setProperty('--acc', accent);
    root.style.setProperty('--acc-hover', accentHover);
    root.style.setProperty('--acc-soft', accentSoft);
    root.style.setProperty('--acc-text', accentText);
    root.style.setProperty('--acc2', green);
    root.style.setProperty('--green', green);
    root.style.setProperty('--green-soft', colors.green_soft || mix(green, bg, 0.84));
    root.style.setProperty('--warn', warn);
    root.style.setProperty('--err', alarm);
    root.style.setProperty('--alarm', alarm);
    root.style.setProperty('--alarm-soft', colors.alarm_soft || mix(alarm, bg, 0.84));
    root.style.setProperty('--blue', blue);
    root.style.setProperty('--bool', blue);
    root.style.setProperty('--float', green);
    root.style.setProperty('--string', warn);
    root.style.setProperty('--int', accent);
    root.style.setProperty('--input-bg', colors.input_bg || bg);
    root.style.setProperty('--header', colors.header || panel);
    root.style.setProperty('--header-text', colors.header_text || text);
    root.style.setProperty('--primary', colors.primary_bg || accent);
    root.style.setProperty('--primary-fg', colors.primary_fg || '#ffffff');
    root.style.setProperty('--primary-border', colors.primary_border || accent);
    root.style.setProperty('--primary-hover', colors.primary_hover_bg || accentHover);
    root.style.setProperty('--theme-grid-line', grid);
    root.style.setProperty('--shadow', theme.hud ? 'none' : '0 10px 24px rgba(0, 0, 0, .28)');
    // Палитра блоков: карточки — отдельные поверхности с явной рамкой 1 px,
    // а не продолжение фона панели. Оттенок считается из цветов темы, поэтому
    // контраст сохраняется во всех четырёх темах (тёмных и светлых).
    const paletteCardBg = mix(panel2, text, 0.08);
    const paletteCardBorder = mix(strongLine, text, 0.18);
    root.style.setProperty('--palette-card-bg', paletteCardBg);
    root.style.setProperty('--palette-card-border', paletteCardBorder);
    root.style.setProperty('--palette-card-hover-bg', mix(paletteCardBg, accent, 0.14));
    root.style.setProperty('--font', fonts.ui || "'Segoe UI', system-ui, Arial, sans-serif");
    root.style.setProperty('--mono', fonts.monospace || "Consolas, 'Courier New', monospace");

    // Подсказка индикатора привязки — тоже из темы.
    const badgeBg = panel2;
    const zeroBg = mix(badgeBg, warn, 0.12);
    const zeroBorder = mix(badgeBg, warn, 0.42);
    root.setAttribute('data-canvas-theme', theme.id);
    root.style.setProperty('--link-badge-bg', badgeBg);
    root.style.setProperty('--link-badge-fg', muted);
    root.style.setProperty('--link-badge-border', strongLine);
    root.style.setProperty('--link-badge-zero-bg', zeroBg);
    root.style.setProperty('--link-badge-zero-border', zeroBorder);
    root.style.setProperty('--link-badge-zero-fg', readable(warn, zeroBg));
    root.style.setProperty('--link-tip-bg', colors.panel || badgeBg);
    root.style.setProperty('--link-tip-fg', text);
    root.style.setProperty('--link-tip-border', strongLine);
    root.style.setProperty('--link-tip-font', fonts.ui || "'Segoe UI', system-ui, Arial, sans-serif");
    root.style.setProperty('--link-tip-radius', theme.hud ? '0px' : (Number(geometry.card_radius) || 10) + 'px');
    root.style.setProperty('--link-tip-shadow', theme.hud
      ? 'none'
      : '0 10px 26px ' + (colors.card_shadow || 'rgba(0, 0, 0, .25)'));
  }

  function loadOne(id) {
    return fetch('themes/' + id + '.json', { cache: 'no-store' })
      .then((response) => response.ok ? response.json() : null)
      .catch(() => null);
  }

  function loadAll() {
    if (loading) return loading;
    loading = Promise.all(IDS.map(loadOne)).then((themes) => {
      themes.forEach((theme) => {
        if (theme && theme.id && IDS.indexOf(String(theme.id).toLowerCase()) >= 0) {
          catalog.set(String(theme.id).toLowerCase(), theme);
        }
      });
      return catalog;
    });
    return loading;
  }

  /** Выбрать тему холста по id. Выбор приходит от C# (cmd:theme) и запоминается. */
  async function setCanvasTheme(id) {
    await loadAll();
    let wanted = String(id || '').trim().toLowerCase();
    const theme = catalog.get(wanted) || catalog.get(DEFAULT);
    if (!theme) return false;
    current = theme.id;
    apply(theme);
    document.dispatchEvent(new CustomEvent('sia:canvas-theme', { detail: { id: current } }));
    return true;
  }

  FBD.canvasTheme = function () { return current; };
  FBD.canvasThemes = IDS.slice();
  FBD.setCanvasTheme = setCanvasTheme;

  // До прихода команды от C# — тема по умолчанию (QUBIT-11); после ready C# пришлёт выбранную.
  setCanvasTheme(DEFAULT);
})(window.FBD = window.FBD || {});
