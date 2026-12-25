# LICENSE_STYLE.md — стиль авторства и лицензии MIT

**Проект:** SiaPLC-AiStudio (SiaGlobe, SiaPLC)  
**Статус:** рабочий стандарт · версия 1.0 · 24.11.2026  
**Связанные документы:** `AUTHORSHIP_STANDARD.md` — краткая политика авторства; `LICENSE` — юридический текст MIT.

Этот файл описывает **внешний вид** авторских строк: что и в каком виде писать в коде, JSON, интерфейсе и документации. Он не заменяет `LICENSE` и не меняет условия MIT — только делает оформление единым и проверяемым.

---

## 0. Главный принцип

В проекте две разные строки, и их нельзя смешивать:

1. **Техническая строка — на английском.** Живёт в первой строке исходных файлов и в поле `"license"` публичных JSON-эталонов. Её проверяет SiaPublish, её видят международные парсеры (SPDX/GitHub), она не должна «плыть» от программы к программе.
2. **Авторская строка — на русском.** Живёт в интерфейсе, `README.md` и документации. Она для человека: сайт, автор, лицензия, живые контакты.

Правило одного места: **одна шапка в файле**, без дублей; в JSON — **одно поле `"license"`**, без комментариев; в окне — **одна строка подвала**, без технических маркеров в видимом тексте.

---

## 1. Исходный код и вёрстка

### 1.1. Техническая строка

Точный текст (менять нельзя):

```text
MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT
```

Требования:

- строго **первая строка** файла;
- ровно одна строка, без пустой строки перед ней;
- маркер `MANIFEST-CODE-MIT` сохраняется — по нему SiaPublish отличает MIT-файл;
- старые варианты (`..., SiaGlobe, SiaPLC. Source: siaplc.ru`) не использовать;
- `http://` заменяется на `https://`.

### 1.2. Синтаксис по языкам

| Расширение | Обёртка | Пример первой строки |
|---|---|---|
| `.cs`, `.js`, `.css`, `.cpp`, `.h`, `.hpp`, `.tpl` | `/* … */` | `/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */` |
| `.axaml`, `.xaml`, `.html`, `.htm` | `<!-- … -->` | `<!-- MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT -->` |
| `.ps1`, `.sh` | `# …` | `# MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT` |
| `.bat`, `.cmd` | `REM …` | `REM MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT` |
| `.csproj` (XML) | `<!-- … -->` | `<!-- MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-XML-PROJECT -->` |

Особые случаи:

- `.csproj` использует **`MANIFEST-XML-PROJECT`**, а не `MANIFEST-CODE-MIT`: это отдельный тип трафарета.
- Закрытая инфраструктура (ядро, SiaPublish) не MIT и помечается `MANIFEST-CORE-PRIVATE` — на неё этот файл не распространяется.
- Сторонние библиотеки, vendor-код и сгенерированные файлы **не перелицензируются** и не получают нашу строку.
- В одном файле не должно быть двух разных лицензионных шапок: старая удаляется при миграции.

### 1.3. Где ставить обязательно

Первая строка обязательна для авторских файлов программы:

- `.cs` — все исходники SiaPLC-AiStudio, кроме автоматически сгенерированных;
- `.axaml`/`.xaml` — окна и контролы;
- `.js`, `.css`, `.html` — веб-часть программы, редактор, шаблоны HMI;
- `.ps1`, `.bat`, `.tpl`, `.csproj` — служебные скрипты и шаблоны кодогенерации.

Исключения: сгенерированные HMI-файлы проектов (`Projects/<id>/generated/**`), файлы внутри `publish-debug`, `bin`, `obj`, `.pio`, временные и архивные каталоги.

---

## 2. JSON: поле `"license"`

JSON не поддерживает комментарии, поэтому техническая строка в JSON **не пишется**. Вместо неё — строковое поле верхнего уровня `"license"`.

### 2.1. Точное значение

```json
"license": "MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru"
```

Поле ставится **сразу после `"format"`**, один раз, только на верхнем уровне объекта.

### 2.2. Где обязательно

Только в **публичных эталонах** — внутри `Standards/`:

