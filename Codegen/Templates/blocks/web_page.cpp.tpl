/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <WebServer.h>
#include <LittleFS.h>
#include <Preferences.h>
#include <ArduinoJson.h>

// Однозадачный Веб-сервер (кубик «Веб-сервер»): держит страницу и отдаёт
// значения по ключам. Кубики «Веб-табло», «Веб-индикатор» и «Веб-шкала»
// публикуют по своему ключу — страница читает их из /api/state.
// Переключатели и кнопки цепляются сюда же через attachSwitch.
//
// Один класс, две роли: экземпляр с портом поднимает сервер, экземпляр
// с ключом только публикует значение. Общий список значений — статический,
// поэтому роль-сервер видит всё, что положили кубики.
class WebPage {
 public:
  static const int kMaxFeeds = 24;
  static const int kMaxSwitches = 8;
  static const int kMaxWifi = 4;
  static const int kMaxSettings = 4;
  typedef String (*WifiStatusFn)(void*);
  typedef String (*SettingsReadFn)(void*);
  typedef bool (*SettingsSetFn)(void*, const String& field, const String& value);
  typedef bool (*SettingsResetFn)(void*);
  typedef String (*ProgramsReadFn)(void*);
  typedef String (*ProgramsCommandFn)(void*, const String& action, const String& body);
  typedef String (*RuntimeSettingsReadFn)();
  typedef String (*RuntimeSettingsCommandFn)(const String& action, const String& body);

  struct Feed {
    String key;
    String json;
  };

  // Роль «сервер»: страница и HTTP на порту. simPin — необязательный код запуска
  // симуляции человеком: пусто на учебном столе, задан на реальном объекте.
  explicit WebPage(int port, const char* simPin = "")
      : server_(port), port_(port), isServer_(true), simPin_(simPin ? simPin : "") {}

  // Роль «значение»: публикует по ключу, сервер не поднимает.
  explicit WebPage(const char* key) : server_(0), port_(0), isServer_(false), key_(key) {}

  void begin() {
    if (!isServer_) return;
    panelMounted_ = LittleFS.begin(true);
    server_.on("/", [this]() { handleRoot(); });
    server_.on("/api/state", [this]() { handleState(); });
    server_.on("/api/command", HTTP_POST, [this]() { handleCommand(); });
    // Панель, собранная генератором, зовёт те же данные по пути /hmi/… — это псевдонимы.
    server_.on("/hmi/api/state", [this]() { handleState(); });
    server_.on("/hmi/api/command", HTTP_POST, [this]() { handleCommand(); });
    server_.on("/api/signals", [this]() { handleSignals(); });
    server_.on("/hmi/api/signals", [this]() { handleSignals(); });
    // Симуляция: один флаг на всё ядро. Холодный старт всегда боевой (false).
    server_.on("/api/simulation", HTTP_POST, [this]() { handleSimulation(); });
    server_.on("/hmi/api/simulation", HTTP_POST, [this]() { handleSimulation(); });
    server_.on("/api/simulation", HTTP_GET, [this]() { handleSimulationState(); });
    server_.on("/hmi/api/simulation", HTTP_GET, [this]() { handleSimulationState(); });
    // Рецепты и очередь, затем общие настройки устройства. Чтение ничего не меняет;
    // запись — только POST с JSON, который проверяет сам поставщик данных.
    server_.on("/api/programs", HTTP_GET, [this]() { handleProgramsState(); });
    server_.on("/api/programs/state", HTTP_GET, [this]() { handleProgramsState(); });
    server_.on("/hmi/api/programs", HTTP_GET, [this]() { handleProgramsState(); });
    server_.on("/api/programs/save", HTTP_POST, [this]() { handleProgramsCommand("save"); });
    server_.on("/hmi/api/programs/save", HTTP_POST, [this]() { handleProgramsCommand("save"); });
    server_.on("/api/programs/select", HTTP_POST, [this]() { handleProgramsCommand("select"); });
    server_.on("/hmi/api/programs/select", HTTP_POST, [this]() { handleProgramsCommand("select"); });
    server_.on("/api/programs/queue", HTTP_POST, [this]() { handleProgramsCommand("queue"); });
    server_.on("/hmi/api/programs/queue", HTTP_POST, [this]() { handleProgramsCommand("queue"); });
    server_.on("/api/programs/reset", HTTP_POST, [this]() { handleProgramsCommand("reset"); });
    server_.on("/hmi/api/programs/reset", HTTP_POST, [this]() { handleProgramsCommand("reset"); });
    server_.on("/api/settings", HTTP_GET, [this]() { handleRuntimeSettingsState(); });
    server_.on("/hmi/api/settings", HTTP_GET, [this]() { handleRuntimeSettingsState(); });
    server_.on("/api/settings/save", HTTP_POST, [this]() { handleRuntimeSettingsCommand("save"); });
    server_.on("/hmi/api/settings/save", HTTP_POST, [this]() { handleRuntimeSettingsCommand("save"); });
    server_.on("/api/settings/reset", HTTP_POST, [this]() { handleRuntimeSettingsCommand("reset"); });
    server_.on("/hmi/api/settings/reset", HTTP_POST, [this]() { handleRuntimeSettingsCommand("reset"); });
    // Браузер всегда просит /favicon.ico: отвечаем 204 без обращения к LittleFS,
    // иначе ESP-IDF пишет в журнал ошибку vfs_api «favicon.ico does not exist».
    server_.on("/favicon.ico", HTTP_GET, [this]() { server_.send(204); });
    server_.serveStatic("/", LittleFS, "/");
    server_.begin();
    Serial.printf("Веб-сервер: страница на порту %d\n", port_);
  }

