/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Каталог проектов, идеи, фотостудия и режим показа. */
(function (FBD) {
  'use strict';

  // Общие данные из предыдущих модулей.
  const canvas = FBD.el.canvas;
  const canvasWrap = FBD.el.canvasWrap;
  const blocksEl = FBD.el.blocksEl;
  const wiresSvg = FBD.el.wiresSvg;
  const ideaModal = FBD.el.ideaModal;
  const ideaKind = FBD.el.ideaKind;
  const ideaCategory = FBD.el.ideaCategory;
  const ideaProject = FBD.el.ideaProject;
  const ideaAuthor = FBD.el.ideaAuthor;
  const ideaText = FBD.el.ideaText;
  const ideaStatus = FBD.el.ideaStatus;
  const ideaSend = FBD.el.ideaSend;
  const ideaSendAnon = FBD.el.ideaSendAnon;
  const ideaTabForm = FBD.el.ideaTabForm;
  const ideaTabFeed = FBD.el.ideaTabFeed;
  const ideaFormPane = FBD.el.ideaFormPane;
  const ideaFeedPane = FBD.el.ideaFeedPane;
  const ideaFeedFilters = FBD.el.ideaFeedFilters;
  const ideaFeedList = FBD.el.ideaFeedList;
  const ideaFeedStatus = FBD.el.ideaFeedStatus;
  const state = FBD.state;
  const studioClean = FBD.studioClean;

  function fitStudioBlock() {
    const block = document.querySelector('.studio-mode .fbd-block');
    if (!block) return;
    block.style.transform = 'translate(-50%, -50%) scale(1)';
    const rect = block.getBoundingClientRect();
    if (!rect.width || !rect.height) return;
    const scale = Math.max(1, Math.min(2.8,
      (window.innerWidth * 0.72) / rect.width,
      (window.innerHeight * 0.68) / rect.height));
    block.style.transform = 'translate(-50%, -50%) scale(' + scale.toFixed(3) + ')';
  }


  function enterStudio(passportId) {
    const passport = FBD.passportById(passportId);
    if (!passport) {
      FBD.toast('Блок не найден: ' + passportId, 'err');
      return;
    }
    FBD.studioActive = true;
    document.body.classList.add('studio-mode');
    if (studioClean) document.body.classList.add('studio-clean');
    const block = {
      id: 'preview',
      passport: passportId,
      // Фотостудия снимает полную текстовую карточку: на ней видны входы,
      // выходы, сводка и аппаратная привязка (pin/address/port).
      view: 'text',
      x: 0,
      y: 0,
      params: {}
    };
    if (passportId === 'ui.note') {
      Object.assign(block.params, {
        title: 'Пояснение',
        text: 'Так блок выглядит на чистом фоне.',
        width: 360,
        height: 150,
        textHidden: false,
        collapsed: false
      });
    }
    for (const { key, def } of FBD.paramDefs(block)) block.params[key] = FBD.defaultParam(def);
    state.scheme = { format: 'siaplc/fbd-mini/1', board: 'esp32-s3-devkitc-1', blocks: [block], wires: [] };
    state.selected = null;
    FBD.renderAll();
    const name = document.getElementById('studioName');
    if (name) name.textContent = passport.name || passportId;
    document.title = 'Фотостудия — ' + (passport.name || passportId);
    requestAnimationFrame(() => requestAnimationFrame(fitStudioBlock));
  }


  function openStudioGallery() {
    location.href = 'studio.html';
  }


  document.getElementById('studioBtn')?.addEventListener('click', openStudioGallery);

  document.getElementById('studioBack')?.addEventListener('click', () => { location.href = 'index.html'; });

  document.getElementById('studioClose')?.addEventListener('click', () => { location.href = 'index.html'; });

  document.addEventListener('keydown', (event) => {
    if (FBD.studioActive && event.key === 'Escape') location.href = 'index.html';
  });


  // ── диспетчер проектов: дерево, три превью, файлы, удаление ползунком ───
  let selectedProjectPath = '';
  const expandedProjectFolders = new Set();
  const atlasCollapsedGroups = new Set();
  let projectsSource = 'fbd';
  let projectEditorMode = 'create';
  let projectEditorPath = '';
  let projectEditorBusy = false;

  // Стандартные примеры Атласа приходят одним списком; в дереве диспетчера
  // раскладываем их по смысловым полкам (slug-префикс — устойчивая ось).
  const ATLAS_GROUP_BY_PREFIX = {
    and: 'Основы',
    blink: 'Основы',
    logic: 'Логика',
    meter: 'Измерения и приборы',
    drive: 'Приводы и механизмы',
    home: 'Дом и автоматизация',
    net: 'Сеть и CAN',
    can: 'Сеть и CAN'
  };

  function atlasGroupFor(project) {
    const slug = String(project.folder || project.name || project.title || '');
    const prefix = slug.split('-')[0].toLowerCase();
    return ATLAS_GROUP_BY_PREFIX[prefix] || 'Прочие';
  }

  function formatSize(bytes) {
    const value = Number(bytes) || 0;
    if (value < 1024) return value + ' Б';
    if (value < 1024 * 1024) return (value / 1024).toFixed(1).replace('.', ',') + ' КБ';
    return (value / (1024 * 1024)).toFixed(1).replace('.', ',') + ' МБ';
  }

  function updatedValue(project) {
    const match = String(project.updated || '').match(/(\d{2})\.(\d{2})\.(\d{4})\s+(\d{2}):(\d{2})/);
    if (!match) return 0;
    return new Date(+match[3], +match[2] - 1, +match[1], +match[4], +match[5]).getTime();
  }

  function shotNote(text) {
    return '<div class="ps-shot-note">' + FBD.html(text) + '</div>';
  }

  function fbdPreview(project) {
    const blocks = Array.isArray(project.preview) ? project.preview : [];
    if (!blocks.length) return shotNote('Схема пустая');
    let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
    blocks.forEach((block) => {
      const x = Number(block.x) || 0;
      const y = Number(block.y) || 0;
      minX = Math.min(minX, x);
      minY = Math.min(minY, y);
      maxX = Math.max(maxX, x + 210);
      maxY = Math.max(maxY, y + 72);
    });
    const width = Math.max(260, maxX - minX + 32);
    const height = Math.max(120, maxY - minY + 32);
    const wires = (Array.isArray(project.wireLinks) ? project.wireLinks : []).map((wire) =>
      '<line x1="' + wire.x1 + '" y1="' + wire.y1 + '" x2="' + wire.x2 + '" y2="' + wire.y2 +
      '" stroke="var(--blue)" stroke-width="2" stroke-opacity=".65"/>').join('');
    const boxes = blocks.map((block) => {
      const x = Number(block.x) || 0;
      const y = Number(block.y) || 0;
      const label = String(block.label || '').slice(0, 26);
      return '<rect x="' + x + '" y="' + y + '" width="210" height="72" rx="9" fill="var(--panel)" stroke="var(--line-strong)"/>' +
        '<text x="' + (x + 10) + '" y="' + (y + 24) + '" fill="var(--text)" font-size="13" font-family="Segoe UI,Arial">' + FBD.html(label) + '</text>' +
        '<circle cx="' + (x + 11) + '" cy="' + (y + 48) + '" r="4" fill="var(--blue)"/>';
    }).join('');
    return '<svg viewBox="' + (minX - 16) + ' ' + (minY - 16) + ' ' + width + ' ' + height +
      '" preserveAspectRatio="xMidYMid meet">' + wires + boxes + '</svg>';
  }

  function panelPreview(project, stand) {
    const widgets = project.panel && Array.isArray(project.panel.widgets) ? project.panel.widgets : [];
    if (!widgets.length) return shotNote('Панель не настроена — откройте HMI');
    let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
    widgets.forEach((widget) => {
      const x = Number(widget.x) || 0;
      const y = Number(widget.y) || 0;
      minX = Math.min(minX, x);
      minY = Math.min(minY, y);
      maxX = Math.max(maxX, x + (Number(widget.w) || 120));
      maxY = Math.max(maxY, y + (Number(widget.h) || 60));
    });
    const pad = 14;
    const top = stand ? 34 : 14;
    const bottom = stand ? 44 : 14;
    const width = Math.max(300, maxX - minX + pad * 2);
    const height = Math.max(160, maxY - minY + top + bottom);
    const frameX = minX - pad;
    const frameY = minY - top;
    const frameW = maxX - minX + pad * 2;
    const frameH = maxY - minY + top + bottom;
    const boxes = widgets.map((widget) => {
      const x = Number(widget.x) || 0;
      const y = Number(widget.y) || 0;
      const w = Number(widget.w) || 120;
      const h = Number(widget.h) || 60;
      const type = String(widget.type || '');
      let fill = 'var(--panel2)';
      if (type === 'web_header') fill = 'var(--panel2)';
      else if (type.indexOf('button') >= 0 || type.indexOf('selector') >= 0) fill = 'var(--acc-soft)';
      else if (type.indexOf('lamp') >= 0 || type.indexOf('indicator') >= 0) fill = 'var(--green-soft)';
      else if (type.indexOf('meter') >= 0 || type.indexOf('gauge') >= 0 || type.indexOf('pressure') >= 0 || type.indexOf('thermo') >= 0) fill = 'var(--panel2)';
      const label = String(widget.label || type).slice(0, 24);
      const key = widget.key ? String(widget.key).slice(0, 18) : '';
      return '<rect x="' + x + '" y="' + y + '" width="' + w + '" height="' + h + '" rx="8" fill="' + fill + '" stroke="var(--line-strong)"/>' +
        '<text x="' + (x + 8) + '" y="' + (y + 20) + '" fill="var(--text)" font-size="13" font-family="Segoe UI,Arial">' + FBD.html(label) + '</text>' +
        (key ? '<text x="' + (x + 8) + '" y="' + (y + h - 9) + '" fill="var(--muted)" font-size="11" font-family="Consolas,monospace">' + FBD.html(key) + '</text>' : '');
    }).join('');
    let overlay = '';
    if (stand) {
      const sensors = Array.isArray(project.sensors) ? project.sensors : [];
      const caption = sensors.length
        ? 'СТЕНД · виртуальные датчики: ' + sensors.slice(0, 3).join(', ')
        : 'СТЕНД · датчиков в проекте нет';
      overlay = '<rect x="' + frameX + '" y="' + frameY + '" width="' + frameW + '" height="' + frameH +
        '" rx="12" fill="none" stroke="var(--green)" stroke-width="2" stroke-dasharray="7 5" stroke-opacity=".8"/>' +
        '<text x="' + (frameX + 12) + '" y="' + (frameY + 22) + '" fill="var(--green)" font-size="12" font-family="Consolas,monospace">' + FBD.html(caption) + '</text>';
      if (project.hasSim === false) {
        overlay += '<text x="' + (frameX + 12) + '" y="' + (frameY + frameH - 14) +
          '" fill="var(--green)" font-size="11" font-family="Consolas,monospace">стенд не требуется — датчиков нет</text>';
      }
    }
    return '<svg viewBox="' + frameX + ' ' + frameY + ' ' + width + ' ' + height +
      '" preserveAspectRatio="xMidYMid meet">' +
      '<rect x="' + frameX + '" y="' + frameY + '" width="' + frameW + '" height="' + frameH + '" rx="12" fill="var(--bg)" stroke="var(--line-strong)"/>' +
      boxes + overlay + '</svg>';
  }

  // ── Снимки проекта: папки «Скриншот FBD» и «Скриншот HMI» ──────────────
  // В карточке видно реальный вид схемы и панели, а не только миниатюру.
  // Нет файла — остаётся миниатюра: интерфейс не ломается, подписи честные.
  let projectShotsState = { dir: '', fbd: null, hmi: null };

  function showProjectShot(boxId, countId, shot, fallback) {
    const box = document.getElementById(boxId);
    const count = document.getElementById(countId);
    if (!box) return;
    if (!shot) {
      box.classList.add('is-fallback');
      box.innerHTML = fallback();
      if (count) count.textContent = 'миниатюра · снимка нет';
      return;
    }
    box.classList.remove('is-fallback');
    box.innerHTML = '<div class="shot-wait">загружаю снимок…</div>';
    if (count) count.textContent = shot.updated ? 'снимок · ' + shot.updated : 'снимок';
  }

  /** Заполнить карточку картинкой из папки проекта (пришла из программы). */
  function fillShotCard(boxId, countId, shot, title) {
    const box = document.getElementById(boxId);
    const count = document.getElementById(countId);
    if (!box) return;
    if (!shot || !shot.dataUrl) {
      box.classList.add('is-fallback');
      box.innerHTML = '<div class="shot-none">' +
        (shot && shot.error ? FBD.html(shot.error) : 'снимок не задан') + '</div>';
      if (count) count.textContent = shot && shot.error ? 'снимок не прочитан' : 'миниатюра · снимка нет';
      return;
    }
    box.classList.remove('is-fallback');
    const caption = title + (shot.name ? ' · ' + shot.name : '');
    box.innerHTML = '<img class="shot-img" src="' + shot.dataUrl + '" alt="' + FBD.html(caption) + '">';
    const img = box.querySelector('img');
    if (img) {
      img.addEventListener('click', () => openShotZoom(shot.dataUrl, caption));
    }
    if (count) count.textContent = shot.updated ? 'снимок · ' + shot.updated : 'снимок';
  }

  /** Программа принесла снимки выбранного проекта. Чужой проект — пропускаем. */
  function applyProjectShots(message) {
    if (!message) return;
    const dir = String(message.dir || '');
    if (!dir || dir !== projectShotsState.dir) return;
    fillShotCard('pdPreviewShotFbd', 'pdShotFbdCount', message.fbd, 'Скриншот FBD');
    fillShotCard('pdPreviewShotHmi', 'pdShotHmiCount', message.hmi, 'Скриншот HMI');
  }

  /** Снимок во весь экран: рассмотреть детали проекта. */
  function openShotZoom(src, caption) {
    const modal = document.getElementById('shotZoom');
    const img = document.getElementById('shotZoomImage');
    const cap = document.getElementById('shotZoomCaption');
    if (!modal || !img || !src) return;
    img.src = src;
    img.alt = caption || 'Снимок проекта';
    if (cap) cap.textContent = caption || '';
    modal.classList.remove('hidden');
  }

  function closeShotZoom() {
    const modal = document.getElementById('shotZoom');
    if (!modal) return;
    modal.classList.add('hidden');
    const img = document.getElementById('shotZoomImage');
    if (img) img.removeAttribute('src');
  }

  function resetDeletePanel() {    const panel = document.getElementById('pdDelete');
    if (!panel) return;
    panel.classList.add('hidden');
    const slider = document.getElementById('pdDeleteSlider');
    const confirm = document.getElementById('pdDeleteConfirm');
    const value = document.getElementById('pdDeleteValue');
    if (slider) slider.value = '0';
    if (value) value.textContent = '0%';
    if (confirm) confirm.disabled = true;
  }

  function renderProjectDetail(project) {
    const empty = document.getElementById('projectDetailEmpty');
    const body = document.getElementById('projectDetail');
    const headerOpen = document.getElementById('pdOpenFbd');
    if (!project) {
      body.classList.add('hidden');
      empty.classList.remove('hidden');
      if (headerOpen) {
        headerOpen.classList.add('hidden');
        headerOpen.disabled = true;
      }
      return;
    }

    empty.classList.add('hidden');
    body.classList.remove('hidden');
    if (headerOpen) {
      headerOpen.classList.remove('hidden');
      headerOpen.disabled = false;
    }
    resetDeletePanel();
    const scroller = body.querySelector('.ps-detail-scroll');
    if (scroller) scroller.scrollTop = 0;

    const isCurrent = String(project.path || '').replace(/\\/g, '/').toLowerCase() ===
      String(state.currentProjectPath || '').replace(/\\/g, '/').toLowerCase();
    const isExample = project.systemExample === true || project.readOnly === true;
    document.getElementById('pdTitle').textContent = project.atlasExample === true
      ? (project.title || project.folder || project.name || 'Проект')
      : (project.folder || project.name || project.title || 'Проект');
    document.getElementById('pdPath').textContent = project.displayPath || project.path || '';
    document.getElementById('pdBadges').innerHTML =
      (isExample ? '<span class="pc-badge example">' + (project.atlasExample === true ? 'Стандартный пример Атласа · только чтение' : 'Учебный пример · только чтение') + '</span>' : '') +
      (isCurrent ? '<span class="pc-badge active">Открыт сейчас</span>' : '') +
      '<span class="pc-badge">' + FBD.html(project.board || 'контроллер не задан') + '</span>' +
      '<span class="pc-badge">' + FBD.html(project.statusLabel || 'Черновик') + '</span>' +
      (project.hasPanel ? '<span class="pc-badge">панель HMI</span>' : '');

    // У канона Атласа только просмотр и явная пользовательская копия.
    // Редактирование, удаление, упаковка и внешние редакторы остаются для копии.
    if (headerOpen) {
      const label = headerOpen.querySelector('.ps-open-label');
      if (label) label.textContent = isExample ? 'Открыть для просмотра' : 'Открыть в FBD';
      headerOpen.classList.toggle('is-readonly', isExample);
      headerOpen.title = isExample
        ? (project.atlasExample === true ? 'Открыть стандартный пример Атласа для просмотра в FBD' : 'Открыть учебный пример для просмотра в FBD')
        : 'Открыть выбранный проект в FBD';
    }
    const detailActions = document.querySelector('#projectDetail .ps-actions');
    if (detailActions) {
      const copyButton = detailActions.querySelector('[data-action="copy-example"]');
      if (copyButton) copyButton.classList.toggle('hidden', !isExample);
      ['open-hmi', 'open-aistudio', 'duplicate', 'zip', 'delete'].forEach((action) => {
        const button = detailActions.querySelector('[data-action="' + action + '"]');
        if (button) button.classList.toggle('hidden', isExample);
      });
    }
    const editButton = document.getElementById('pdEdit');
    if (editButton) editButton.classList.toggle('hidden', isExample);

    document.getElementById('pdFbdCount').textContent = Number(project.blocks || 0) + ' блоков · ' +
      Number(project.wires || 0) + ' связей';
    document.getElementById('pdPreviewFbd').innerHTML = fbdPreview(project);

    const panel = project.panel;
    const shotFbd = project.shotFbd || null;
    const shotHmi = project.shotHmi || null;
    projectShotsState = { dir: String(project.dir || ''), fbd: shotFbd, hmi: shotHmi };
    showProjectShot('pdPreviewShotFbd', 'pdShotFbdCount', shotFbd, () => fbdPreview(project));
    showProjectShot('pdPreviewShotHmi', 'pdShotHmiCount', shotHmi, () => panelPreview(project, false));
    if (shotFbd || shotHmi) {
      FBD.post({ type: 'project-shots', dir: project.dir || '' });
    }

    const files = Array.isArray(project.files) ? project.files : [];
    const folders = Array.isArray(project.folders) ? project.folders : [];
    let fileHtml = files.map((file) =>
      '<div class="pd-file-row"><span class="pd-file-name">' + FBD.html(file.name) + '</span>' +
      '<span class="pd-file-kind">' + FBD.html(file.kind || 'файл') + '</span>' +
      '<span class="pd-file-size">' + formatSize(file.size) + '</span></div>').join('');
    fileHtml += folders.map((folder) =>
      '<div class="pd-folder-row"><span>📁 ' + FBD.html(folder.name) + '</span>' +
      '<span>' + Number(folder.files || 0) + ' файлов · ' + formatSize(folder.size) + '</span></div>').join('');
    document.getElementById('pdFiles').innerHTML = fileHtml || shotNote('Файлов нет');

    const summary = [
      [isExample ? 'Источник' : 'Пользователь', project.atlasExample === true ? 'Стандартные примеры Атласа' : (isExample ? 'Учебные примеры Атласа' : (project.user || 'без папки'))],
      ['Плата проекта', project.board || 'не задана'],
      ['Цель сборки', project.target || 'не найдена'],
      ['Блоков схемы', String(Number(project.blocks || 0))],
      ['Связей', String(Number(project.wires || 0))],
      ['Программ', String(Number(project.programs || 0))],
      ['Виджетов панели', panel ? String(Number(panel.widgetsTotal || 0)) : '0'],
      ['Файлов', String(Number(project.filesCount || 0))],
      ['Объём папки', formatSize(project.sizeTotal)],
      ['Изменён', project.updated || '—']
    ];
    document.getElementById('pdSummary').innerHTML = summary.map((row) =>
      '<div class="pd-summary-row"><span>' + FBD.html(row[0]) + '</span><span>' + FBD.html(row[1]) + '</span></div>').join('');
  }

  // ── маленькое окно «Новый проект» / «Редактировать проект» ─────────────
  function projectFolderPart(value) {
    const trimmed = String(value || '').trim();
    if (!trimmed) return '…';
    return trimmed.replace(/[<>:"/\\|?*\u0000-\u001f]/g, '_').replace(/[. ]+$/g, '') || '…';
  }

  function updateProjectEditorPreview() {
    const user = projectFolderPart(document.getElementById('pmUser').value);
    const folder = projectFolderPart(document.getElementById('pmFolder').value);
    document.getElementById('pmPathPreview').textContent = 'Projects\\' + user + '\\' + folder;
  }

  function setProjectEditorStatus(message, ok) {
    const status = document.getElementById('pmStatus');
    if (!status) return;
    status.textContent = message || '';
    status.classList.toggle('ok', ok === true);
  }

  function closeProjectEditor() {
    const modal = document.getElementById('projectMetaModal');
    if (!modal) return;
    modal.classList.add('hidden');
    projectEditorBusy = false;
    const submit = document.getElementById('pmSubmit');
    if (submit) submit.disabled = false;
    setProjectEditorStatus('', false);
  }

  function openProjectEditor(mode, project) {
    const modal = document.getElementById('projectMetaModal');
    if (!modal) return;
    projectEditorMode = mode === 'edit' ? 'edit' : 'create';
    projectEditorPath = projectEditorMode === 'edit' && project ? String(project.path || '') : '';
    projectEditorBusy = false;
    const userInput = document.getElementById('pmUser');
    const folderInput = document.getElementById('pmFolder');
    const descriptionInput = document.getElementById('pmDescription');
    const user = projectEditorMode === 'edit'
      ? String(project && project.user || '')
      : String(project && project.user || state.defaultProjectUser || '');
    const folder = projectEditorMode === 'edit'
      ? String(project && (project.folder || project.name) || '')
      : '';
    const description = projectEditorMode === 'edit'
      ? String(project && project.settingsDescription || '')
      : '';
    userInput.value = user;
    folderInput.value = folder;
    descriptionInput.value = description;

    const users = new Set();
    (Array.isArray(state.projectUsers) ? state.projectUsers : []).forEach((name) => users.add(String(name)));
    (Array.isArray(state.projects) ? state.projects : []).forEach((item) => {
      if (item && item.user) users.add(String(item.user));
    });
    if (user) users.add(user);
    if (state.defaultProjectUser) users.add(String(state.defaultProjectUser));
    document.getElementById('pmUsers').innerHTML = [...users]
      .filter(Boolean)
      .sort((left, right) => left.localeCompare(right, 'ru'))
      .map((name) => '<option value="' + FBD.html(name) + '"></option>')
      .join('');

    document.getElementById('pmTitle').textContent = projectEditorMode === 'edit'
      ? 'Редактировать проект'
      : 'Новый проект';
    document.getElementById('pmSubtitle').textContent = projectEditorMode === 'edit'
      ? 'Папка, пользователь и описание проекта'
      : 'Папка проекта в Projects';
    document.getElementById('pmHint').textContent = projectEditorMode === 'edit'
      ? 'Описание хранится в settings.json. Смена папки пользователя или названия папки перенесёт проект со всеми файлами.'
      : 'Папка пользователя — верхняя в Projects, папка проекта — вложенная. Описание сохранится в settings.json.';
    const submit = document.getElementById('pmSubmit');
    submit.textContent = projectEditorMode === 'edit' ? 'Сохранить' : 'Создать проект';
    submit.disabled = false;
    setProjectEditorStatus('', false);
    updateProjectEditorPreview();
    modal.classList.remove('hidden');
    setTimeout(() => {
      folderInput.focus();
      if (projectEditorMode === 'edit') folderInput.select();
    }, 30);
  }

  function failProjectEditor(message) {
    if (!projectEditorBusy) return;
    projectEditorBusy = false;
    const submit = document.getElementById('pmSubmit');
    if (submit) submit.disabled = false;
    setProjectEditorStatus(message || 'Не удалось сохранить проект.', false);
  }

  function submitProjectEditor() {
    if (projectEditorBusy) return;
    const user = document.getElementById('pmUser').value.trim();
    const folder = document.getElementById('pmFolder').value.trim();
    const description = document.getElementById('pmDescription').value.trim();
    if (!user) {
      setProjectEditorStatus('Укажите имя папки пользователя.', false);
      document.getElementById('pmUser').focus();
      return;
    }
    if (!folder) {
      setProjectEditorStatus('Укажите название папки проекта.', false);
      document.getElementById('pmFolder').focus();
      return;
    }
    const invalid = /[<>:"/\\|?*\u0000-\u001f]/;
    if (invalid.test(user) || invalid.test(folder) || /[. ]$/.test(user) || /[. ]$/.test(folder)) {
      setProjectEditorStatus('Название папки не должно содержать символы < > : " / \\ | ? * и заканчиваться точкой или пробелом.', false);
      return;
    }
    projectEditorBusy = true;
    const submit = document.getElementById('pmSubmit');
    submit.disabled = true;
    setProjectEditorStatus('Сохраняю…', false);
    if (projectEditorMode === 'edit') {
      FBD.post({
        type: 'edit-project',
        path: projectEditorPath,
        name: folder,
        user,
        description
      });
    } else {
      FBD.post({ type: 'new-project', name: folder, user, description });
    }
  }

  function selectProjectPathInTree(path) {
    selectedProjectPath = String(path || '');
    const project = (Array.isArray(state.projects) ? state.projects : [])
      .find((item) => item.path === selectedProjectPath);
    if (!project) return;
    const parts = String(project.relPath || project.name || '').replace(/\\/g, '/')
      .split('/').filter(Boolean);
    let prefix = '';
    for (let i = 0; i < parts.length - 1; i += 1) {
      prefix = prefix ? prefix + '/' + parts[i] : parts[i];
      expandedProjectFolders.add(prefix);
    }
  }

  /// Каждый новый вход в диспетчер начинается со свёрнутого дерева.
  function resetProjectsTreeForOpen() {
    expandedProjectFolders.clear();
    atlasCollapsedGroups.clear();
    projectsSource = 'fbd';
    selectedProjectPath = String(state.currentProjectPath || '');
    if (selectedProjectPath) selectProjectPathInTree(selectedProjectPath);
    const search = document.getElementById('projectsSearch');
    if (search) search.value = '';
  }

  function renderProjects() {
    const atlasProjects = Array.isArray(state.atlasProjects) ? state.atlasProjects : [];
    const projects = projectsSource === 'atlas'
      ? atlasProjects
      : (Array.isArray(state.projects) ? state.projects : []);
    const sourceSwitch = document.getElementById('psSourceSwitch');
    if (sourceSwitch) {
      sourceSwitch.setAttribute('data-source', projectsSource);
      sourceSwitch.querySelectorAll('.ps-source-btn').forEach((button) => {
        const active = button.getAttribute('data-source') === projectsSource;
        button.classList.toggle('is-active', active);
        button.setAttribute('aria-selected', active ? 'true' : 'false');
      });
    }
    const atlasCount = document.getElementById('psAtlasCount');
    if (atlasCount) atlasCount.textContent = String(atlasProjects.length);
    const search = (document.getElementById('projectsSearch').value || '').trim().toLowerCase();
    document.getElementById('projectsSearch').placeholder = projectsSource === 'atlas'
      ? 'Поиск по Стандартам Атласа…'
      : 'Поиск: название, описание, компонент…';
    const board = document.getElementById('projectsBoard').value || '';
    const status = document.getElementById('projectsStatus').value || '';
    const sort = document.getElementById('projectsSort').value || 'updated';
    const boards = [...new Set(projects.map((p) => p.board).filter(Boolean))].sort();
    const boardSelect = document.getElementById('projectsBoard');
    const selectedBoard = boardSelect.value;
    boardSelect.innerHTML = '<option value="">Все контроллеры</option>' +
      boards.map((b) => '<option value="' + FBD.html(b) + '">' + FBD.html(b) + '</option>').join('');
    if (boards.includes(selectedBoard)) boardSelect.value = selectedBoard;

    const current = String(state.currentProjectPath || '').replace(/\\/g, '/').toLowerCase();
    const filtered = projects.filter((p) => {
      const haystack = [p.folder, p.name, p.title, p.description, ...(p.components || [])].join(' ').toLowerCase();
      if (search && !haystack.includes(search)) return false;
      if (board && p.board !== board) return false;
      if (status && p.status !== status) return false;
      return true;
    });

    filtered.sort((left, right) => {
      if (sort === 'name') {
        const label = (project) => String(projectsSource === 'atlas'
          ? (project.title || project.folder || project.name || '')
          : (project.folder || project.name || project.title || ''));
        return label(left).localeCompare(label(right), 'ru');
      }
      if (sort === 'blocks') return Number(right.blocks || 0) - Number(left.blocks || 0);
      return updatedValue(right) - updatedValue(left);
    });

    document.getElementById('projectsCount').textContent = '· ' + filtered.length + ' из ' + projects.length;
    document.getElementById('psTreeCount').textContent = String(filtered.length);
    const users = new Set(projects.map((project) => String(project.user || '')).filter(Boolean));
    const exampleCount = projects.filter((project) => project.systemExample === true).length;
    const ownCount = projects.length - exampleCount;
    document.getElementById('projectsStatusText').textContent = projectsSource === 'atlas'
      ? (projects.length
          ? 'Стандартные примеры Атласа: ' + projects.length
          : 'Стандартные примеры Атласа не найдены — проверьте папку SiaPLC-Atlas.')
      : (projects.length
          ? 'Пользователей: ' + users.size + ' · проектов: ' + ownCount
            + (exampleCount ? ' · учебных примеров: ' + exampleCount : '')
          : 'В папке Projects пока нет проектов.');
    document.getElementById('projectsEmpty').classList.toggle('hidden', filtered.length !== 0);

    // Дерево папок: уровни вложенности видны, проекты — листья.
    const root = { name: '', children: new Map(), projects: [] };
    filtered.forEach((project) => {
      const parts = String(project.relPath || project.name || '').split(/[\\/]/).filter(Boolean);
      const folders = projectsSource === 'atlas'
        ? [atlasGroupFor(project)]
        : (project.systemExample === true ? ['Учебные примеры Атласа'] : parts.slice(0, -1));
      let node = root;
      folders.forEach((part) => {
        if (!node.children.has(part)) node.children.set(part, { name: part, children: new Map(), projects: [] });
        node = node.children.get(part);
      });
      node.projects.push(project);
    });

    const countIn = (node) => node.projects.length +
      [...node.children.values()].reduce((sum, child) => sum + countIn(child), 0);

    const projectButton = (project, depth) => {
      const active = project.path === selectedProjectPath ? ' active' : '';
      const open = current && String(project.path).replace(/\\/g, '/').toLowerCase() === current;
      return '<button class="ps-tree-item' + active + '" type="button" style="--depth:' + depth + '" data-path="' + FBD.html(project.path) + '">' +
        '<span class="ps-tree-icon">' + (project.hasPanel ? '▦' : '▤') + '</span>' +
        '<span class="ps-tree-name"><b>' + FBD.html(projectsSource === 'atlas' ? (project.title || project.folder || project.name) : (project.folder || project.name || project.title)) + '</b>' +
        '<span>' + FBD.html(project.systemExample === true
          ? (project.atlasExample === true ? 'Стандарты Атласа · только чтение' : 'Атлас · только чтение')
          : project.user ? project.user + ' · ' + project.folder : (project.folderPath || project.name)) +
        (project.hasPanel ? ' · панель' : '') + '</span></span>' +
        '<span class="ps-tree-meta">' + (open ? '● ' : '') + FBD.html(project.updated || '') + '</span></button>';
    };

    const searching = search.length > 0;
    const renderNode = (node, depth, prefix) => {
      let html = '';
      [...node.children.keys()].sort((a, b) => a.localeCompare(b, 'ru')).forEach((name) => {
        const child = node.children.get(name);
        const key = prefix ? prefix + '/' + name : name;
        // Поиск временно раскрывает ветки с найденными проектами. В Атласе
        // полки по умолчанию раскрыты — это библиотека, её удобно листать сразу.
        const open = searching || (projectsSource === 'atlas'
          ? !atlasCollapsedGroups.has(key)
          : expandedProjectFolders.has(key));
        html += '<button class="ps-folder" type="button" data-folder-key="' + FBD.html(key) + '" aria-expanded="' +
          (open ? 'true' : 'false') + '" style="--depth:' + depth + '">' +
          '<span class="ps-folder-icon" aria-hidden="true">▸</span>' +
          '<span class="ps-folder-name">' + FBD.html(name) + '</span>' +
          '<span class="ps-folder-count">' + countIn(child) + '</span></button>';
        if (open) html += renderNode(child, depth + 1, key);
      });
      node.projects.forEach((project) => { html += projectButton(project, depth); });
      return html;
    };

    const tree = renderNode(root, 0, '');
    document.getElementById('projectsList').innerHTML = tree;

    // Выбор: прежний, иначе открытый проект, иначе первый в списке.
    let selected = filtered.find((p) => p.path === selectedProjectPath);
    if (!selected) {
      selected = filtered.find((p) => String(p.path).replace(/\\/g, '/').toLowerCase() === current);
    }
    if (!selected) {
      if (projectsSource === 'atlas') {
        // В Атласе группы идут по алфавиту, а элементы — по выбранной сортировке.
        // Первый видимый в дереве пример и должен открыться в карточке справа.
        const firstInTree = (node) => {
          const names = [...node.children.keys()].sort((a, b) => a.localeCompare(b, 'ru'));
          for (const name of names) {
            const found = firstInTree(node.children.get(name));
            if (found) return found;
          }
          return node.projects[0] || null;
        };
        selected = firstInTree(root) || filtered[0];
      } else {
        selected = filtered[0];
      }
    }
    selectedProjectPath = selected ? selected.path : '';
    renderProjectDetail(selected || null);
  }


  document.getElementById('projectsSearch').addEventListener('input', renderProjects);

  document.getElementById('projectsBoard').addEventListener('change', renderProjects);

  document.getElementById('projectsStatus').addEventListener('change', renderProjects);

  document.getElementById('projectsSort').addEventListener('change', renderProjects);

  document.getElementById('projectsReset').addEventListener('click', () => {
    document.getElementById('projectsSearch').value = '';
    document.getElementById('projectsBoard').value = '';
    document.getElementById('projectsStatus').value = '';
    document.getElementById('projectsSort').value = projectsSource === 'atlas' ? 'name' : 'updated';
    renderProjects();
  });

  document.getElementById('projectsList').addEventListener('click', (event) => {
    const folder = event.target.closest('button.ps-folder');
    if (folder) {
      // Пока идёт поиск, ветки с результатами раскрыты; ручное сворачивание — после очистки поиска.
      if ((document.getElementById('projectsSearch').value || '').trim()) return;
      const key = folder.getAttribute('data-folder-key') || '';
      if (!key) return;
      if (projectsSource === 'atlas') {
        if (atlasCollapsedGroups.has(key)) atlasCollapsedGroups.delete(key);
        else atlasCollapsedGroups.add(key);
      } else if (expandedProjectFolders.has(key)) {
        expandedProjectFolders.delete(key);
      } else {
        expandedProjectFolders.add(key);
      }
      renderProjects();
      return;
    }
    const item = event.target.closest('button.ps-tree-item');
    if (!item) return;
    selectedProjectPath = item.getAttribute('data-path') || '';
    renderProjects();
  });

  document.getElementById('projectsList').addEventListener('dblclick', (event) => {
    const item = event.target.closest('button.ps-tree-item');
    if (!item) return;
    const path = item.getAttribute('data-path');
    document.getElementById('projectsModal').classList.add('hidden');
    FBD.post({ type: 'open-path', path });
  });

  document.getElementById('psSourceSwitch').addEventListener('click', (event) => {
    const button = event.target.closest('.ps-source-btn');
    if (!button) return;
    const nextSource = button.getAttribute('data-source');
    if (!nextSource || nextSource === projectsSource) return;
    projectsSource = nextSource;
    selectedProjectPath = '';
    document.getElementById('projectsSearch').value = '';
    document.getElementById('projectsBoard').value = '';
    document.getElementById('projectsStatus').value = '';
    document.getElementById('projectsSort').value = nextSource === 'atlas' ? 'name' : 'updated';
    renderProjects();
  });

  document.getElementById('projectsModal').addEventListener('click', (event) => {
    const button = event.target.closest('button[data-action]');
    if (!button || !selectedProjectPath) return;
    const action = button.getAttribute('data-action');
    if (action === 'copy-example') {
      const copyRequest = { type: 'copy-example', path: selectedProjectPath };
      const currentPath = String(state.currentProjectPath || '').replace(/\\/g, '/').toLowerCase();
      const selectedPath = String(selectedProjectPath).replace(/\\/g, '/').toLowerCase();
      if (currentPath && selectedPath === currentPath && state.readOnly === true && state.scheme) {
        copyRequest.scheme = state.scheme;
      }
      document.getElementById('projectsModal').classList.add('hidden');
      FBD.post(copyRequest);
    } else if (action === 'edit') {
      const project = (Array.isArray(state.projects) ? state.projects : [])
        .find((item) => item.path === selectedProjectPath);
      if (project && project.systemExample !== true && project.readOnly !== true) {
        openProjectEditor('edit', project);
      }
    } else if (action === 'open') {
      document.getElementById('projectsModal').classList.add('hidden');
      FBD.post({ type: 'open-path', path: selectedProjectPath });
    } else if (action === 'open-hmi') {
      document.getElementById('projectsModal').classList.add('hidden');
      FBD.post({ type: 'open-hmi', path: selectedProjectPath });
    } else if (action === 'open-aistudio') {
      FBD.post({ type: 'open-aistudio', path: selectedProjectPath });
    } else if (action === 'duplicate') {
      FBD.post({ type: 'duplicate-project', path: selectedProjectPath });
    } else if (action === 'zip') {
      FBD.post({ type: 'project-zip', path: selectedProjectPath });
    } else if (action === 'delete') {
      const panel = document.getElementById('pdDelete');
      if (panel.classList.contains('hidden')) {
        // Открываем подтверждение: ползунок с нуля, кнопка удаления заблокирована.
        panel.classList.remove('hidden');
        const slider = document.getElementById('pdDeleteSlider');
        slider.value = '0';
        document.getElementById('pdDeleteValue').textContent = '0%';
        document.getElementById('pdDeleteConfirm').disabled = true;
        panel.scrollIntoView({ block: 'nearest' });
        slider.focus();
      } else {
        resetDeletePanel();
      }
    }
  });

  document.getElementById('pdDeleteSlider').addEventListener('input', (event) => {
    const value = Number(event.target.value) || 0;
    document.getElementById('pdDeleteValue').textContent = value + '%';
    document.getElementById('pdDeleteConfirm').disabled = value < 100;
  });

  document.getElementById('pdDeleteCancel').addEventListener('click', resetDeletePanel);

  document.getElementById('pdDeleteConfirm').addEventListener('click', () => {
    if (!selectedProjectPath) return;
    FBD.post({ type: 'delete-project', path: selectedProjectPath });
    resetDeletePanel();
  });

  document.getElementById('projectsShortcut').addEventListener('click', () => {
    FBD.post({ type: 'create-shortcut' });
  });

  document.getElementById('projectsNew').addEventListener('click', () => {
    const selected = (Array.isArray(state.projects) ? state.projects : [])
      .find((item) => item.path === selectedProjectPath);
    openProjectEditor('create', selected || null);
  });

  document.getElementById('pmSubmit').addEventListener('click', submitProjectEditor);
  document.getElementById('pmCancel').addEventListener('click', closeProjectEditor);
  document.getElementById('pmClose').addEventListener('click', closeProjectEditor);
  document.getElementById('projectMetaModal').addEventListener('click', (event) => {
    if (event.target === event.currentTarget) closeProjectEditor();
  });
  ['pmUser', 'pmFolder'].forEach((id) => {
    document.getElementById(id).addEventListener('input', () => {
      updateProjectEditorPreview();
      if (!projectEditorBusy) setProjectEditorStatus('', false);
    });
    document.getElementById(id).addEventListener('keydown', (event) => {
      if (event.key === 'Enter') {
        event.preventDefault();
        submitProjectEditor();
      }
    });
  });
  document.getElementById('pmDescription').addEventListener('input', () => {
    if (!projectEditorBusy) setProjectEditorStatus('', false);
  });
  document.addEventListener('keydown', (event) => {
    const modal = document.getElementById('projectMetaModal');
    if (event.key === 'Escape' && modal && !modal.classList.contains('hidden')) {
      event.preventDefault();
      closeProjectEditor();
    }
  });


  const ideaLabels = {
    hardware: 'Блоки и железо',
    logic: 'Логика и прошивка',
    ui: 'Интерфейс и кнопки',
    errors: 'Ошибки',
    cooperation: 'Сотрудничество',
    other: 'Другое'
  };

  const ideaStatusLabels = {
    new: 'На рассмотрении',
    planned: 'В планах',
    in_progress: 'В работе',
    done: 'Готово'
  };

  let ideaFeedCategory = '';

  function applyIdeaProjects(projects) {
    if (!projects || typeof projects !== 'object') return;
    const ids = Object.keys(projects);
    if (!ids.length) return;
    const selected = ideaProject.value || 'SiaPLC-FBD-Mini';
    ideaProject.innerHTML = '';
    ids.forEach((id) => {
      const option = document.createElement('option');
      option.value = id;
      option.textContent = projects[id] || id;
      ideaProject.appendChild(option);
    });
    ideaProject.value = ids.indexOf(selected) >= 0
      ? selected
      : (ids.indexOf('SiaPLC-FBD-Mini') >= 0 ? 'SiaPLC-FBD-Mini' : ids[0]);
  }


  function switchIdeaTab(feed) {
    ideaTabForm.classList.toggle('on', !feed);
    ideaTabFeed.classList.toggle('on', feed);
    ideaFormPane.classList.toggle('hidden', feed);
    ideaFeedPane.classList.toggle('hidden', !feed);
    if (feed) loadIdeaFeed(ideaFeedCategory);
  }


  // Перезагрузка ленты текущего фильтра (после отправки идеи).
  function reloadIdeaFeed() {
    loadIdeaFeed(ideaFeedCategory);
  }

  function loadIdeaFeed(category) {
    ideaFeedCategory = category || '';
    ideaFeedStatus.textContent = 'Загрузка…';
    FBD.post({ type: 'idea-list', category: ideaFeedCategory });
  }


  function renderIdeaFeed(payload) {
    ideaFeedStatus.textContent = '';
    if (payload && payload.filters) applyIdeaProjects(payload.filters.projects);
    const items = payload && Array.isArray(payload.items) ? payload.items : [];
    if (!items.length) {
      ideaFeedList.innerHTML = '<div class="props-empty">Пока одобренных идей нет.</div>';
      return;
    }

    ideaFeedList.innerHTML = items.map((item) => {
      const status = item.status || 'new';
      return '<article class="idea-feed-card">' +
        '<div class="idea-feed-meta">' +
          '<span>' + (item.source === 'app' ? 'Из программы' : 'С сайта') + '</span>' +
          '<span class="idea-feed-tag">' + FBD.html(ideaLabels[item.category] || 'Другое') + '</span>' +
          '<span class="idea-feed-status ' + FBD.html(status) + '">' + FBD.html(ideaStatusLabels[status] || 'На рассмотрении') + '</span>' +
          '<span>' + FBD.html(item.author || 'Гость') + '</span>' +
        '</div>' +
        '<div class="idea-feed-text">' + FBD.html(item.text || '') + '</div>' +
      '</article>';
    }).join('');
  }


  function openIdeaModal() {
    ideaStatus.textContent = '';
    ideaSend.disabled = false;
    ideaSendAnon.disabled = false;
    ideaModal.classList.remove('hidden');
    switchIdeaTab(false);
    loadIdeaFeed(ideaFeedCategory);
    ideaText.focus();
  }


  function closeIdeaModal() {
    ideaModal.classList.add('hidden');
  }


  function sendIdea(anonymous) {
    const text = ideaText.value.trim();
    if (text.length < 5) {
      ideaStatus.textContent = 'Напишите хотя бы несколько слов.';
      FBD.toast('Идея слишком короткая', 'err');
      return;
    }

    ideaSend.disabled = true;
    ideaSendAnon.disabled = true;
    ideaStatus.textContent = anonymous ? 'Отправляю анонимно…' : 'Отправляю…';
    FBD.post({
      type: 'send-idea',
      kind: ideaKind.value,
      category: ideaCategory.value,
      project: ideaProject.value || 'SiaPLC-FBD-Mini',
      author: ideaAuthor.value.trim(),
      text,
      anonymous: !!anonymous
    });
  }


  document.getElementById('ideaBtn').addEventListener('click', openIdeaModal);

  document.getElementById('ideaClose').addEventListener('click', closeIdeaModal);

  document.getElementById('ideaCancel').addEventListener('click', closeIdeaModal);

  document.getElementById('ideaSend').addEventListener('click', () => sendIdea(false));

  document.getElementById('ideaSendAnon').addEventListener('click', () => sendIdea(true));

  ideaTabForm.addEventListener('click', () => switchIdeaTab(false));

  ideaTabFeed.addEventListener('click', () => switchIdeaTab(true));

  ideaFeedFilters.addEventListener('click', (event) => {
    const button = event.target.closest('.idea-filter');
    if (!button) return;
    ideaFeedFilters.querySelectorAll('.idea-filter').forEach((el) => {
      el.classList.toggle('on', el === button);
    });
    loadIdeaFeed(button.getAttribute('data-cat') || '');
  });

  document.getElementById('ideaTerms').addEventListener('click', (event) => {
    event.preventDefault();
    FBD.post({ type: 'open-url', url: 'https://siaplc.ru/terms' });
  });

  ideaModal.addEventListener('click', (event) => {
    if (event.target === ideaModal) closeIdeaModal();
  });

  window.addEventListener('keydown', (event) => {
    if (event.key === 'Escape' && !ideaModal.classList.contains('hidden')) closeIdeaModal();
  });


  document.getElementById('projectsClose').addEventListener('click', () => {
    document.getElementById('projectsModal').classList.add('hidden');
  });

  var showState = { on: false, focus: null, dim: true, flow: false, chrome: true };

  function showLayerEl() {
    var layer = document.getElementById('showLayer');
    if (layer) return layer;
    layer = document.createElement('div');
    layer.id = 'showLayer';
    layer.className = 'show-layer';
    layer.innerHTML =
      '<div class="show-vignette"></div>' +
      '<div class="show-caption" id="showCaption"></div>' +
      '<div class="show-pill" id="showPill">ПОКАЗ</div>';
    document.body.appendChild(layer);
    return layer;
  }


  function showCaption(text) {
    var el = document.getElementById('showCaption');
    if (!el) return;
    if (text) {
      if (el.textContent !== text) el.textContent = text;
      el.classList.add('on');
    } else {
      el.classList.remove('on');
    }
  }


  function showTag(text) {
    var old = document.querySelectorAll('.show-tag');
    for (var i = 0; i < old.length; i++) old[i].remove();
    if (!text || !showState.focus) return;
    var el = blocksEl.querySelector('.fbd-block[data-id="' + CSS.escape(showState.focus) + '"]');
    if (!el) return;
    var tag = document.createElement('div');
    tag.className = 'show-tag';
    tag.textContent = text;
    el.appendChild(tag);
  }


  function applyShowState() {
    canvas.classList.toggle('show-mode', showState.on);
    canvas.classList.toggle('show-dim', showState.on && showState.dim && !!showState.focus);
    document.body.classList.toggle('show-clean', showState.on && !showState.chrome);
    var blocks = blocksEl.querySelectorAll('.fbd-block');
    for (var i = 0; i < blocks.length; i++) {
      var id = blocks[i].getAttribute('data-id');
      blocks[i].classList.toggle('show-focus', showState.on && id === showState.focus);
    }
    var paths = wiresSvg.querySelectorAll('path[data-wire]');
    for (var j = 0; j < paths.length; j++) {
      paths[j].classList.toggle('flow', showState.on && showState.flow);
    }
    var layer = showLayerEl();
    layer.classList.toggle('on', showState.on);
    if (showState.on && showState.focus) showTag(showState.tagText || '');
  }


  function animateView(cx, cy, targetZoom, ms) {
    var startZoom = state.zoom;
    var zoom = Math.min(2.5, Math.max(0.1, targetZoom));
    var startX = state.cameraX;
    var startY = state.cameraY;
    var center = FBD.viewCenter ? FBD.viewCenter() : { x: canvasWrap.clientWidth / 2, y: canvasWrap.clientHeight / 2 };
    var targetX = center.x - cx * zoom;
    var targetY = center.y - cy * zoom;
    var started = performance.now();
    cancelAnimationFrame(showViewFrame);
    function step(now) {
      var p = Math.min(1, (now - started) / (ms || 720));
      var e = p < 0.5 ? 4 * p * p * p : 1 - Math.pow(-2 * p + 2, 3) / 2;
      var z = startZoom + (zoom - startZoom) * e;
      var x = startX + (targetX - startX) * e;
      var y = startY + (targetY - startY) * e;
      if (FBD.setCamera) FBD.setCamera(z, x, y);
      if (p < 1) showViewFrame = requestAnimationFrame(step);
    }
    showViewFrame = requestAnimationFrame(step);
  }


  function showFocus(blockId, zoomTarget, ms) {
    if (!blockId) return false;
    var block = FBD.blockById(blockId);
    var el = blocksEl.querySelector('.fbd-block[data-id="' + CSS.escape(blockId) + '"]');
    if (!block || !el) return false;
    var rect = el.getBoundingClientRect();
    var w = rect.width / state.zoom;
    var h = rect.height / state.zoom;
    animateView(block.x + w / 2, block.y + h / 2, Number(zoomTarget) || 1.7, ms);
    return true;
  }


  function showOff() {
    showState.on = false;
    showState.focus = null;
    showState.flow = false;
    showState.tagText = '';
    showCaption('');
    var tags = document.querySelectorAll('.show-tag');
    for (var i = 0; i < tags.length; i++) tags[i].remove();
    applyShowState();
  }


  function runShowAction(action) {
    if (!action) return;
    switch (action.action) {
      case 'on':
        showState.on = true;
        if (action.chrome !== undefined) showState.chrome = !!action.chrome;
        applyShowState();
        break;
      case 'off':
        showOff();
        break;
      case 'fit':
        showState.focus = null;
        showState.tagText = '';
        applyShowState();
        FBD.fitToWindow(true);
        break;
      case 'focus':
        showState.on = true;
        showState.focus = action.block || null;
        showState.dim = action.dim !== false;
        if (action.chrome !== undefined) showState.chrome = !!action.chrome;
        showState.tagText = action.tag || '';
        applyShowState();
        if (action.caption !== undefined) showCaption(action.caption || '');
        showFocus(action.block, action.zoom, action.ms);
        break;
      case 'flow':
        showState.flow = action.on !== false;
        applyShowState();
        break;
      case 'caption':
        showState.on = true;
        showCaption(action.text || '');
        break;
      case 'tag':
        showState.tagText = action.text || '';
        showTag(showState.tagText);
        break;
    }
  }


  function runShowActions(actions) {
    if (!actions) return;
    var list = Array.isArray(actions) ? actions : [actions];
    for (var i = 0; i < list.length; i++) runShowAction(list[i]);
  }



  // Снимок проекта во весь экран: закрыть щелчком по фону, по крестику или клавишей Esc.
  (function bindShotZoom() {
    const modal = document.getElementById('shotZoom');
    if (!modal) return;
    modal.addEventListener('click', (event) => {
      if (event.target === modal || event.target.id === 'shotZoomClose') {
        closeShotZoom();
      }
    });
    document.addEventListener('keydown', (event) => {
      if (event.key === 'Escape' && !modal.classList.contains('hidden')) {
        closeShotZoom();
      }
    });
  })();

  Object.assign(FBD, {
    applyProjectShots, openShotZoom, closeShotZoom,
    fitStudioBlock, enterStudio, openStudioGallery, renderProjects, resetProjectsTreeForOpen, selectProjectPathInTree, closeProjectEditor, failProjectEditor, ideaLabels, ideaStatusLabels, reloadIdeaFeed, switchIdeaTab, loadIdeaFeed, renderIdeaFeed, openIdeaModal, closeIdeaModal, sendIdea, showLayerEl, showCaption, showTag, applyShowState, animateView, showFocus, showOff, runShowAction, runShowActions
  });
})(window.FBD = window.FBD || {});
