/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Связь с программой: сообщения WebView2, порты, сборка, Serial и запуск. */
(function (FBD) {
  'use strict';

  // Общие данные из предыдущих модулей.
  const portSel = FBD.el.portSel;
  const serialPortLabel = FBD.el.serialPortLabel;
  const serialBaud = FBD.el.serialBaud;
  const serialToggle = FBD.el.serialToggle;
  const serialAutoScrollButton = FBD.el.serialAutoScroll;
  const portLabel = FBD.el.portLabel;
  const serialLog = FBD.el.serialLog;
  const serialState = FBD.el.serialState;
  const ideaText = FBD.el.ideaText;
  const ideaStatus = FBD.el.ideaStatus;
  const ideaSend = FBD.el.ideaSend;
  const ideaSendAnon = FBD.el.ideaSendAnon;
  const ideaFeedStatus = FBD.el.ideaFeedStatus;
  const state = FBD.state;
  const studioPassport = FBD.studioPassport;
  const GRID = FBD.GRID;

  function post(message) {
    if (window.chrome && window.chrome.webview) {
      window.chrome.webview.postMessage(message);
    } else {
      FBD.setStatus('Нет связи с программой (WebView2 не найден)', true);
    }
  }

  // Окно Avalonia не видит, что фокус внутри WebView стоит в поле ввода.
  // Сообщаем только смену состояния: тогда F1–F4 и Ctrl+L/M не срабатывают
  // во время набора, даже если клавиша пришла нативному обработчику.
  let textTypingReported = false;
  let textBlurTimer = 0;
  function isTextEditingElement(el) {
    if (!el) return false;
    if (el.isContentEditable === true) return true;
    return el.tagName === 'INPUT' || el.tagName === 'TEXTAREA' || el.tagName === 'SELECT';
  }
  function reportTextInputFocus(force) {
    if (!(window.chrome && window.chrome.webview)) return;
    const editing = isTextEditingElement(document.activeElement);
    if (editing && textBlurTimer) {
      clearTimeout(textBlurTimer);
      textBlurTimer = 0;
    }
    if (!force && editing === textTypingReported) return;
    textTypingReported = editing;
    post({ type: 'ui:typing', typing: editing });
  }
  document.addEventListener('focusin', () => reportTextInputFocus(false), true);
  document.addEventListener('focusout', () => setTimeout(() => reportTextInputFocus(false), 0), true);
  window.addEventListener('focus', () => {
    if (textBlurTimer) clearTimeout(textBlurTimer);
    textBlurTimer = 0;
    reportTextInputFocus(true);
  });
  window.addEventListener('blur', () => {
    if (!(window.chrome && window.chrome.webview)) return;
    // Не гасим признак сразу: фокус может вернуться в то же поле через
    // несколько миллисекунд (например, программный ввод клавиши). Если
    // пользователь действительно ушёл в нативную кнопку — таймер сообщит false.
    if (textBlurTimer) clearTimeout(textBlurTimer);
    textBlurTimer = setTimeout(() => {
      textBlurTimer = 0;
      textTypingReported = false;
      post({ type: 'ui:typing', typing: false });
    }, 60);
  });

  // Учебный пример Атласа открывается для просмотра. Сохранение на месте и сборка
  // закрыты; Shift+Ctrl+S (или кнопка сохранения с плюсом) создаёт мою копию.
  function applyReadOnlyUi() {
    const readOnly = state.readOnly === true;
    const badge = document.getElementById('readOnlyBadge');
    if (badge) badge.classList.toggle('hidden', !readOnly);
    const save = document.getElementById('saveBtn');
    if (save) {
      save.disabled = readOnly;
      save.title = readOnly ? 'Системный пример только для чтения' : 'Сохранить (Ctrl+S)';
      save.setAttribute('aria-label', readOnly ? 'Сохранение недоступно: только чтение' : 'Сохранить, Ctrl+S');
    }
    const saveAs = document.getElementById('saveAsBtn');
    if (saveAs) {
      saveAs.title = readOnly ? 'Создать копию у меня (Ctrl+Shift+S)' : 'Сохранить как (Ctrl+Shift+S)';
      saveAs.setAttribute('aria-label', readOnly ? 'Создать копию у меня, Ctrl+Shift+S' : 'Сохранить как, Ctrl+Shift+S');
    }
    const build = document.getElementById('buildBtn');
    if (build) {
      build.disabled = readOnly;
      build.title = readOnly ? 'Сначала создайте свою копию примера' : '';
    }
    const panel = document.getElementById('panelBtn');
    if (panel) {
      panel.disabled = readOnly;
      panel.title = readOnly
        ? 'Сначала создайте свою копию примера для работы с панелью'
        : 'Открыть панель проекта в отдельной программе SiaPLC-HMI-Mini';
    }
  }

  // ── Связи панели и схемы ──────────────────────────────────────────────
  // Связь хранится в виджете панели (panel.json), поэтому схема спрашивает
  // панель: сколько виджетов ссылается на каждый веб-кубик и как их зовут.
  // Счётчик и имена живут на карточке блока до обновления связей без
  // перезагрузки проекта.
  let linksTimer = null;

  let linksSignature = '';

  function projectCaseId() {
    const path = String(state.currentProjectPath || '').replace(/\\/g, '/');
    // .../Projects/<caseId>/scheme.json — caseId это путь под Projects\:
    // у проектов пользователей он вложенный (SiaPlc-ElenaMe/Демо MAX7219 на обычных FBD), поэтому
    // одной папки перед файлом мало — иначе программа ищет проект не там.
    const marker = '/projects/';
    const at = path.toLowerCase().lastIndexOf(marker);
    if (at < 0) {
      const parts = path.split('/').filter(Boolean);
      return parts.length >= 2 ? parts[parts.length - 2] : '';
    }
    const parts = path.slice(at + marker.length).split('/').filter(Boolean);
    parts.pop(); // scheme.json
    return parts.join('/');
  }

  async function refreshPanelLinks() {
    if (!(window.chrome && window.chrome.webview)) return;
    // Страница схемы живёт на fbd.local, где /api/* отдан файлам: цифру просим
    // сообщением у программы. Пустой case программа заменит активным проектом.
    post({ type: 'panel-links', case: projectCaseId() });
  }

  function applyPanelLinks(json) {
    if (!json) return;
    let data;
    try {
      data = typeof json === 'string' ? JSON.parse(json) : json;
    } catch (_) {
      return;
    }
    if (!data || !data.ok) return;
    const counts = {};
    Object.entries(data.counts || {}).forEach(([key, value]) => {
      counts[key] = Number(value) || 0;
    });
    const names = {};
    const widgetsByKey = {};
    for (const widget of data.widgets || []) {
      const key = widget && widget.key ? String(widget.key).trim() : '';
      if (!key) continue;
      const name = String(widget.name || widget.type || '').trim();
      if (!name) continue;
      (names[key] = names[key] || []).push(name);
      // Для подсказки на карточке нужны не только подписи: одинаковые
      // «Яркость» у ползунка и показа различают id, тип и роль виджета.
      (widgetsByKey[key] = widgetsByKey[key] || []).push({
        id: String(widget.id || '').trim(),
        type: String(widget.type || '').trim(),
        name: name
      });
    }
    const signature = JSON.stringify({ counts, widgets: widgetsByKey });
    const wasReady = state.panelLinksReady === true;
    state.panelLinksReady = true;
    if (signature === linksSignature) {
      // Тот же ответ мог прийти уже после сброса при смене проекта.
      if (!wasReady && state.scheme) {
        FBD.renderBlocks();
        if (typeof FBD.refreshSpecification === 'function') FBD.refreshSpecification();
      }
      return;
    }
    linksSignature = signature;
    state.panelLinks = counts;
    state.panelLinkNames = names;
    state.panelLinkWidgets = widgetsByKey;
    if (state.scheme) FBD.renderBlocks();
    if (typeof FBD.refreshSpecification === 'function') FBD.refreshSpecification();
  }

  function startLinksRefresh() {
    if (linksTimer) return;
    linksTimer = window.setInterval(() => {
      if (document.hidden) return;
      if (state.drag || state.wireDrag || state.marquee) return;
      refreshPanelLinks();
    }, 6000);
  }


  /* Фотостудия: один блок на чистом фоне. Режим использует тот же
     FBD.renderBlocks(), поэтому картинка совпадает с редактором. */

  // ── Несохранённые изменения схемы ─────────────────────────────────────
  // Снимок последней сохранённой схемы. Сравниваем только содержимое схемы:
  // выделение, масштаб и панорама живут вне state.scheme, поэтому индикатор
  // на них не реагирует. Опрос раз в 400 мс ловит любые правки — от перетаскивания
  // блока до параметра в свойствах, — не требуя ставить вызовы в каждый мутатор.
  let savedSnapshot = '';

  let saveAttemptSnapshot = '';

  let buildAttemptSnapshot = '';

  let lastDirtyReport = null;

  // ── история действий (Undo / Redo) ─────────────────────────────────────
  // Снимки схемы раз в 400 мс: ловят перетаскивание, добавление, провода, свойства.
  let undoStack = [];
  let redoStack = [];
  let lastHistory = null;
  let suppressHistory = false;
  let lastHistoryReport = '';
  let historyTimer = 0;
  let historyBase = null;

  function reportHistory(force) {
    const canUndo = undoStack.length > 0;
    const canRedo = redoStack.length > 0;
    const sim = !!(FBD.state && FBD.state.sim);
    const signature = (canUndo ? '1' : '0') + (canRedo ? '1' : '0') + (sim ? '1' : '0');
    if (!force && signature === lastHistoryReport) return;
    lastHistoryReport = signature;
    post({ type: 'ui:history', canUndo, canRedo, sim });
  }

  function resetHistory() {
    if (historyTimer) { clearTimeout(historyTimer); historyTimer = 0; }
    historyBase = null;
    undoStack = [];
    redoStack = [];
    lastHistory = schemeSnapshot();
    reportHistory(true);
  }

  // Одна правка = один шаг: пока пользователь тянет/крутит, снимки не плодим,
  // а фиксируем базовый снимок после короткой паузы.
  function commitHistory() {
    if (historyTimer) { clearTimeout(historyTimer); historyTimer = 0; }
    if (historyBase !== null && historyBase !== lastHistory) {
      undoStack.push(historyBase);
      if (undoStack.length > 100) undoStack.shift();
      redoStack = [];
      reportHistory(true);
    }
    historyBase = null;
  }

  function applyHistory(snapshot) {
    suppressHistory = true;
    try {
      state.scheme = FBD.normalizeScheme(JSON.parse(snapshot));
      FBD.clearSelection();
      FBD.renderAll();
      if (typeof FBD.syncPagesUi === 'function') FBD.syncPagesUi();
      lastHistory = snapshot;
      reportDirty(true);
    } finally {
      suppressHistory = false;
      reportHistory(true);
    }
  }

  function undoStep() {
    if (!FBD.state || FBD.state.sim) {
      FBD.toast('в режиме симуляции правка и отмена заблокированы', 'err');
      return false;
    }
    commitHistory();
    if (!undoStack.length) return false;
    redoStack.push(schemeSnapshot());
    const previous = undoStack.pop();
    applyHistory(previous);
    FBD.setStatus('отменено действие');
    return true;
  }

  function redoStep() {
    if (!FBD.state || FBD.state.sim) {
      FBD.toast('в режиме симуляции правка и отмена заблокированы', 'err');
      return false;
    }
    commitHistory();
    if (!redoStack.length) return false;
    undoStack.push(schemeSnapshot());
    const next = redoStack.pop();
    applyHistory(next);
    FBD.setStatus('действие возвращено');
    return true;
  }

  function trackHistory() {
    if (!state.scheme || suppressHistory) return;
    const current = schemeSnapshot();
    if (lastHistory === null) {
      lastHistory = current;
      return;
    }
    if (current !== lastHistory) {
      if (historyBase === null) historyBase = lastHistory;
      lastHistory = current;
      if (historyTimer) clearTimeout(historyTimer);
      historyTimer = setTimeout(commitHistory, 700);
    }
  }

  function schemeSnapshot() {
    try {
      return JSON.stringify(state.scheme);
    } catch (error) {
      return '';
    }
  }

  function reportDirty(force) {
    const dirty = schemeSnapshot() !== savedSnapshot;
    if (!force && dirty === lastDirtyReport) return;
    lastDirtyReport = dirty;
    post({ type: 'ui:dirty', dirty: dirty });
  }

  /** Схема сохранена: снимок становится эталоном, индикатор гаснет. */
  function markSaved(snapshot) {
    savedSnapshot = snapshot || schemeSnapshot();
    reportDirty(true);
  }

  // Первый снимок — до прихода схемы проекта: иначе стартовая пустая схема выглядела бы «грязной».
  savedSnapshot = schemeSnapshot();

  setInterval(() => { trackHistory(); reportDirty(false); }, 400);

  // ── кнопки ─────────────────────────────────────────────────────────────
  function syncPortLabels() {
    if (portLabel) {
      portLabel.textContent = portSel.value ? 'Прошивка: ' + portSel.value : 'порт прошивки не выбран';
      portLabel.classList.toggle('empty', !portSel.value);
    }
  }


  portSel.addEventListener('change', syncPortLabels);

  let serialAutoScroll = true;
  try {
    const savedAutoScroll = localStorage.getItem('fbd-serial-autoscroll');
    if (savedAutoScroll === '0' || savedAutoScroll === '1') serialAutoScroll = savedAutoScroll === '1';
  } catch (_) { /* настройка прокрутки не критична */ }

  // Обычный наблюдатель i18n переводит последний изменённый узел; после
  // динамической смены подписи кнопки/состояния переводим всю шапку сразу.
  function translateSerialHeader() {
    const root = document.querySelector('.serial-head');
    if (root && window.SiaI18n && typeof window.SiaI18n.apply === 'function') {
      window.SiaI18n.apply(root);
    }
  }

  function updateSerialAutoScroll() {
    if (!serialAutoScrollButton) return;
    serialAutoScrollButton.textContent = serialAutoScroll ? 'Автопрокрутка: вкл' : 'Автопрокрутка: выкл';
    serialAutoScrollButton.setAttribute('aria-pressed', serialAutoScroll ? 'true' : 'false');
    translateSerialHeader();
  }

  updateSerialAutoScroll();

  if (serialAutoScrollButton) {
    serialAutoScrollButton.addEventListener('click', () => {
      serialAutoScroll = !serialAutoScroll;
      try { localStorage.setItem('fbd-serial-autoscroll', serialAutoScroll ? '1' : '0'); } catch (_) {}
      updateSerialAutoScroll();
    });
  }

  function maskSerialText(text) {
    let safe = String(text || '').replace(/\b(?:\d{1,3}\.){3}\d{1,3}\b/g, (ip) => {
      const parts = ip.split('.');
      if (parts.some((part) => Number(part) > 255)) return ip;
      return parts[0] + '.' + parts[1] + '.***.***';
    });
    safe = safe.replace(/\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b/g, '**:**:**:**:**:**');
    safe = safe.replace(/^(.*?\b(?:ssid|bssid|wifi(?:[ _-]*(?:name|ssid))?|network[ _-]*name|password|passwd|pwd|token|secret|api[_-]?key)\b["']?[ \t]*[:=][ \t]*).*$/gim,
      (line, prefix) => prefix + '***');
    return safe;
  }

  function appendSerial(text) {
    if (!text) return;
    serialLog.textContent += maskSerialText(text);
    if (serialLog.textContent.length > 200000) {
      serialLog.textContent = serialLog.textContent.slice(-150000);
    }
    if (serialAutoScroll) serialLog.scrollTop = serialLog.scrollHeight;
  }


  if (serialToggle) {
    serialToggle.addEventListener('click', () => {
      post({ type: 'serial-toggle' });
    });
  }

  if (serialBaud) {
    serialBaud.addEventListener('change', () => {
      const baud = Number(serialBaud.value);
      if (Number.isFinite(baud)) post({ type: 'serial-baud', baud: baud });
    });
  }

  document.getElementById('serialClear').addEventListener('click', () => {
    serialLog.textContent = '';
  });


  // Панель проекта живёт в отдельной программе SiaPLC-HMI-Mini: страница только просит
  // программу передать ей текущий проект. Своего редактора панели здесь больше нет.
  document.getElementById('panelBtn')?.addEventListener('click', () => {
    post({ type: 'panel-editor' });
  });

  // Кит настроек: окно открывает сама программа, страница только просит.
  document.getElementById('settingsBtn')?.addEventListener('click', () => {
    fetch('/api/settings', { method: 'POST' }).catch((error) => console.error('settings', error));
  });

  document.getElementById('openBtn').addEventListener('click', () => {
    post({ type: 'open-project' });
  });


  document.getElementById('saveAsBtn').addEventListener('click', () => {
    // Снимок именно того, что уходит на сохранение: «Сохранить как» могло сменить путь.
    saveAttemptSnapshot = schemeSnapshot();
    post({ type: 'save-as', scheme: state.scheme });
  });


  document.getElementById('fitBtn').addEventListener('click', FBD.fitToWindow);


  document.getElementById('saveBtn').addEventListener('click', () => {
    saveAttemptSnapshot = schemeSnapshot();
    post({ type: 'save', scheme: state.scheme });
    FBD.setStatus('сохраняю scheme.json…');
  });


  // Горячие клавиши, когда фокус внутри WebView. Нативная шапка обрабатывает
  // те же клавиши в MainWindow.OnWindowKeyDown; здесь — тот же результат.
  // Одиночные F1–F4 не перехватывают ввод: в поле они принадлежат полю.
  document.addEventListener('keydown', (event) => {
    const key = String(event.key || '').toLowerCase();
    const ctrl = event.ctrlKey || event.metaKey;
    const target = event.target;
    const typing = !!target && (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA' ||
      target.tagName === 'SELECT' || target.isContentEditable === true);
    if (event.isComposing) return;

    // Сохранение и выбор проекта доступны и во время набора текста.
    if (ctrl && key === 's') {
      event.preventDefault();
      document.getElementById(event.shiftKey ? 'saveAsBtn' : 'saveBtn').click();
      return;
    }
    if (ctrl && key === 'o') {
      event.preventDefault();
      document.getElementById('openBtn').click();
      return;
    }
    if (ctrl && !typing && (key === 'z' || key === 'y')) {
      event.preventDefault();
      if (key === 'y' || (key === 'z' && event.shiftKey)) {
        redoStep();
      } else {
        undoStep();
      }
      return;
    }
    // Ctrl+M, когда фокус в холсте: WebView не отдаёт клавишу окну, поэтому просим
    // программу переключить монитор — кнопка ▶ в панели команд и есть одно состояние.
    if (ctrl && !typing && key === 'm') {
      event.preventDefault();
      post({ type: 'monitor-hotkey' });
      return;
    }
    // Ctrl+L — нативная панель журнала: просим окно переключить тот же тумблер.
    if (ctrl && !typing && key === 'l') {
      event.preventDefault();
      post({ type: 'log-hotkey' });
      return;
    }

    // F1–F4 — только чистые функциональные клавиши. Ctrl/Alt/Shift+… не
    // перехватываем: Alt+F4 остаётся закрытием окна, как и в нативной шапке.
    if (ctrl || event.altKey || event.shiftKey || typing) return;
    if (event.key === 'F1') {
      event.preventDefault();
      post({ type: 'atlas-hotkey' });
      return;
    }
    if (event.key === 'F2' || event.key === 'F3') {
      event.preventDefault();
      togglePanelByHotkey(event.key === 'F2' ? 'left' : 'right');
      return;
    }
    if (event.key === 'F4') {
      event.preventDefault();
      document.getElementById('fitBtn').click();
    }
  });


  document.getElementById('buildBtn').addEventListener('click', () => {
    if (!state.scheme.blocks.length) {
      FBD.toast('Сначала добавьте хотя бы один блок', 'err');
      return;
    }
    // Перед сборкой проверяем наложения ещё раз: предупреждаем, но не блокируем —
    // сборку можно продолжать, карточки лишь подсвечены на холсте. null означает,
    // что размеры карточек ещё неизвестны: это не «наложений нет», поэтому просто
    // продолжаем сборку и не трогаем последнее известное предупреждение.
    const overlaps = FBD.updateOverlaps ? FBD.updateOverlaps() : [];
    if (overlaps && overlaps.length) {
      const list = overlaps.length <= 4 ? overlaps.join(', ') : overlaps.length + ' карточек';
      FBD.toast('Наложение блоков: ' + list + ' — сборка не остановлена', 'err');
    }
    localStorage.setItem('fbd-port', portSel.value || '');
    post({ type: 'build', scheme: state.scheme, port: portSel.value || '' });
    FBD.setStatus('сохраняю и собираю…');
  });


  /**
   * Подтверждение по центру холста. Родной confirm() в WebView2 встаёт у края окна,
   * а здесь важна плашка по центру: вопрос про очистку схемы читается сразу.
   * Возвращает Promise<boolean>: true — подтвердили.
   */
  function confirmCentered(text, okLabel) {
    return new Promise((resolve) => {
      const mask = document.createElement('div');
      mask.setAttribute('role', 'dialog');
      mask.setAttribute('aria-modal', 'true');
      mask.style.cssText = 'position:fixed;inset:0;z-index:9999;display:flex;align-items:center;justify-content:center;padding:24px;background:rgba(8,16,29,.55);';

      const card = document.createElement('div');
      card.style.cssText = 'box-sizing:border-box;width:100%;max-width:440px;padding:26px 28px;border-radius:18px;background:#fff;color:#14181f;text-align:center;box-shadow:0 24px 64px rgba(8,16,29,.35);font:16px/1.5 "Segoe UI",system-ui,sans-serif;';

      const title = document.createElement('p');
      title.textContent = text;
      title.style.cssText = 'margin:0 0 20px;font-size:20px;font-weight:700;line-height:1.35;';

      const row = document.createElement('div');
      row.style.cssText = 'display:flex;flex-wrap:wrap;gap:12px;justify-content:center;';

      const primary = document.createElement('button');
      primary.type = 'button';
      primary.textContent = okLabel || 'Да';
      primary.style.cssText = 'min-width:150px;height:44px;padding:0 18px;border:0;border-radius:12px;background:#0050fa;color:#fff;font:700 16px "Segoe UI",system-ui,sans-serif;cursor:pointer;';

      const cancel = document.createElement('button');
      cancel.type = 'button';
      cancel.textContent = 'Отмена';
      cancel.style.cssText = 'min-width:150px;height:44px;padding:0 18px;border:1.5px solid #0050fa;border-radius:12px;background:#fff;color:#0050fa;font:700 16px "Segoe UI",system-ui,sans-serif;cursor:pointer;';

      const onKey = (event) => {
        if (event.key === 'Escape') {
          event.preventDefault();
          close(false);
        } else if (event.key === 'Enter') {
          event.preventDefault();
          close(true);
        }
      };

      function close(value) {
        document.removeEventListener('keydown', onKey, true);
        mask.remove();
        resolve(value);
      }

      primary.addEventListener('click', () => close(true));
      cancel.addEventListener('click', () => close(false));
      mask.addEventListener('click', (event) => {
        if (event.target === mask) close(false);
      });

      row.append(primary, cancel);
      card.append(title, row);
      mask.append(card);
      document.body.append(mask);
      document.addEventListener('keydown', onKey, true);
      setTimeout(() => primary.focus(), 30);
    });
  }

  /**
   * Очистить схему: одно подтверждение и одно действие на оба входа —
   * кнопку на странице и команду из формы «Доп. настройки».
   */
  function clearScheme() {
    if (!state.scheme.blocks.length) return;
    confirmCentered('Очистить схему?', 'Очистить').then((confirmed) => {
      if (!confirmed) return;
      state.scheme.blocks = [];
      state.scheme.wires = [];
      FBD.clearSelection();
      FBD.renderAll();
      FBD.toast('Схема очищена');
    });
  }


  document.getElementById('clearBtn').addEventListener('click', clearScheme);


  // ── сообщения из программы ─────────────────────────────────────────────
  function handleMessage(raw) {
    let message;
    try {
      message = typeof raw === 'string' ? JSON.parse(raw) : raw;
    } catch (error) {
      FBD.toast('Некорректный ответ программы: ' + error.message, 'err');
      return;
    }

    if (!message || !message.type) return;
    switch (message.type) {
      case 'cmd:theme':
        if (message.id && typeof FBD.setCanvasTheme === 'function') {
          FBD.setCanvasTheme(message.id);
        }
        break;
      case 'cmd:port-type-mode':
        if (typeof FBD.setPortTypeMode === 'function') {
          FBD.setPortTypeMode(message.mode);
        }
        break;
      case 'cmd:wire-hit':
        if (typeof FBD.setWireHitTolerance === 'function') {
          FBD.setWireHitTolerance(message.tolerance);
        }
        break;
      case 'cmd:fit-extra-zoom':
        if (typeof FBD.setFitExtraZoomPercent === 'function') {
          FBD.setFitExtraZoomPercent(message.percent);
        }
        break;
      case 'cmd:pages-panel':
        if (typeof FBD.togglePagesPanel === 'function') FBD.togglePagesPanel();
        break;
      case 'cmd:specification':
        if (typeof FBD.openSpecification === 'function') FBD.openSpecification();
        break;
      case 'cmd:hotkeys':
        if (typeof FBD.toggleHotkeys === 'function') FBD.toggleHotkeys();
        break;
      case 'palette':
        state.palette = Array.isArray(message.blocks) ? message.blocks : [];
        if (!state.palette.some((item) => item.id === 'ui.note')) {
          state.palette.push({
            id: 'ui.note',
            name: 'Заметка',
            icon: '📝',
            group: 'Комментарии',
            note: true
          });
        }
        state.byId = new Map(state.palette.map((item) => [item.id, item]));
        FBD.renderPalette();
        if (state.scheme) FBD.renderAll();
        if (typeof FBD.refreshSpecification === 'function') FBD.refreshSpecification();
        FBD.setStatus('паспортов: ' + state.palette.length + ' · схема готова');
        if (studioPassport && !FBD.studioActive) FBD.enterStudio(studioPassport);
        break;
      case 'ports': {
        const ports = Array.isArray(message.ports) ? message.ports : [];
        const options = ports.map((port) => '<option value="' + FBD.html(port) + '">' + FBD.html(port) + '</option>').join('');
        portSel.innerHTML = '<option value="">не прошивать</option>' + options;
        const saved = localStorage.getItem('fbd-port') || '';
        if (ports.includes(saved)) portSel.value = saved;
        syncPortLabels();
        break;
      }
      case 'scheme':
        if (FBD.studioActive) break;
        if (message.scheme && typeof message.scheme === 'object') {
          state.scheme = FBD.normalizeScheme(message.scheme);
          // Старые счётчики от прошлого проекта не должны стать «нулями» нового.
          state.panelLinksReady = false;
          FBD.clearSelection();
          FBD.renderAll();
          if (typeof FBD.syncPagesUi === 'function') FBD.syncPagesUi();
          if (typeof FBD.refreshSpecification === 'function') FBD.refreshSpecification();
          FBD.setStatus('загружено блоков: ' + state.scheme.blocks.length);
          // Открыли проект: схема совпадает с файлом, индикатор гаснет.
          markSaved('');
          resetHistory();
          // После открытия проекта всегда вписываем схему в окно.
          FBD.autoFitAfterOpen();
          refreshPanelLinks();
          startLinksRefresh();
        }
        break;
      case 'panel-links':
        applyPanelLinks(message.json);
        break;
      case 'cmd:undo':
        undoStep();
        break;
      case 'cmd:redo':
        redoStep();
        break;
      case 'project-shots':
        if (typeof FBD.applyProjectShots === 'function') {
          FBD.applyProjectShots(message);
        }
        break;
      case 'projects': {
        try {
          state.projects = Array.isArray(message.projects) ? message.projects : [];
          state.atlasProjects = Array.isArray(message.atlasProjects) ? message.atlasProjects : [];
          state.projectUsers = Array.isArray(message.users) ? message.users : [];
          state.defaultProjectUser = String(message.defaultUser || '');
          const createdPath = String(message.createdPath || '');
          const editedPath = String(message.editedPath || '');
          if (createdPath) {
            // Новый проект уже открыт сообщением «project»: закрываем оба окна.
            FBD.closeProjectEditor?.();
            state.keepProjectsOpen = false;
            document.getElementById('projectsModal')?.classList.add('hidden');
            return;
          }
          state.keepProjectsOpen = true;
          FBD.resetProjectsTreeForOpen?.();
          if (editedPath) FBD.selectProjectPathInTree?.(editedPath);
          else if (message.selectedPath) FBD.selectProjectPathInTree?.(String(message.selectedPath));
          if (editedPath) FBD.closeProjectEditor?.();
          FBD.renderProjects();
          document.getElementById('projectsModal').classList.remove('hidden');
        } catch (error) {
          FBD.toast('Каталог проектов: ' + error.message, 'err');
        }
        break;
      }
      case 'close-projects':
        document.getElementById('projectsModal')?.classList.add('hidden');
        state.keepProjectsOpen = false;
        break;
      case 'project': {
        if (FBD.studioActive) break;
        state.currentProjectPath = message.path || '';
        state.readOnly = message.readOnly === true;
        applyReadOnlyUi();
        // Стартовый проект приходит сразу после «projects» — не закрываем диспетчер.
        // Переключение проекта из Студии (/api/open) закрывает его.
        if (state.keepProjectsOpen) {
          state.keepProjectsOpen = false;
        } else {
          document.getElementById('projectsModal')?.classList.add('hidden');
        }
        const projectFile = String(message.path || '');
        document.title = 'SiaPLC-FBD-Mini — мини-редактор FBD' + (projectFile ? ' — ' + projectFile : ' — новый проект');
        // В тонкой полосе сверху — полный путь scheme.json: там больше всего места.
        FBD.setStatus(state.readOnly
          ? 'Учебный пример Атласа · только чтение · Ctrl+Shift+S — создать копию у меня'
          : projectFile ? 'схема: ' + projectFile : 'проект: не открыт');
        FBD.autoFitAfterOpen();
        refreshPanelLinks();
        startLinksRefresh();
        break;
      }
      case 'idea-list-result':
        try {
          FBD.renderIdeaFeed(message.ok ? JSON.parse(message.json) : null);
          if (!message.ok) ideaFeedStatus.textContent = 'Сайт недоступен — лента не загрузилась.';
        } catch (error) {
          ideaFeedStatus.textContent = 'Не удалось разобрать ответ ленты.';
        }
        break;
      case 'idea-result':
        ideaSend.disabled = false;
        ideaSendAnon.disabled = false;
        if (message.ok) {
          ideaStatus.textContent = '';
          ideaText.value = '';
          FBD.closeIdeaModal();
          FBD.toast(message.message || 'Идея отправлена', 'ok');
          FBD.reloadIdeaFeed();
        } else {
          ideaStatus.textContent = message.message || 'Не удалось отправить';
          FBD.toast(message.message || 'Не удалось отправить', 'err');
        }
        break;
      case 'cmd:grid':
        if (message.size) {
          FBD.GRID.size = Number(message.size);
          FBD.saveGrid();
          FBD.applyGrid();
          FBD.renderAll();
        }
        break;
      case 'cmd:bg':
        if (typeof message.color === 'string') {
          FBD.BG.color = /^#[0-9a-f]{6}$/i.test(message.color) ? message.color.toLowerCase() : '';
          FBD.saveBg();
          FBD.applyBg();
          post({ type: 'ui:bg', color: FBD.BG.color });
        }
        break;
      case 'cmd:bg-ask':
        post({ type: 'ui:bg', color: FBD.BG.color });
        break;
      case 'cmd:snap':        FBD.GRID.snap = !!message.on;
        FBD.saveGrid();
        FBD.applyGrid();
        break;
      case 'cmd:grid-size':
        post({ type: 'ui:grid', size: FBD.GRID.size, snap: FBD.GRID.snap });
        break;
      case 'cmd:panels-state':
        post({
          type: 'ui:panels',
          left: !!FBD.panelState.left,
          right: !!FBD.panelState.right,
          serial: !!FBD.panelState.serial
        });
        break;
      case 'cmd:panel':
        if (message.state) {
          Object.assign(FBD.panelState, message.state);
          FBD.applyPanels(true);
        }
        break;
      case 'cmd:studio':
        FBD.openStudioGallery();
        break;
      case 'cmd:idea':
        FBD.openIdeaModal();
        break;
      case 'cmd:idea-close':
        FBD.closeIdeaModal();
        break;
      case 'cmd:build':
        // Сборка тоже сохраняет схему: запоминаем снимок, чтобы погасить индикатор,
        // только если за время сборки в схеме ничего не поменяли.
        buildAttemptSnapshot = schemeSnapshot();
        post({ type: 'build', scheme: state.scheme, port: message.port || '' });
        break;
      case 'cmd:clear':
        // Подтверждение — своя плашка по центру, а не родной confirm() у края окна.
        clearScheme();
        break;
      case 'cmd:save':
        saveAttemptSnapshot = schemeSnapshot();
        post({ type: 'save', scheme: state.scheme });
        break;
      case 'cmd:save-as':
        saveAttemptSnapshot = schemeSnapshot();
        post({ type: 'save-as', scheme: state.scheme });
        break;
      case 'cmd:fit':
        FBD.fitToWindow();
        break;
      case 'cmd:fit-after-layout':
        if (FBD.scheduleFit) FBD.scheduleFit(350);
        break;
      case 'cmd:monitor':
        // Живой монитор схемы: значения блоков с платы на проводах.
        if (FBD.monitor) FBD.monitor.set(!!message.on);
        break;
      case 'board-signals':
        // Ответ на board-poll: значения выходов блоков с платы.
        if (FBD.monitor) FBD.monitor.onState(message);
        break;
      case 'board-result':
        // Ответ на команду монитора (переключатель с холста).
        if (FBD.monitor) FBD.monitor.onResult(message);
        break;
      case 'saved':
        // Без всплывающей формы и без пути: короткая отметка справа в статус-баре.
        markSaved(saveAttemptSnapshot);
        saveAttemptSnapshot = '';
        FBD.setStatus('схема сохранена');
        FBD.flashFooter('Схема сохранена');
        break;
      case 'serial-state': {
        const open = !!message.open;
        const stateCode = String(message.state || (open ? 'monitor' : 'idle'));
        if (serialPortLabel) {
          const port = String(message.port || '').trim();
          serialPortLabel.textContent = port || 'порт не выбран';
          serialPortLabel.classList.toggle('empty', !port);
        }
        if (serialBaud && message.baud != null) {
          const baud = String(message.baud);
          if ([...serialBaud.options].some((option) => option.value === baud)) serialBaud.value = baud;
        }
        if (serialToggle) {
          serialToggle.textContent = open ? 'Закрыть монитор' : 'Открыть монитор';
          serialToggle.disabled = stateCode === 'flashing';
          serialToggle.setAttribute('aria-pressed', open ? 'true' : 'false');
        }
        if (serialState) {
          serialState.textContent = stateCode === 'flashing'
            ? 'Прошивка'
            : (stateCode === 'monitor' ? 'Монитор' : 'Свободен');
        }
        translateSerialHeader();
        break;
      }
      case 'serial-data':
        appendSerial(message.text || '');
        break;
      case 'build-start':
        // Ход сборки показывает полоса сообщений окна — всплывашку не дублируем.
        FBD.setStatus(message.message || 'сборка…');
        break;
      case 'build-progress':
        FBD.setStatus(message.message || 'сборка…');
        break;
      case 'build-result':
        FBD.setStatus(message.message || 'сборка', !message.ok);
        // Успешная сборка сохраняет схему — индикатор гаснет по снимку, снятому при запуске.
        if (message.ok) {
          markSaved(buildAttemptSnapshot);
          buildAttemptSnapshot = '';
        }
        break;
      case 'show':
        FBD.runShowActions(message.actions || message.action);
        break;
      case 'error':
        FBD.failProjectEditor?.(message.message || 'ошибка');
        FBD.setStatus(message.message || 'ошибка', true);
        FBD.toast(message.message || 'ошибка', 'err');
        break;
    }
  }


  /* ── режим показа: камера, подсветка, поток по проводам ─────────────────
     Управляется снаружи через POST /api/show — сценарий сам ведёт кадр:
     наезд на блок, затемнение, бегущий сигнал по линии и подпись снизу. */

  var showViewFrame = 0;


  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener('message', (event) => handleMessage(event.data));
  } else {
    FBD.setStatus('WebView2 недоступен — интерфейс без сохранения', true);
  }


  window.addEventListener('error', (event) => {
    const text = 'Ошибка редактора: ' + (event.message || 'неизвестно') +
      (event.filename ? ' (' + String(event.filename).split('/').pop() + ':' + event.lineno + ')' : '');
    if (window.console && console.error) console.error(text, event.error || '');
    FBD.toast(text, 'err');
  });


  window.addEventListener('unhandledrejection', (event) => {
    const reason = event.reason;
    const text = 'Ошибка редактора (promise): ' + ((reason && (reason.message || reason)) || 'неизвестно');
    if (window.console && console.error) console.error(text, reason || '');
    FBD.toast(text, 'err');
  });


  // Сворачивание боковых панелей и Serial-монитора. При каждом запуске всё
  // свёрнуто: сначала виден холст. Развернуть можно кнопками в шапке.
  const layoutEl = document.querySelector('.layout');

  const panelState = { left: true, right: true, serial: true };


  function applyPanels(fitAfterLayout = false) {
    layoutEl.classList.toggle('left-collapsed', !!panelState.left);
    layoutEl.classList.toggle('right-collapsed', !!panelState.right);
    document.body.classList.toggle('serial-collapsed', !!panelState.serial);
    const left = document.getElementById('toggleLeft');
    const right = document.getElementById('toggleRight');
    const serial = document.getElementById('toggleSerial');
    if (left) left.title = (panelState.left ? 'Показать блоки' : 'Свернуть блоки') + ' (F2)';
    if (right) right.title = (panelState.right ? 'Показать свойства' : 'Свернуть свойства') + ' (F3)';
    if (serial) serial.title = panelState.serial ? 'Показать Serial-монитор' : 'Свернуть Serial-монитор';
    try { localStorage.setItem('fbd-panels-v2', JSON.stringify(panelState)); } catch (_) {}
    if (fitAfterLayout && FBD.scheduleFit) FBD.scheduleFit(250);
  }


  function bindPanelButton(id, key) {
    const button = document.getElementById(id);
    if (!button) return;
    button.addEventListener('click', () => {
      panelState[key] = !panelState[key];
      applyPanels(true);
    });
  }

  // F2/F3 из WebView: переключаем ту же panelState, что у кнопок, пересчитываем
  // раскладку/вписывание и сразу отдаём состояние окну — его тумблеры синхронны.
  function togglePanelByHotkey(key) {
    if (key !== 'left' && key !== 'right') return;
    panelState[key] = !panelState[key];
    applyPanels(true);
    post({
      type: 'ui:panels',
      left: !!panelState.left,
      right: !!panelState.right,
      serial: !!panelState.serial
    });
  }


  bindPanelButton('toggleLeft', 'left');

  bindPanelButton('toggleRight', 'right');

  bindPanelButton('toggleSerial', 'serial');

  applyPanels();


  // Сетка: размер и привязка. Настройки живут в профиле WebView2.
  FBD.loadGrid();

  FBD.applyGrid();

  // Фон холста: его выбирает человек, поэтому помним выбор и красим сразу.
  FBD.loadBg();

  FBD.applyBg();

  const gridSizeEl = document.getElementById('gridSize');

  if (gridSizeEl) {
    gridSizeEl.addEventListener('change', () => {
      const size = Number(gridSizeEl.value);
      if (Number.isFinite(size) && size >= GRID.min && size <= GRID.max) {
        GRID.size = size;
      }
      FBD.saveGrid();
      FBD.applyGrid();
      FBD.renderAll();
      FBD.setStatus('сетка ' + GRID.size + ' px' + (GRID.snap ? ', привязка включена' : ', привязка выключена'));
    });
  }

  const snapBtnEl = document.getElementById('snapBtn');

  if (snapBtnEl) {
    snapBtnEl.addEventListener('click', () => {
      GRID.snap = !GRID.snap;
      FBD.saveGrid();
      FBD.applyGrid();
      FBD.setStatus(GRID.snap ? 'привязка к сетке включена (Shift — свободно)' : 'привязка к сетке выключена (Shift — по сетке)');
    });
  }


  post({ type: 'palette' });

  post({ type: 'ports' });

  post({ type: 'ready' });

  // Нативные кнопки «Проекты» и «Идеи» показывают открытое состояние.
  // Наблюдаем фактическую видимость окон: закрытие крестиком, Escape или
  // кликом по фону тоже сразу снимает подсветку кнопки в родной панели.
  const projectsOverlayEl = document.getElementById('projectsModal');
  const ideaOverlayEl = document.getElementById('ideaModal');
  function notifyOverlayState() {
    post({
      type: 'ui:overlays',
      projects: !!(projectsOverlayEl && !projectsOverlayEl.classList.contains('hidden')),
      ideas: !!(ideaOverlayEl && !ideaOverlayEl.classList.contains('hidden'))
    });
  }
  if (window.MutationObserver) {
    const overlayObserver = new MutationObserver(notifyOverlayState);
    if (projectsOverlayEl) overlayObserver.observe(projectsOverlayEl, { attributes: true, attributeFilter: ['class'] });
    if (ideaOverlayEl) overlayObserver.observe(ideaOverlayEl, { attributes: true, attributeFilter: ['class'] });
  }
  notifyOverlayState();

  window.addEventListener('focus', () => refreshPanelLinks());


  // Файловый режим (без WebView2): галерея паспортов и фотостудия.
  if (!(window.chrome && window.chrome.webview) && Array.isArray(window.FBD_PALETTE)) {
    handleMessage({ type: 'palette', blocks: window.FBD_PALETTE });
    handleMessage({ type: 'ports', ports: [] });
  }


  Object.assign(FBD, {
    post, syncPortLabels, appendSerial, handleMessage, layoutEl, panelState, applyPanels, bindPanelButton, gridSizeEl, snapBtnEl
  });
})(window.FBD = window.FBD || {});