  void update(uint32_t now) {
    if (isServer_) server_.handleClient();
    // Сохранили сеть — перезагружаемся, чтобы подняться уже в ней.
    if (restartAt_ != 0 && (int32_t)(now - restartAt_) >= 0) {
      delay(50);
      ESP.restart();
    }
  }

  // Публикация значения по ключу кубика.
  void setNumber(float value) { publishNumber(key_, value); }
  void setBool(bool value) { publishRaw(key_, value ? "true" : "false"); }
  void setText(const String& value) { publishRaw(key_, quote(value)); }
  // Мощность: нагрев включён — 100 %, выключен — 0 %. Полоска на панели живая.
  void setPercent(bool active) { publishNumber(key_, active ? 100.0f : 0.0f); }

  // Переключатели схемы: панель дёргает их командой websw_toggle.
  void attachSwitch(const char* key, void* ctx, void (*toggle)(void*), bool (*value)(void*),
                    void (*pulse)(void*) = nullptr) {
    if (switchCount_ >= kMaxSwitches) return;
    switchKeys_[switchCount_] = key;
    switchCtx_[switchCount_] = ctx;
    switchToggle_[switchCount_] = toggle;
    switchValue_[switchCount_] = value;
    switchPulse_[switchCount_] = pulse;
    switchCount_++;
  }

  bool switchState(int index) const {
    return index >= 0 && index < switchCount_ && switchValue_[index]
        ? switchValue_[index](switchCtx_[index]) : false;
  }

  int switchCount() const { return switchCount_; }

  // Числовые органы панели: слайдер и ввод числа. Панель шлёт webslider_setNumber.
  void attachNumber(const char* key, void* ctx, void (*setter)(void*, float), float (*value)(void*)) {
    if (numberCount_ >= kMaxSwitches) return;
    numberKeys_[numberCount_] = key;
    numberCtx_[numberCount_] = ctx;
    numberSet_[numberCount_] = setter;
    numberValue_[numberCount_] = value;
    numberCount_++;
  }

  float numberState(int index) const {
    return index >= 0 && index < numberCount_ && numberValue_[index]
        ? numberValue_[index](numberCtx_[index]) : NAN;
  }

  // Живой монитор на холсте: генератор отдаёт функцию со значениями выходов блоков.
  void attachSignals(String (*fn)()) { signalsFn_ = fn; }