- `Standards/Passports/standard/hardware/*.json`;
- `Standards/Passports/standard/logic/*.json`;
- `Standards/Passports/hmi/*.json`;
- `Standards/Passports/user/*.json`;
- `Standards/widgets/<widget>/widget.json`;
- `Standards/widgets/STANDARD.json`;
- `Standards/Network.json`.

Для `widget.json` поле `"license"` — полная строка, а не сокращённое `"MIT"`; рядом остаются авторские поля:

```json
{
  "id": "wifi_setup",
  "author": "Elena Me",
  "company": "SiaGlobe (SiaPLC)",
  "license": "MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru"
}
```

### 2.3. Где НЕ нужно

Поле `"license"` запрещено в рабочих и локальных данных:

- `Projects/<id>/**` — требования, ответы, IR, панели, паспорта проекта;
- `local.json`, `ui.json`, `config.json`, `build.json`;
- `publish-debug/**`, `generated/**`, `data/**`;
- служебные JSON-отчёты.

Причина: это данные пользователя/среды, их не нужно и нельзя перелицензировать.

---

## 3. Интерфейс программы

### 3.1. Подвал окна

В `Views/MainWindow.axaml` — одна авторская строка, сайт кликабельный, маркер `MANIFEST-FOOTER-MIT` остаётся в разметке:

```text
SiaPLC-AiStudio · SiaGlobe © 2026 · Сайт: https://siaplc.ru · Разработчик: Elena Me · https://vk.ru/siaplc · Лицензия: MIT
```

Требования:

- сайт — ссылка с курсором-указателем;
- ссылка открывается системным браузером;
- текст не бледный, не мелкий, без технических маркеров в видимой строке;
- `MANIFEST-FOOTER-MIT` — в XAML-комментарии рядом, а не в тексте для пользователя.

### 3.2. README и документация

В конце `README.md` и документов `docs/*.md`:

```markdown
---

SiaPLC-AiStudio · SiaGlobe © 2026 · Сайт: <https://siaplc.ru> · Разработчик: Elena Me — <https://vk.ru/siaplc> · Лицензия: [MIT](LICENSE)
```

В HTML-документации и публичных страницах — та же строка в `<footer>`, сайт и профиль автора кликабельны.

---

## 4. Метаданные сборки (`csproj`)

В `SiaPLC-AiStudio.csproj` и других программах семейства:

```xml
<Authors>Elena Me (https://vk.ru/siaplc)</Authors>
<Company>SiaGlobe (https://siaplc.ru)</Company>
<Product>SiaPLC-AiStudio</Product>
<Copyright>SiaGlobe © 2026 · Сайт: https://siaplc.ru · Разработчик: Elena Me · https://vk.ru/siaplc · Лицензия: MIT</Copyright>
<PackageProjectUrl>https://siaplc.ru</PackageProjectUrl>
<PackageLicenseExpression>MIT</PackageLicenseExpression>
```

Имя продукта и подпись в свойствах EXE должны совпадать с новым именем программы.

---

## 5. Что проверяет SiaPublish

### 5.1. Реализовано

SiaPublish проверяет перед сборкой:

- трафареты из `meta.manifests` (версия 8) и покрытие по расширениям (`MANIFEST-CODE-MIT`, `MANIFEST-XML-PROJECT`, `MANIFEST-FOOTER-MIT`, `MANIFEST-CORE-PRIVATE`);
- три базовых маркера в текстовых файлах `.cs/.axaml/.js/.css/.html/.md`: `MIT License` (или `Лицензия: MIT` / `Лицензия: [MIT]`), `Elena Me`, `siaplc.ru`;
- поле `"license"` в **JSON внутри `Standards/`** — полная строка, без поля в `Projects/` и конфигах;
- лицензионные записи программы (`LICENSE`, `csproj`, `Cargo.toml`, `widget.json`);
- блокировку публикации до исправления любого нарушения.

Проверки текста и JSON включаются **только для репозитория, где рядом лежит `LICENSE_STYLE.md`**, поэтому другие программы не ломаются. Негативный тест: удаление `"license"` из `Standards/Network.json` даёт ошибку `...: нет корректного поля license`, публикация не начинается.

### 5.2. Правила проверки

