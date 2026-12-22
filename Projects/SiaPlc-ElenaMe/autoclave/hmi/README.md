# HMI «Автоклав»

Файлы сгенерированы SiaPLC-AiStudio из `project.ir.json` кейса `autoclave`.
Это реальный HTML/CSS/JS, а не макет Avalonia.

| Файл | Назначение |
|---|---|
| `panel.html` | оболочка панели оператора |
| `operator.css` | оформление, телефон и планшет |
| `operator.js` | строит интерфейс из `operator.json` и опрашивает API |
| `operator.json` | описание виджетов, страниц, таблицы, пресетов, настроек и СТЕНД-датчиков |
| `hmi.manifest.json` | SHA-256 файлов на момент генерации |

API демо-сервера Studio:

```text
GET  /hmi/api/state
POST /hmi/api/command   {"action":"start"}
```

На ESP32-S3 те же `panel.html`, `operator.css`, `operator.js` и
`operator.json` встраиваются в прошивку и отдаются с корня `/`.
Относительные пути (`api/state`) работают и в Studio, и на плате.

На плате в разделе «Настройки» доступен **Стендовый режим**: он
подменяет только чтение датчиков, не отключает защиты и не
сохраняется в NVS. В демо-сервере Studio этот блок скрыт.