  // Журнал событий: генератор отдаёт функцию с массивом записей для панели.
  void attachLog(String (*fn)()) { logFn_ = fn; }

  // Wi-Fi: ключ блока сети и функция состояния (SSID, AP, IP) для страницы.
  void attachWifi(const char* key, void* ctx, WifiStatusFn status) {
    if (wifiCount_ >= kMaxWifi) return;
    wifiKeys_[wifiCount_] = key;
    wifiCtx_[wifiCount_] = ctx;
    wifiStatus_[wifiCount_] = status;
    wifiCount_++;
  }

  bool wifiAllowed(const String& key) const {
    if (wifiCount_ == 0) return false;
    for (int i = 0; i < wifiCount_; i++) {
      if (key == wifiKeys_[i]) return true;
    }
    return false;
  }

  // Настройки блока (например, часов): страница читает их из /api/state под
  // ключом блока и меняет командами settings.set / settings.reset.
  void attachSettings(const char* key, void* ctx, SettingsReadFn read,
                      SettingsSetFn set, SettingsResetFn reset) {
    if (settingsCount_ >= kMaxSettings) return;
    settingsKeys_[settingsCount_] = key;
    settingsCtx_[settingsCount_] = ctx;
    settingsRead_[settingsCount_] = read;
    settingsSet_[settingsCount_] = set;
    settingsReset_[settingsCount_] = reset;
    settingsCount_++;
  }

  // Рецепты и очередь: один поставщик на устройство. Он сам хранит данные в NVS.
  void attachPrograms(void* ctx, ProgramsReadFn read, ProgramsCommandFn command) {
    programsCtx_ = ctx;
    programsRead_ = read;
    programsCommand_ = command;
  }

  // Настройки устройства (α фильтра, калибровка, гистерезис, импульс, защита…):
  // один поставщик, который читает/пишет плоские теги из device-settings.json.
  void attachRuntimeSettings(RuntimeSettingsReadFn read, RuntimeSettingsCommandFn command) {
    runtimeSettingsRead_ = read;
    runtimeSettingsCommand_ = command;
  }

  void handleProgramsState() {
    if (!programsRead_) {
      server_.send(404, "application/json; charset=utf-8",
                   "{\"ok\":false,\"error\":\"programs unavailable\"}");
      return;
    }
    server_.send(200, "application/json; charset=utf-8", programsRead_(programsCtx_));
  }

  void handleProgramsCommand(const char* action) {
    if (!programsCommand_) {
      server_.send(404, "application/json; charset=utf-8",
                   "{\"ok\":false,\"error\":\"programs unavailable\"}");
      return;
    }
    String body = server_.hasArg("plain") ? server_.arg("plain") : String();
    server_.send(200, "application/json; charset=utf-8",
                 programsCommand_(programsCtx_, String(action), body));
  }

  void handleRuntimeSettingsState() {
    if (!runtimeSettingsRead_) {
      server_.send(404, "application/json; charset=utf-8",
                   "{\"ok\":false,\"error\":\"settings unavailable\"}");
      return;
    }
    String reply = "{\"ok\":true,\"settings\":";
    reply += runtimeSettingsRead_();
    reply += "}";
    server_.send(200, "application/json; charset=utf-8", reply);
  }

  void handleRuntimeSettingsCommand(const char* action) {
    if (!runtimeSettingsCommand_) {
      server_.send(404, "application/json; charset=utf-8",
                   "{\"ok\":false,\"error\":\"settings unavailable\"}");
      return;
    }
    String body = server_.hasArg("plain") ? server_.arg("plain") : String();
    server_.send(200, "application/json; charset=utf-8",
                 runtimeSettingsCommand_(String(action), body));
  }

  void handleSignals() {
    String json = signalsFn_ ? signalsFn_() : String("{}");
    // Флаг симуляции — часть сигналов: по нему холст и панель включают прозрачность.
    if (json.length() > 1 && json[0] == '{') {
      json = "{\"sim\":" + String(sim_ ? "true" : "false") + "," + json.substring(1);
    }
    server_.send(200, "application/json; charset=utf-8", json);
  }

