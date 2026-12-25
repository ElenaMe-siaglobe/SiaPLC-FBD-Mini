/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Единый справочник горячих клавиш: окно, файлы и правка, холст, сборка.
   Тексты — из web/lang/{ru,en,zh}.json; цвета — из переменных активной темы. */
(function (FBD) {
  'use strict';

  const modal = document.getElementById('hotkeysModal');
  if (!modal) return;
  const card = document.getElementById('hotkeysCard');
  const titleEl = document.getElementById('hotkeysTitle');
  const leadEl = document.getElementById('hotkeysLead');
  const closeEl = document.getElementById('hotkeysClose');
  const groupsEl = document.getElementById('hotkeysGroups');
  const noteEl = document.getElementById('hotkeysNote');
  let isOpen = false;
  let returnFocus = null;

  function T(key, fallback) {
    let value = '';
    const i18n = window.SiaI18n;
    if (i18n && typeof i18n.text === 'function') {
      try { value = i18n.text(key); } catch (_) { value = ''; }
    }
    return value || fallback || key;
  }

  const GROUP_RU = {
    panels: 'Панели и вид',
    files: 'Файлы и правка',
    canvas: 'Холст и блоки',
    build: 'Сборка и стенд'
  };

  // @wheel, @middle и @drag подставляются из hotkeys.key.* текущего языка.
  const KEY_RU = { wheel: 'Колесо мыши', middle: 'СКМ', drag: 'перетаскивание' };
  const SECTIONS = [
    {
      id: 'panels',
      rows: [
        { id: 'help', keys: ['F1'] },
        { id: 'blocks', keys: ['F2'] },
        { id: 'props', keys: ['F3'] },
        { id: 'fit', keys: ['F4'] },
        { id: 'log', keys: ['Ctrl + L'] },
        { id: 'paletteSearch', keys: ['Ctrl + F'] },
        { id: 'contours', keys: ['← → ↑ ↓'] },
        { id: 'contourEnds', keys: ['Home', 'End'] }
      ]
    },
    {
      id: 'files',
      rows: [
        { id: 'save', keys: ['Ctrl + S'] },
        { id: 'saveAs', keys: ['Ctrl + Shift + S'] },
        { id: 'projects', keys: ['Ctrl + O'] },
        { id: 'undo', keys: ['Ctrl + Z'] },
        { id: 'redo', keys: ['Ctrl + Y', 'Ctrl + Shift + Z'] },
        { id: 'confirm', keys: ['Enter'] },
        { id: 'cancel', keys: ['Esc'] }
      ]
    },
    {
      id: 'canvas',
      rows: [
        { id: 'delete', keys: ['Delete'] },
        { id: 'zoom', keys: ['@wheel'], gesture: true },
        { id: 'panWheel', keys: ['Ctrl + @wheel'], gesture: true },
        { id: 'panMiddle', keys: ['@middle + @drag'], gesture: true },
        { id: 'snap', keys: ['Shift + @drag'], gesture: true },
        { id: 'specRow', keys: ['Enter', 'Space'] }
      ]
    },
    {
      id: 'build',
      rows: [
        { id: 'simulate', keys: ['Ctrl + M'] }
      ]
    }
  ];

  const ACTION_RU = {
    help: 'Справка: открыть SiaPLC-Atlas',
    blocks: 'Показать или скрыть панель «Блоки»',
    props: 'Показать или скрыть панель «Свойства»',
    fit: 'Вписать схему в окно',
    log: 'Показать или скрыть журнал',
    paletteSearch: 'Перейти к поиску по палитре блоков',
    contours: 'Переключить контур палитры (фокус на вкладках)',
    contourEnds: 'Перейти к первому или последнему контуру',
    save: 'Сохранить схему',
    saveAs: 'Сохранить как / создать свою копию',
    projects: 'Открыть список проектов',
    undo: 'Отменить действие',
    redo: 'Вернуть действие',
    confirm: 'Подтвердить в диалоге или поле имени',
    cancel: 'Закрыть диалог; в поиске — сначала очистить строку',
    delete: 'Удалить выделенные блоки, провод или разобрать узел',
    zoom: 'Масштабировать холст к курсору',
    panWheel: 'Панорамировать холст колесом с Ctrl',
    panMiddle: 'Панорамировать холст перетаскиванием',
    snap: 'Временно переключить привязку к сетке',
    specRow: 'Открыть блок из спецификации (строка в фокусе)',
    simulate: 'Запустить или остановить симуляцию схемы'
  };

  function keyLabel(raw) {
    return String(raw || '').replace(/@([a-z]+)/g, function (_, name) {
      return T('hotkeys.key.' + name, KEY_RU[name] || name);
    });
  }

  function comboHtml(combo) {
    return keyLabel(combo).split(' + ').map(function (part) {
      return '<kbd class="hk-key">' + FBD.html(part) + '</kbd>';
    }).join('<span class="hk-plus" aria-hidden="true">+</span>');
  }

  function keysHtml(keys) {
    const list = Array.isArray(keys) ? keys : [keys];
    const orLabel = '<span class="hk-or">' + FBD.html(T('hotkeys.or', 'или')) + '</span>';
    return list.map(function (combo) {
      return '<span class="hk-combo">' + comboHtml(combo) + '</span>';
    }).join(orLabel);
  }

  function buildGroups() {
    return SECTIONS.map(function (section) {
      return {
        id: section.id,
        title: T('hotkeys.groups.' + section.id, GROUP_RU[section.id] || section.id),
        rows: section.rows.map(function (row) {
          return {
            id: row.id,
            title: T('hotkeys.act.' + row.id, ACTION_RU[row.id] || row.id),
            keys: row.keys.slice(),
            gesture: row.gesture === true
          };
        })
      };
    });
  }

  function render() {
    const title = T('hotkeys.title', 'Горячие клавиши');
    const lead = T('hotkeys.lead', 'Единая памятка по клавишам и жестам редактора.');
    const actionHead = T('hotkeys.action', 'Действие');
    const keysHead = T('hotkeys.keys', 'Сочетание');
    if (titleEl) titleEl.textContent = title;
    if (leadEl) leadEl.textContent = lead;
    if (closeEl) {
      const closeLabel = T('hotkeys.close', 'Закрыть');
      closeEl.setAttribute('aria-label', closeLabel);
      closeEl.setAttribute('title', closeLabel);
    }
    if (noteEl) noteEl.textContent = T('hotkeys.footer', '');
    if (!groupsEl) return;
    groupsEl.innerHTML = buildGroups().map(function (group) {
      const rows = group.rows.map(function (row) {
        return '<tr class="hk-row' + (row.gesture ? ' is-gesture' : '') + '" data-hk-row="' + FBD.html(row.id) + '">' +
          '<td class="hk-action">' + FBD.html(row.title) + '</td>' +
          '<td class="hk-keys">' + keysHtml(row.keys) + '</td>' +
        '</tr>';
      }).join('');
      return '<section class="hk-group" data-hk-group="' + FBD.html(group.id) + '" aria-labelledby="hkGroup-' + FBD.html(group.id) + '">' +
        '<header class="hk-group-head">' +
          '<span class="hk-group-mark" aria-hidden="true"></span>' +
          '<h3 id="hkGroup-' + FBD.html(group.id) + '" class="hk-group-title">' + FBD.html(group.title) + '</h3>' +
          '<span class="hk-group-count" aria-hidden="true">' + group.rows.length + '</span>' +
        '</header>' +
        '<table class="hk-table">' +
          '<thead><tr><th scope="col">' + FBD.html(actionHead) + '</th><th scope="col">' + FBD.html(keysHead) + '</th></tr></thead>' +
          '<tbody>' + rows + '</tbody>' +
        '</table>' +
      '</section>';
    }).join('');
  }

  function openHotkeys() {
    if (!modal || isOpen) return;
    returnFocus = document.activeElement;
    if (FBD.specification && typeof FBD.specification.isEmpty === 'function' && !FBD.specification.isEmpty()) {
      FBD.specification.close();
    }
    isOpen = true;
    render();
    modal.classList.remove('hidden');
    document.body.classList.add('hotkeys-open');
    if (card) {
      try { card.focus({ preventScroll: true }); } catch (_) { try { card.focus(); } catch (__) {} }
    }
  }

  function closeHotkeys() {
    if (!modal || !isOpen) return;
    isOpen = false;
    modal.classList.add('hidden');
    document.body.classList.remove('hotkeys-open');
    if (returnFocus && returnFocus !== document.body && typeof returnFocus.focus === 'function' && document.contains(returnFocus)) {
      try { returnFocus.focus({ preventScroll: true }); } catch (_) { try { returnFocus.focus(); } catch (__) {} }
    }
    returnFocus = null;
  }

  function toggleHotkeys() {
    if (isOpen) closeHotkeys(); else openHotkeys();
  }

  if (closeEl) closeEl.addEventListener('click', closeHotkeys);
  modal.addEventListener('click', function (event) {
    if (event.target === modal) closeHotkeys();
  });
  modal.addEventListener('keydown', function (event) {
    if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      closeHotkeys();
      return;
    }
    if (event.key === 'Tab') {
      // В справочнике одна фокусная кнопка — удерживаем фокус внутри карточки.
      event.preventDefault();
      if (closeEl) closeEl.focus();
      return;
    }
    event.stopPropagation();
  });
  document.addEventListener('sia-language', function () {
    if (isOpen) render();
  });

  FBD.openHotkeys = openHotkeys;
  FBD.closeHotkeys = closeHotkeys;
  FBD.toggleHotkeys = toggleHotkeys;
  FBD.isHotkeysOpen = function () { return isOpen; };
  FBD.hotkeyReference = { groups: buildGroups };
})(window.FBD = window.FBD || {});
