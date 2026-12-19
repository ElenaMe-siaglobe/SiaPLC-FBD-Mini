/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
(() => {
  'use strict';

  const list = document.getElementById('studioList');
  const empty = document.getElementById('studioEmpty');
  const search = document.getElementById('studioSearch');
  const blocks = Array.isArray(window.FBD_PALETTE) ? window.FBD_PALETTE.filter((b) => !b.hidden) : [];
  const groupOrder = [
    'Входы',
    'Датчики',
    'Дисплеи и индикация',
    'Исполнительные устройства',
    'Связь и сеть',
    'Логические операции',
    'Триггеры и счётчики',
    'Таймеры',
    'Математика',
    'Строки и данные',
    'Панель и управление',
    'Веб-кубики',
    'ПЛК (визуал)',
    'Комментарии'
  ];

  const groupDescriptions = {
    'Входы': 'Кнопки, энкодеры, клавиатуры и дискретные входы — то, чем человек подаёт сигнал в схему.',
    'Датчики': 'Температура, влажность, свет и расстояние — измерения, которые схема читает.',
    'Дисплеи и индикация': 'Экраны, лампы, семисегментники и звук — как схема показывает состояние.',
    'Исполнительные устройства': 'Реле, нагрев, вентиляторы, моторы и сервоприводы — то, чем схема управляет.',
    'Связь и сеть': 'Wi-Fi, NTP, Modbus, UART и веб-клиент — обмен данными с внешним миром.',
    'Логические операции': 'И, ИЛИ, НЕ, сравнения и выбор — обработка сигналов и принятие решений.',
    'Триггеры и счётчики': 'Память состояния, фронты и счётчики — события и накопление.',
    'Таймеры': 'Задержки, импульсы, мигание и плавный пуск — время в схеме.',
    'Математика': 'Сложение, масштабирование, ограничение, фильтрация и ПИД — расчёты.',
    'Строки и данные': 'Строки, массивы, записи и NVS — хранение и преобразование данных.',
    'Панель и управление': 'Меню и панель оператора — связка схемы с интерфейсом.',
    'Веб-кубики': 'Веб-сервер и однозадачные кубики — страница, кнопки и уставки с экрана.',
    'ПЛК (визуал)': 'Платы, клеммы, реле и датчики визуального слоя — схема как чертёж железа.',
    'Комментарии': 'Заметки на холсте — пояснения для человека, в прошивку не идут.'
  };

  const groupHints = {
    'ПЛК (визуал)': 'Аппаратура ПЛК (визуальная): блоки визуального слоя — на схеме и в плакате, код не генерируют'
  };

  const esc = (value) => String(value == null ? '' : value)
    .replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;');

  function card(block) {
    const href = 'index.html?studio=' + encodeURIComponent(block.id);
    const desc = block.human && block.human.problem ? block.human.problem : '';
    return '<a class="studio-card" href="' + href + '" title="Открыть ' + esc(block.name || block.id) + '">' +
      '<span class="studio-ico" aria-hidden="true">' + esc(block.icon || '◈') + '</span>' +
      '<span><span class="studio-name">' + esc(block.name || block.id) + '</span>' +
      '<span class="studio-id">' + esc(block.id) + '</span>' +
      (desc ? '<span class="studio-desc">' + esc(desc) + '</span>' : '') +
      '</span></a>';
  }

  function render() {
    const query = (search.value || '').trim().toLowerCase();
    const filtered = blocks.filter((block) => {
      if (!query) return true;
      return (String(block.name || '') + ' ' + String(block.id || '')).toLowerCase().includes(query);
    });
    const groups = new Map();
    for (const block of filtered) {
      const group = block.group || 'Другое';
      if (!groups.has(group)) groups.set(group, []);
      groups.get(group).push(block);
    }
    const keys = [...groups.keys()].sort((a, b) => {
      const ia = groupOrder.indexOf(a);
      const ib = groupOrder.indexOf(b);
      return (ia < 0 ? 99 : ia) - (ib < 0 ? 99 : ib) || a.localeCompare(b);
    });
    list.innerHTML = keys.map((group) => (
      '<section class="studio-group"><h2 title="' + esc(groupHints[group] || group) + '">' +
      esc(group) + ' · ' + groups.get(group).length + '</h2>' +
      (groupDescriptions[group] ? '<p class="studio-group-desc">' + esc(groupDescriptions[group]) + '</p>' : '') +
      '<div class="studio-grid">' + groups.get(group).map(card).join('') + '</div></section>'
    )).join('');
    empty.hidden = filtered.length > 0;
  }

  search.addEventListener('input', render);
  render();
})();