  void handleSimulationState() {
    String reply = "{\"ok\":true,\"sim\":";
    reply += sim_ ? "true" : "false";
    reply += "}";
    server_.send(200, "application/json; charset=utf-8", reply);
  }

  // Запуск/остановка симуляции. source=ai — доверенный контур (без PIN);
  // source=human — только после барьеров на странице, при заданном simPin нужен код.
  void handleSimulation() {
    String on = server_.arg("on");
    String source = server_.arg("source");
    String pin = server_.arg("pin");
    bool want = !(on == "0" || on == "false" || on == "off");

    if (want && source != "ai" && simPin_.length() > 0 && pin != simPin_) {
      server_.send(403, "application/json; charset=utf-8",
                   "{\"ok\":false,\"error\":\"pin\",\"sim\":false}");
      return;
    }

    sim_ = want;
    Serial.printf("Симуляция: %s (source=%s)\n", sim_ ? "ON" : "OFF", source.c_str());
    String reply = "{\"ok\":true,\"sim\":";
    reply += sim_ ? "true" : "false";
    reply += "}";
    server_.send(200, "application/json; charset=utf-8", reply);
  }

  // --- общий список значений ---
  static void publishRaw(const String& key, const String& json) {
    if (key.length() == 0) return;
    for (int i = 0; i < feedCount_; i++) {
      if (feeds_[i].key == key) {
        feeds_[i].json = json;
        return;
      }
    }
    if (feedCount_ >= kMaxFeeds) return;
    feeds_[feedCount_].key = key;
    feeds_[feedCount_].json = json;
    feedCount_++;
  }

  static void publishNumber(const String& key, float value) {
    publishRaw(key, isnan(value) ? String("null") : String(value, 3));
  }

 private:
  static String quote(const String& value) {
    String out = "\"";
    for (size_t i = 0; i < value.length(); i++) {
      char c = value[i];
      if (c == '"' || c == '\\') out += '\\';
      out += c;
    }
    out += "\"";
    return out;
  }

  void handleRoot() {
    if (panelMounted_ && LittleFS.exists("/index.html")) {
      File page = LittleFS.open("/index.html", "r");
      if (page) {
        server_.streamFile(page, "text/html; charset=utf-8");
        page.close();
        return;
      }
    }
    server_.send(200, "text/html; charset=utf-8",
                 "<!doctype html><meta charset=utf-8><title>SiaPLC</title>"
                 "<p>Страница панели не загружена. Соберите панель и прошейте образ данных.</p>");
  }

  void handleState() {
    String json = "{";
    bool first = true;
    // sim — первым полем: страница и холст сразу знают, включён ли режим.
    json += "\"sim\":";
    json += sim_ ? "true" : "false";
    first = false;
    // Версия и момент компиляции прошивки: их читает стандартный виджет
    // «Версия прошивки» и любой внешний диагностический клиент /api/state.
    json += ",\"firmwareVersion\":\"" + String(FBD_FIRMWARE_VERSION) + "\"";
    json += ",\"firmwareBuildDate\":\"" + String(FBD_FIRMWARE_BUILD_DATE) + "\"";
    json += ",\"firmwareBuildTime\":\"" + String(FBD_FIRMWARE_BUILD_TIME) + "\"";
    for (int i = 0; i < feedCount_; i++) {
      if (!first) json += ",";
      first = false;
      json += "\"" + feeds_[i].key + "\":" + feeds_[i].json;
    }
    for (int i = 0; i < switchCount_; i++) {
      if (!first) json += ",";
      first = false;
      json += "\"" + String(switchKeys_[i]) + "\":" + (switchState(i) ? "true" : "false");
    }
    for (int i = 0; i < numberCount_; i++) {
      if (!first) json += ",";
      first = false;
      float v = numberState(i);
      json += "\"" + String(numberKeys_[i]) + "\":" + (isnan(v) ? String("null") : String(v, 3));
    }
    for (int i = 0; i < wifiCount_; i++) {
      if (!first) json += ",";
      first = false;
      json += "\"" + String(wifiKeys_[i]) + "\":";
      json += wifiStatus_[i] ? wifiStatus_[i](wifiCtx_[i]) : String("{}");
    }
    for (int i = 0; i < settingsCount_; i++) {
      if (!first) json += ",";
      first = false;
      json += "\"" + String(settingsKeys_[i]) + "\":";
      json += settingsRead_[i] ? settingsRead_[i](settingsCtx_[i]) : String("{}");
    }
    // Журнал событий — массивом под ключом log: списку на панели больше ничего не нужно.
    if (logFn_) {
      if (!first) json += ",";
      first = false;
      json += "\"log\":" + logFn_();
    }
    if (programsRead_) {
      if (!first) json += ",";
      first = false;
      json += "\"programsData\":" + programsRead_(programsCtx_);
    }
    if (runtimeSettingsRead_) {
      if (!first) json += ",";
      first = false;
      json += "\"settings\":" + runtimeSettingsRead_();
    }
    json += "}";
    server_.send(200, "application/json; charset=utf-8", json);
  }

