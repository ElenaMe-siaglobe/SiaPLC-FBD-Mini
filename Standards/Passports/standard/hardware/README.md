# Каталог Standards\Passports\standard\hardware

Паспорта аппаратных драйверов, которые генерируют C++: датчики, реле, экраны,
дискретные входы/выходы, периферия чипа. Пассивные элементы питания, защиты и
монтажа для `Visual/` лежат в `Standards\Passports\Visual`.

- Один файл — один паспорт: `<id>.json`, имя файла = поле `id`.
- `kind` = `hardware`, контур = `standard`; `scope` = `standard`.
- У hardware есть `terminals` — физические контакты; у logic — `inputs`/`outputs`.
- Специфичное для проекта оборудование (если появится) кладётся в
  `Projects\<проект>\Passports\hardware\` с `scope` = `project`.
- Формат файла: `siaplc/passport/1`.

---

SiaPLC-AiStudio · SiaGlobe © 2026 · Сайт: <https://siaplc.ru> · Разработчик: Elena Me — <https://vk.ru/siaplc> · Лицензия: [MIT](LICENSE)
