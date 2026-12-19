#!/usr/bin/env python3
"""Аудит переводов SiaPLC-FBD-Mini: какие русские строки окон не покрыты словарями.

Русский — эталон: строки берутся из кода окон и китов, а перевод ищется
в web/lang/en.json и zh.json (раздел phrases). Журнальные строки (SessionLog, Log)
и обрывки склейки (« · паспортов ») не считаются интерфейсом.

Код выхода = число непереведённых строк (не больше 250), 0 — всё покрыто.
Ключ --json печатает машиночитаемый отчёт.
"""

import argparse
import json
import os
import re
import sys

APP = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
KITS = os.path.normpath(os.path.join(APP, "..", "..", "SiaKitsLab", "Kits"))
LANG_DIR = os.path.join(APP, "web", "lang")

# Строки, которые видит только журнал или лог, — не интерфейс.
LOG_CALL = re.compile(r"(SessionLog\.|Log\.Write|Log\.System|Console\.)")
# Куски длинных фраз, склеенных из нескольких строк: переводятся целиком,
# поэтому по отдельности их не ищем (список проверен глазами).
FRAGMENTS = {
    "Программа держит их копии в папке libs рядом с собой.",
    "а у качающейся библиотеки в списке справа видна своя полоска.",
    "дальше компилятор читает её с диска, и сеть для сборки больше не нужна.",
    " символов сборка падает с «CreateProcess: No such file or directory». ",
    "шт., SHA-256 совпали. Изменяемый кэш и настройки пропущены.",
    "Паспорт каждого блока объявляет внешние библиотеки — драйвер датчика, экрана, реле. ",
}
CYRILLIC = re.compile(r"[а-яё]", re.IGNORECASE)
QUOTED = re.compile(r'"((?:[^"\\]|\\.){2,160})"')
XAML_TEXT = re.compile(r'Text="([^"]{2,160})"')
# Полноценная фраза: начинается с буквы или открывающей кавычки, а не с обрывка.
WHOLE = re.compile(r"^[«\"A-Za-zА-Яа-яЁё]")
TAIL = re.compile(r"[.!?…»\"]$")

SOURCES = [
    (os.path.join(APP, "Views"), (".cs", ".axaml")),
    (os.path.join(KITS, "SiaSettingsKit"), (".cs", ".axaml")),
    (os.path.join(KITS, "SiaChromeKit"), (".cs", ".axaml")),
]


def load_phrases(code):
    path = os.path.join(LANG_DIR, code + ".json")
    try:
        with open(path, encoding="utf-8") as handle:
            return json.load(handle).get("phrases", {})
    except (OSError, ValueError):
        return {}


def looks_like_ui(value):
    text = value.strip()
    if text in FRAGMENTS:
        return False
    if len(text) < 4 or not CYRILLIC.search(text):
        return False
    if not WHOLE.match(text):
        return False
    if "\\" in text or "/" in text or "http" in text or ".json" in text or ".png" in text:
        return False
    if text.startswith(("cmd:", "board-", "sim:")):
        return False
    return bool(TAIL.search(text))


def strings_in(path):
    found = set()
    if path.endswith(".axaml"):
        try:
            with open(path, encoding="utf-8", errors="replace") as handle:
                source = handle.read()
        except OSError:
            return found
        for match in XAML_TEXT.finditer(source):
            if looks_like_ui(match.group(1)):
                found.add(match.group(1))
        return found

    try:
        with open(path, encoding="utf-8", errors="replace") as handle:
            lines = handle.readlines()
    except OSError:
        return found

    for line in lines:
        if LOG_CALL.search(line):
            continue
        # Кусок склейки («… реле. » + "…" +) — не фраза: её переводят целиком.
        stripped = line.strip()
        if stripped.endswith("+") or stripped.startswith("+"):
            continue
        for match in QUOTED.finditer(line):
            if looks_like_ui(match.group(1)):
                found.add(match.group(1))
    return found


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--json", action="store_true")
    parser.add_argument("--lang", default="en")
    args = parser.parse_args()

    phrases = load_phrases(args.lang)
    report = {}
    for root, extensions in SOURCES:
        if not os.path.isdir(root):
            continue
        for folder, _, files in os.walk(root):
            for name in files:
                if not name.endswith(extensions):
                    continue
                path = os.path.join(folder, name)
                values = strings_in(path)
                missing = sorted(value for value in values if value not in phrases)
                if missing:
                    report[os.path.relpath(path, APP)] = missing

    total = sum(len(values) for values in report.values())
    if args.json:
        print(json.dumps({"lang": args.lang, "total_missing": total, "files": report},
                         ensure_ascii=False, indent=2))
    else:
        print(f"язык {args.lang}: не переведено {total} строк в {len(report)} файлах")
        for name, values in sorted(report.items(), key=lambda row: len(row[1]), reverse=True):
            print(f"\n{name}: {len(values)}")
            for value in values[:10]:
                print("   -", value[:100])

    return min(total, 250)


if __name__ == "__main__":
    sys.exit(main())