  void handleCommand() {
    String action = server_.arg("action");
    bool ok = true;
    if (action == "set" || action == "pulse") {
      // ЕДИНЫЙ КОНТРАКТ: {"action":"set","key":"...","value":...} и {"action":"pulse","key":"..."}.
      // Ключ ищется среди переключателей, затем среди чисел; старые действия ниже — алиасы.
      String key = server_.arg("key");
      bool isPulse = action == "pulse";
      bool done = false;
      for (int i = 0; i < switchCount_ && !done; i++) {
        if (key.length() == 0 || key != switchKeys_[i]) { continue; }
        if (isPulse) {
          if (switchPulse_[i]) { switchPulse_[i](switchCtx_[i]); }
          done = true;
        } else {
          String raw = server_.arg("value");
          bool want = raw == "1" || raw == "true" || raw == "on";
          if (switchState(i) != want && switchToggle_[i]) { switchToggle_[i](switchCtx_[i]); }
          done = true;
        }
      }
      for (int i = 0; i < numberCount_ && !done && !isPulse; i++) {
        if (key.length() == 0 || key != numberKeys_[i]) { continue; }
        if (numberSet_[i]) {
          numberSet_[i](numberCtx_[i], server_.arg("value").toFloat());
          done = true;
        }
      }
      if (!done) { ok = false; }
    } else if (action == "websw_toggle") {
      String key = server_.arg("key");
      int index = -1;
      for (int i = 0; i < switchCount_; i++) {
        if (key.length() == 0 || key == switchKeys_[i]) { index = i; break; }
      }
      if (index >= 0 && switchToggle_[index]) {
        switchToggle_[index](switchCtx_[index]);
      } else {
        ok = false;
      }
    } else if (action == "websw_pulse") {
      String key = server_.arg("key");
      int index = -1;
      for (int i = 0; i < switchCount_; i++) {
        if (key.length() > 0 && key == switchKeys_[i]) { index = i; break; }
      }
      if (index >= 0 && switchPulse_[index]) {
        switchPulse_[index](switchCtx_[index]);
      } else {
        ok = false;
      }
    } else if (action == "webslider_setNumber" || action == "webnum_set") {
      String key = server_.arg("key");
      float value = server_.arg("value").toFloat();
      int index = -1;
      bool allowEmpty = action == "webnum_set";
      for (int i = 0; i < numberCount_; i++) {
        if ((allowEmpty && key.length() == 0) || (key.length() > 0 && key == numberKeys_[i])) { index = i; break; }
      }
      if (index >= 0 && numberSet_[index]) {
        numberSet_[index](numberCtx_[index], value);
      } else {
        ok = false;
      }
    } else if (action == "setpoint" || action == "bench.temperature") {
      // Совместимость с панелью, собранной генератором: она зовёт числа по смыслу.
      float value = server_.arg("value").toFloat();
      String wanted = action == "bench.temperature" ? String("benchTemp") : String("setpoint");
      int index = -1;
      for (int i = 0; i < numberCount_; i++) {
        if (wanted == numberKeys_[i]) { index = i; break; }
      }
      // Точного ключа нет — берём первый числовой орган, чтобы пульт не молчал.
      if (index < 0 && numberCount_ > 0) index = 0;
      if (index >= 0 && numberSet_[index]) numberSet_[index](numberCtx_[index], value);
      else ok = false;
    } else if (action == "bench.set" || action == "bench.fault") {
      // Совместимость: стенд и обрыв датчика — это переключатели схемы.
      int index = -1;
      for (int i = 0; i < switchCount_; i++) {
        String wanted = action == "bench.set" ? String("bench") : String("fault");
        if (wanted == switchKeys_[i]) { index = i; break; }
      }
      if (index >= 0 && switchToggle_[index]) switchToggle_[index](switchCtx_[index]);
      else ok = false;
    } else if (action == "wifi.save") {
      // Сеть вводит человек на странице: кладём в память платы и перезагружаемся.
      // Принимаем только ключ блока WiFi STA/AP, который есть в схеме.
      String key = server_.arg("key");
      if (!wifiAllowed(key)) {
        ok = false;
      } else {
        String ssid = server_.arg("ssid");
        String pass = server_.arg("pass");
        if (ssid.length() == 0) {
          ok = false;
        } else {
          Preferences prefs;
          if (prefs.begin("fbd-wifi", false)) {
            const String previousSsid = prefs.isKey("ssid") ? prefs.getString("ssid", "") : String();
            const String previousPass = prefs.isKey("pass") ? prefs.getString("pass", "") : String();
            const String previousOrigin = prefs.isKey("origin") ? prefs.getString("origin", "") : String();
            const size_t ssidBytes = prefs.putString("ssid", ssid);
            size_t passBytes = 0;
            size_t originBytes = 0;
            if (ssidBytes > 0) { passBytes = prefs.putString("pass", pass); }
            if (ssidBytes > 0 && passBytes > 0) { originBytes = prefs.putString("origin", "user"); }

            const bool saved = ssidBytes > 0 && passBytes > 0 && originBytes > 0;
            if (saved) {
              Serial.println("Сеть: пользовательское переопределение сохранено в NVS, перезагрузка");
              restartAt_ = millis() + 900;
            } else {
              // Не оставляем пару SSID/пароль в промежуточном состоянии.
              if (previousSsid.length() > 0) {
                prefs.putString("ssid", previousSsid);
                prefs.putString("pass", previousPass);
              } else {
                prefs.remove("ssid");
                prefs.remove("pass");
              }
              if (previousOrigin.length() > 0) prefs.putString("origin", previousOrigin);
              else prefs.remove("origin");
              ok = false;
              Serial.println(ssidBytes == 0
                  ? "Wi-Fi: NVS не записал ключ ssid"
                  : (passBytes == 0 ? "Wi-Fi: NVS не записал ключ pass"
                                    : "Wi-Fi: NVS не записал маркер origin"));
            }
            prefs.end();
          } else {
            ok = false;
          }
        }
      }
    } else if (action == "wifi.forget") {
      // Забыть сеть: только по ключу блока WiFi STA/AP из схемы.
      String key = server_.arg("key");
      if (!wifiAllowed(key)) {
        ok = false;
      } else {
        Preferences prefs;
        if (prefs.begin("fbd-wifi", false)) {
          const bool ssidRemoved = !prefs.isKey("ssid") || prefs.remove("ssid");
          const bool passRemoved = !prefs.isKey("pass") || prefs.remove("pass");
          const bool originRemoved = !prefs.isKey("origin") || prefs.remove("origin");
          prefs.end();
          if (ssidRemoved && passRemoved && originRemoved) {
            Serial.println("Сеть: пользовательское переопределение забыто; используется сеть проекта");
            restartAt_ = millis() + 900;
          } else {
            ok = false;
            Serial.println("Wi-Fi: NVS не смог удалить все ключи переопределения");
          }
        } else {
          ok = false;
        }
      }
    } else if (action == "settings.set") {
      String key = server_.arg("key");
      String field = server_.arg("field");
      String value = server_.arg("value");
      int index = -1;
      for (int i = 0; i < settingsCount_; i++) {
        if (key.length() > 0 && key == settingsKeys_[i]) { index = i; break; }
      }
      if (index >= 0 && field.length() > 0 && settingsSet_[index]) {
        ok = settingsSet_[index](settingsCtx_[index], field, value);
      } else {
        ok = false;
      }
    } else if (action == "settings.reset") {
      String key = server_.arg("key");
      int index = -1;
      for (int i = 0; i < settingsCount_; i++) {
        if (key.length() > 0 && key == settingsKeys_[i]) { index = i; break; }
      }
      if (index >= 0 && settingsReset_[index]) {
        ok = settingsReset_[index](settingsCtx_[index]);
      } else {
        ok = false;
      }
    } else if (action == "settings.save") {
      // Штатный виджет HMI-Mini «Настройки (поля)» (hmi_settings) присылает
      // action=settings.save и JSON изменённых значений в аргументе values.
      // Это тот же контракт, что у POST /api/settings/save {values: {...}}.
      String values = server_.arg("values");
      if (!runtimeSettingsCommand_ || values.length() == 0) {
        ok = false;
      } else {
        String result = runtimeSettingsCommand_(String("save"), values);
        ok = result.indexOf("\"ok\":true") >= 0;
      }
    } else {
      ok = false;
    }
    String reply = "{\"ok\":";
    reply += ok ? "true" : "false";
    reply += ",\"action\":\"" + action + "\"}";
    server_.send(200, "application/json; charset=utf-8", reply);
  }