1. **Текстовые файлы** (`.cs`, `.axaml`, `.js`, `.css`, `.html`, `.md`) — проверять три базовых маркера:
   - `MIT License`, `Лицензия: MIT` или `Лицензия: [MIT]`;
   - `Elena Me`;
   - `siaplc.ru`.
2. **JSON** — проверять ключ `"license"` **только если файл находится внутри `Standards/`**; в `Projects/`, корневых конфигах и `publish-debug/` — пропускать.
3. **Поле `license`** — строка начинается с `MIT License`, содержит `Elena Me`, `SiaPLC-AiStudio`, `siaplc.ru`.
4. **Пропускать каталоги:** `publish-debug`, `publish`, `bin`, `obj`, `.pio`, `temp`, `data`, `Projects`, `SiaPLC_OLD`, `SiaAiStudio_OLD_HISTORY`, `node_modules`, `.git`.
5. **Не считать ошибкой** отсутствие шапки в сгенерированных и сторонних файлах, если они перечислены в исключениях.
6. **Сообщение об ошибке** содержит путь и конкретное нарушение: `...: нет корректного поля license`, `...: нет MIT License` и т. п.
7. **Отчёт `/manifest`** пока считает только файлы с трафаретами (без JSON); проверка `license` выполняется в лицензионном шлюзе публикации. Расширение отчёта JSON — следующий шаг.

### 5.3. Критерий готовности

Публикация программы проходит, если:

- все авторские `.cs/.axaml/.js/.css/.html` имеют ровно одну новую шапку;
- все JSON в `Standards/` имеют новое поле `license`;
- в `Projects/` и служебных конфигах поля `license` нет;
- подвал окна и `README`/`docs` оформлены по разделу 3;
- SiaPublish не даёт ложных срабатываний на исторические и сгенерированные файлы.

---

## 6. Миграция со старого стиля

| Старое | Новое |
|---|---|
| `/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: siaplc.ru · MANIFEST-CODE-MIT */` | `/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */` |
| `<!-- MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: siaplc.ru · MANIFEST-XML-PROJECT -->` | `<!-- MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-XML-PROJECT -->` |
| `"license": "MIT"` в `widget.json` | полная строка из раздела 2.1 |
| нет `license` в паспортах/`Network.json`/`STANDARD.json` | добавить поле сразу после `format` |
| подвал: `SiaGlobe © 2026 · Сайт: siaplc.ru · Разработчик: Elena Me · vk.ru/siaplc · Лицензия: MIT` | `SiaPLC-AiStudio · SiaGlobe © 2026 · Сайт: https://siaplc.ru · Разработчик: Elena Me · https://vk.ru/siaplc · Лицензия: MIT` |

Миграция выполняется одной волной, после неё старые шапки считаются нарушением.

---

## 7. Чек-лист приёмки

- [ ] В каждом авторском файле первая строка — точный новый технический текст, без дублей.
- [ ] В `.csproj` — `MANIFEST-XML-PROJECT`, в коде — `MANIFEST-CODE-MIT`.
- [ ] Все JSON внутри `Standards/` содержат полное поле `license`.
- [ ] В `Projects/`, `local.json`, `ui.json`, `config.json`, `build.json` поля `license` нет.
- [ ] Подвал окна и `README`/`docs` оформлены по разделу 3.
- [ ] SiaPublish: новые проверки проходят, старые программы не ломаются.
- [ ] Исторические `SiaPLC_OLD`, `SiaAiStudio_OLD_HISTORY`, сторонние и сгенерированные файлы не затронуты.

---

## 8. Исключения

- `MANIFEST-CORE-PRIVATE` — закрытая инфраструктура (ядро, SiaPublish); стиль MIT к ней не применяется.
- `MANIFEST-DOC-AI` — служебные Markdown-черновики ИИ; авторская строка оформляется отдельно по правилу документа.
- `Projects/**` — рабочие проекты пользователя: их JSON-данные не лицензируются и не переписываются.
- `publish-debug`, `bin`, `obj`, `.pio`, `temp`, `data`, `SiaPLC_OLD`, `SiaAiStudio_OLD_HISTORY` — не сканируются и не изменяются.
