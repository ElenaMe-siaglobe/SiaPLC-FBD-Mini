/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Страницы схемы: визуальные листы поверх единого графа blocks/wires.
   Метаданные — только scheme.ui (pages, activePageId) и block.ui.pageId. */
(function (FBD) {
  'use strict';

  const state = FBD.state;
  let panel = null;
  let open = false;
  let lastPosted = '';

  function postToHost(payload) {
    if (window.chrome && window.chrome.webview) {
      try { window.chrome.webview.postMessage(payload); } catch (e) { /* мост не обязателен */ }
    }
  }

  function activePage() {
    return FBD.pageById(FBD.activePageId()) || FBD.pages()[0];
  }

  function blocksOnPage(id) {
    return state.scheme.blocks.filter((block) => FBD.pageIdOfBlock(block) === id);
  }

  function blockWord(count) {
    const lastTwo = count % 100;
    const last = count % 10;
    if (lastTwo >= 11 && lastTwo <= 14) return 'блоков';
    if (last === 1) return 'блок';
    if (last >= 2 && last <= 4) return 'блока';
    return 'блоков';
  }

  function selectedBlockIds() {
    let ids = Array.isArray(state.selection) ? state.selection.slice() : [];
    if (state.selected && state.selected.kind === 'group') {
      const group = FBD.groupById(state.selected.id);
      if (group) ids = group.blocks.slice();
    }
    const known = new Set(state.scheme.blocks.map((block) => block.id));
    return ids.filter((id, index) => known.has(id) && ids.indexOf(id) === index);
  }

  function syncPagesUi() {
    if (!state.scheme || !state.scheme.ui) return;
    const current = activePage();
    const pageList = FBD.pages();
    const currentIndex = Math.max(0, pageList.findIndex((page) => page.id === (current ? current.id : '')));
    const message = {
      type: 'ui:page',
      name: current ? current.name : 'Страница 1',
      comment: current ? current.comment || '' : '',
      count: pageList.length,
      index: currentIndex + 1
    };
    const signature = JSON.stringify(message);
    if (signature !== lastPosted) {
      lastPosted = signature;
      postToHost(message);
    }
    if (open) renderPanel();
  }

  function closePanel() {
    open = false;
    if (panel) panel.hidden = true;
  }

  function togglePagesPanel(force) {
    const next = typeof force === 'boolean' ? force : !open;
    if (next === open) { if (open) renderPanel(); return; }
    open = next;
    if (open) {
      if (!panel) {
        panel = document.createElement('div');
        panel.id = 'pagesPanel';
        panel.className = 'pages-panel';
        panel.hidden = true;
        panel.setAttribute('role', 'dialog');
        panel.setAttribute('aria-label', 'Страницы схемы');
        panel.addEventListener('pointerdown', (event) => event.stopPropagation());
        panel.addEventListener('wheel', (event) => event.stopPropagation());
        document.body.appendChild(panel);
      }
      panel.hidden = false;
      renderPanel();
    } else {
      closePanel();
    }
  }

  function switchPage(id) {
    if (!FBD.setActivePage(id)) return;
    FBD.clearSelection();
    FBD.renderAll();
    syncPagesUi();
    if (typeof FBD.fitToWindow === 'function') {
      setTimeout(() => { try { FBD.fitToWindow(true); } catch (e) {} }, 0);
    }
  }

  function renderPanel() {
    if (!panel || !open) return;
    const oldBody = panel.querySelector('.pages-body');
    const oldScroll = oldBody ? oldBody.scrollTop : 0;
    const pages = FBD.pages();
    const current = activePage() || pages[0];
    const selectedIds = selectedBlockIds();
    const otherPages = pages.filter((page) => page.id !== current.id);
    const rows = pages.map((page) => {
      const count = blocksOnPage(page.id).length;
      const active = page.id === current.id;
      return '<button type="button" class="pages-row' + (active ? ' active' : '') + '" data-page-switch="' + FBD.html(page.id) + '">' +
        '<span class="pages-dot" aria-hidden="true">' + (active ? '●' : '○') + '</span>' +
        '<span class="pages-row-text"><b>' + FBD.html(page.name) + '</b>' +
          (page.comment ? '<small>' + FBD.html(page.comment) + '</small>' : '') + '</span>' +
        '<span class="pages-count">' + count + ' ' + blockWord(count) + '</span></button>';
    }).join('');

    panel.innerHTML =
      '<div class="pages-head"><b>Страницы схемы</b><button type="button" class="pages-close" id="pagesClose" title="Закрыть">×</button></div>' +
      '<div class="pages-body">' +
      '<div class="pages-list">' + rows + '</div>' +
      '<div class="pages-section">' +
        '<div class="pages-section-title">Активная страница</div>' +
        '<label class="pages-field">Название<input id="pagesEditName" type="text" maxlength="80" value="' + FBD.html(current.name) + '"></label>' +
        '<label class="pages-field">Комментарий<input id="pagesEditComment" type="text" maxlength="160" placeholder="Например: силовая часть" value="' + FBD.html(current.comment || '') + '"></label>' +
        '<div class="pages-actions"><button type="button" class="pages-primary" id="pagesSave">Сохранить</button>' +
          '<button type="button" class="pages-danger" id="pagesDelete"' + (pages.length <= 1 ? ' disabled title="Нельзя удалить единственную страницу"' : '') + '>Удалить страницу</button></div>' +
      '</div>' +
      '<div class="pages-section">' +
        '<div class="pages-section-title">Новая страница</div>' +
        '<label class="pages-field">Название<input id="pagesNewName" type="text" maxlength="80" placeholder="Страница ' + (pages.length + 1) + '"></label>' +
        '<label class="pages-field">Комментарий<input id="pagesNewComment" type="text" maxlength="160" placeholder="Необязательно"></label>' +
        '<div class="pages-actions"><button type="button" class="pages-primary" id="pagesAdd">+ Создать страницу</button></div>' +
      '</div>' +
      '<div class="pages-section">' +
        '<div class="pages-section-title">Перенос выбранных блоков</div>' +
        '<div class="pages-selected" id="pagesSelectedCount">Выбрано блоков: ' + selectedIds.length + '</div>' +
        (otherPages.length
          ? '<div class="pages-move-row"><select id="pagesMoveTarget">' +
              otherPages.map((page) => '<option value="' + FBD.html(page.id) + '">' + FBD.html(page.name) + '</option>').join('') +
            '</select><button type="button" class="pages-primary" id="pagesMove"' + (selectedIds.length ? '' : ' disabled') + '>Перенести</button></div>'
          : '<div class="pages-empty-move">Других страниц пока нет — создайте страницу выше.</div>') +
        '<div class="pages-note">Блоки переносятся целиком вместе со своими параметрами. Провода между разными листами автоматически становятся парными Клеммами.</div>' +
      '</div>' +
      '</div>';
    const newBody = panel.querySelector('.pages-body');
    if (newBody) newBody.scrollTop = oldScroll;

    const close = document.getElementById('pagesClose');
    if (close) close.addEventListener('click', closePanel);
    panel.querySelectorAll('[data-page-switch]').forEach((button) => {
      button.addEventListener('click', () => switchPage(button.getAttribute('data-page-switch')));
    });
    const save = document.getElementById('pagesSave');
    if (save) save.addEventListener('click', () => {
      const nameInput = document.getElementById('pagesEditName');
      const commentInput = document.getElementById('pagesEditComment');
      FBD.updatePage(current.id, nameInput ? nameInput.value : current.name, commentInput ? commentInput.value : current.comment);
      FBD.renderAll();
      syncPagesUi();
      FBD.toast('Страница сохранена', 'ok');
    });
    const del = document.getElementById('pagesDelete');
    if (del) del.addEventListener('click', () => {
      if (!FBD.deletePage(current.id)) {
        FBD.toast('Нельзя удалить единственную страницу', 'err');
        return;
      }
      FBD.clearSelection();
      FBD.renderAll();
      syncPagesUi();
      FBD.toast('Страница удалена; блоки перенесены на первую оставшуюся', 'ok');
    });
    const add = document.getElementById('pagesAdd');
    if (add) add.addEventListener('click', () => {
      const nameInput = document.getElementById('pagesNewName');
      const commentInput = document.getElementById('pagesNewComment');
      const page = FBD.addPage(nameInput ? nameInput.value : '', commentInput ? commentInput.value : '');
      FBD.renderAll();
      syncPagesUi();
      FBD.toast('Создана страница «' + page.name + '»', 'ok');
    });
    const move = document.getElementById('pagesMove');
    if (move) move.addEventListener('click', () => {
      const target = document.getElementById('pagesMoveTarget');
      const ids = selectedBlockIds();
      const targetId = target ? target.value : '';
      const count = FBD.moveBlocksToPage(ids, targetId);
      if (!count) {
        FBD.toast('Выберите блоки на холсте', 'err');
        return;
      }
      const targetPage = FBD.pageById(targetId);
      FBD.clearSelection();
      FBD.renderAll();
      syncPagesUi();
      FBD.toast('Перенесено блоков: ' + count + ' → «' + (targetPage ? targetPage.name : '') + '»', 'ok');
    });
  }

  FBD.togglePagesPanel = togglePagesPanel;
  FBD.syncPagesUi = syncPagesUi;
  FBD.pagesRefresh = syncPagesUi;
  syncPagesUi();
})(window.FBD = window.FBD || {});