  WebServer server_;
  int port_ = 0;
  bool isServer_ = false;
  String key_;
  // Симуляция: всегда false после холодного старта — плата поднимается боевой.
  bool sim_ = false;
  String simPin_;
  bool panelMounted_ = false;
  uint32_t restartAt_ = 0;
  String (*signalsFn_)() = nullptr;
  String (*logFn_)() = nullptr;
  void* programsCtx_ = nullptr;
  ProgramsReadFn programsRead_ = nullptr;
  ProgramsCommandFn programsCommand_ = nullptr;
  RuntimeSettingsReadFn runtimeSettingsRead_ = nullptr;
  RuntimeSettingsCommandFn runtimeSettingsCommand_ = nullptr;

  const char* switchKeys_[kMaxSwitches] = {};
  void* switchCtx_[kMaxSwitches] = {};
  void (*switchToggle_[kMaxSwitches])(void*) = {};
  bool (*switchValue_[kMaxSwitches])(void*) = {};
  void (*switchPulse_[kMaxSwitches])(void*) = {};
  int switchCount_ = 0;

  const char* numberKeys_[kMaxSwitches] = {};
  void* numberCtx_[kMaxSwitches] = {};
  void (*numberSet_[kMaxSwitches])(void*, float) = {};
  float (*numberValue_[kMaxSwitches])(void*) = {};
  int numberCount_ = 0;

  const char* wifiKeys_[kMaxWifi] = {};
  void* wifiCtx_[kMaxWifi] = {};
  WifiStatusFn wifiStatus_[kMaxWifi] = {};
  int wifiCount_ = 0;

  const char* settingsKeys_[kMaxSettings] = {};
  void* settingsCtx_[kMaxSettings] = {};
  SettingsReadFn settingsRead_[kMaxSettings] = {};
  SettingsSetFn settingsSet_[kMaxSettings] = {};
  SettingsResetFn settingsReset_[kMaxSettings] = {};
  int settingsCount_ = 0;

  static Feed feeds_[kMaxFeeds];
  static int feedCount_;
};

WebPage::Feed WebPage::feeds_[WebPage::kMaxFeeds];
int WebPage::feedCount_ = 0;
