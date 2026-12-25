# Каталог Standards\Passports\standard\logic

Библиотека универсальных функциональных блоков — назначение этой папки соответствует
МЭК 61131-3 / FBD: булева логика, таймеры, триггеры, компараторы, регуляторы,
базовые драйверы периферии. Поле `scope` привязку к МЭК не кодирует.

- Один файл — один блок: `<id>.json`, имя файла = поле `id`.
- `kind` = `logic`, контур = `standard`; `scope` = `standard`.
- Прикладные автоматы конкретного устройства (например, `logic.program`, `logic.purge`
  для автоклава) сюда не кладутся: они живут в папке проекта
  `Projects\<проект>\Passports\logic\` и имеют `scope` = `project`.
- Формат файла: `siaplc/passport/1`.

Блоки с префиксом `hmi.` лежат в `Standards\Passports\hmi`, прикладные блоки
с префиксом `user.` — в `Standards\Passports\user`, а монтажные и визуальные —
в `Standards\Passports\Visual`. Контур папки `Visual` важнее префикса `id`.
`scope` остаётся признаком происхождения мастер-паспорта.

---

SiaPLC-AiStudio · SiaGlobe © 2026 · Сайт: <https://siaplc.ru> · Разработчик: Elena Me — <https://vk.ru/siaplc> · Лицензия: [MIT](LICENSE)
