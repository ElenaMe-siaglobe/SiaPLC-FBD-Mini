# Каталог Standards\Passports\hardware

Паспорта физических устройств и монтажных сущностей: датчики, реле, экраны,
питание, защита, периферия чипа.

- Один файл — один паспорт: `<id>.json`, имя файла = поле `id`.
- `kind` = `hardware`, папка = `hardware`; `scope` = `standard`.
- У hardware есть `terminals` — физические контакты; у logic — `inputs`/`outputs`.
- Специфичное для проекта оборудование (если появится) кладётся в
  `Projects\<проект>\Passports\hardware\` с `scope` = `project`.
- Формат файла: `siaplc/passport/1`.

---

SiaPLC-AiStudio · SiaGlobe © 2026 · Сайт: <https://siaplc.ru> · Разработчик: Elena Me — <https://vk.ru/siaplc> · Лицензия: [MIT](LICENSE)
