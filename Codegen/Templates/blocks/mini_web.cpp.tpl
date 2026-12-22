/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <WebServer.h>
#include <Preferences.h>
#include <LittleFS.h>
#include <time.h>

struct AlarmDef {
  String name;
  bool enabled;
  int minutes;
  int days;
  float target;
  int duration;
};

@@ALARMS_CPP@@

class MiniWeb {
 public:
  // Уставка по умолчанию приходит из схемы (параметр setpoint паспорта).
  // Сохранённое значение в NVS важнее: его читает begin().
  explicit MiniWeb(int port, float setpoint) : server_(port), setpoint_(setpoint) {}

  void begin() {
    prefs_.begin("fbd-mini", false);
    loadAlarms();
    bench_ = prefs_.getBool("bench", bench_);
    threshold_ = prefs_.getFloat("threshold", threshold_);
    period_ = prefs_.getInt("period", period_);
    setpoint_ = prefs_.getFloat("setpoint", setpoint_);

    // Панель оператора лежит в LittleFS (папка data → образ uploadfs).
    // Если раздела нет, остаётся встроенная страница PAGE — устройство работает всё равно.
    panelMounted_ = LittleFS.begin(true);
    if (panelMounted_ && LittleFS.exists("/index.html")) {
      Serial.println("Панель: LittleFS смонтирована, /index.html найден");
    } else {
      Serial.println("Панель: LittleFS без index.html — отдаю встроенную страницу");
    }

    server_.on("/", [this]() { handleRoot(); });
    server_.on("/api/state", [this]() { handleState(); });
    server_.on("/api/command", HTTP_POST, [this]() { handleCommand(); });
    server_.on("/api/signals", [this]() { handleSignals(); });
    server_.on("/settings", HTTP_POST, [this]() { handleSettings(); });
    server_.on("/bench", HTTP_POST, [this]() { handleBench(); });
    server_.on("/alarms", HTTP_POST, [this]() { handleAlarms(); });
    server_.serveStatic("/", LittleFS, "/");
    server_.begin();
    Serial.println("Веб-сервер запущен на порту 80");
  }

  void update(uint32_t now) {
    // Команда стенда живёт один скан: была команда — выход benchTemperature()
    // отдаёт число, нет команды — NAN («значения нет»). Иначе имитатор получал бы
    // одно и то же число каждым сканом и его модель не двигалась бы.
    benchTempFresh_ = benchTempPending_;
    benchTempPending_ = false;
    server_.handleClient();
    if (now - lastAlarmCheck_ < 1000) {
      return;
    }
    lastAlarmCheck_ = now;
    time_t epoch = time(nullptr);
    struct tm current;
    if (!localtime_r(&epoch, &current) || current.tm_year < 120) {
      activeAlarm_ = -1;
      return;
    }
    int dayMask = 1 << ((current.tm_wday + 6) % 7);
    int minuteOfDay = current.tm_hour * 60 + current.tm_min;
    activeAlarm_ = -1;
    for (int i = 0; i < alarmCount_; i++) {
      const AlarmDef& alarm = alarms_[i];
      if (!alarm.enabled || (alarm.days & dayMask) == 0) {
        continue;
      }
      int end = alarm.minutes + alarm.duration;
      bool active = end <= 1440
          ? (minuteOfDay >= alarm.minutes && minuteOfDay < end)
          : (minuteOfDay >= alarm.minutes || minuteOfDay < (end - 1440));
      if (active) {
        activeAlarm_ = i;
        break;
      }
    }
  }

  void setTemperature(float value) { temperature_ = value; }
  void setTime(String value) { time_ = value; }
  void setConnected(bool value) { connected_ = value; }
  void setIp(String value) { ip_ = value; }
  void setSsid(String value) { ssid_ = value; }
  // Для панели: нагрев, мощность и уставка (могут не вызываться — тогда остаются нули).
  void setHeater(bool value) { heater_ = value; power_ = value ? 1.0f : 0.0f; }
  void setPower(float value) { power_ = value < 0 ? 0 : (value > 1 ? 1 : value); }
  void setSetpoint(float value) { setpoint_ = value; }
  float setpoint() const { return setpoint_; }

  // Переключатели схемы (hmi.web_switch): панель дёргает их командой websw_toggle.
  // Живой монитор на холсте: генератор передаёт функцию со значениями выходов блоков.
  void attachSignals(String (*fn)()) { signalsFn_ = fn; }
  void handleSignals() {
    String json = signalsFn_ ? signalsFn_() : String("{}");
    server_.send(200, "application/json; charset=utf-8", json);
  }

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
  // Числа панели: поле ввода и слайдер. Ключ тот же, что в свойствах виджета.
  void attachNumber(const char* key, void* ctx, void (*set)(void*, float),
                    float (*value)(void*)) {
    if (numberCount_ >= kMaxNumbers) return;
    numberKeys_[numberCount_] = key;
    numberCtx_[numberCount_] = ctx;
    numberSet_[numberCount_] = set;
    numberValue_[numberCount_] = value;
    numberCount_++;
  }
  float numberState(int index) const {
    return index >= 0 && index < numberCount_ && numberValue_[index]
        ? numberValue_[index](numberCtx_[index]) : 0.0f;
  }
  int numberCount() const { return numberCount_; }
  bool switchState(int index) const {
    return index >= 0 && index < switchCount_ && switchValue_[index]
        ? switchValue_[index](switchCtx_[index]) : false;
  }
  int switchCount() const { return switchCount_; }
  // Команда температуры стенда: значение отдаётся только в скан после команды,
  // в остальное время NAN. Последнее значение хранится отдельно (benchTemperature_)
  // и уходит в /api/state для самого виджета стенда.
  float benchTemperature() const { return benchTempFresh_ ? benchTemperature_ : NAN; }
  bool benchFault() const { return benchFault_; }

  void handleRoot() {
    // Панель из LittleFS — то, что собрал HmiGenerator (index.html, panel.json, widgets/).
    if (panelMounted_ && LittleFS.exists("/index.html")) {
      File page = LittleFS.open("/index.html", "r");
      if (page) {
        server_.streamFile(page, "text/html; charset=utf-8");
        page.close();
        return;
      }
    }
    server_.send_P(200, "text/html; charset=utf-8", PAGE);
  }

  // Команды панели: строкой запроса (?action=...&key=value), без JSON-парсера.
  void handleCommand() {
    String action = server_.arg("action");
    bool ok = true;

    if (action == "bench.set") {
      bench_ = server_.hasArg("enabled") ? server_.arg("enabled") == "1" : !bench_;
      prefs_.putBool("bench", bench_);
      Serial.printf("Стенд: %s\n", bench_ ? "включён" : "выключен");
    } else if (action == "bench.temperature") {
      benchTemperature_ = server_.arg("value").toFloat();
      benchTemperatureSet_ = true;
      // Новая команда — новый скан с числом, даже если число то же самое.
      benchTempPending_ = true;
      Serial.printf("Стенд: температура %.1f\n", benchTemperature_);
    } else if (action == "bench.fault") {
      benchFault_ = server_.arg("enabled") == "1";
      Serial.printf("Стенд: обрыв датчика %s\n", benchFault_ ? "вкл" : "выкл");
    
    } else if (action == "set" || action == "pulse") {
      // ЕДИНЫЙ КОНТРАКТ: {"action":"set","key":"...","value":...} и
      // {"action":"pulse","key":"..."}. Ищем ключ сначала среди переключателей,
      // потом среди чисел. Старые действия ниже остаются алиасами.
      String key = server_.arg("key");
      bool done = false;
      bool isPulse = action == "pulse";
      for (int i = 0; i < switchCount_ && !done; i++) {
        if (key.length() == 0 || key != switchKeys_[i]) { continue; }
        if (isPulse) {
          if (switchPulse_[i]) { switchPulse_[i](switchCtx_[i]); done = true; }
        } else {
          String raw = server_.arg("value");
          bool want = raw == "1" || raw == "true" || raw == "on";
          if (switchState(i) != want && switchToggle_[i]) { switchToggle_[i](switchCtx_[i]); }
          done = true;
        }
      }
      for (int i = 0; i < numberCount_ && !done; i++) {
        if (key.length() == 0 || key != numberKeys_[i]) { continue; }
        if (!isPulse && numberSet_[i]) {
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
        Serial.printf("Переключатель %s: %s\n", switchKeys_[index], switchState(index) ? "вкл" : "выкл");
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
        Serial.printf("Импульс %s\n", switchKeys_[index]);
      } else {
        ok = false;
      }
    } else if (action == "setpoint") {
      setpoint_ = server_.arg("value").toFloat();
      prefs_.putFloat("setpoint", setpoint_);
      Serial.printf("Уставка: %.1f\n", setpoint_);
    } else {
      ok = false;
    }

    String reply = "{\"ok\":";
    reply += ok ? "true" : "false";
    reply += ",\"action\":\"" + action + "\"";
    reply += ",\"switches\":" + String(switchCount_);
    reply += ",\"run\":";
    reply += switchState(0) ? "true" : "false";
    reply += "}";
    server_.send(200, "application/json", reply);
  }

  void handleState() {
    String json = "{\"temperature\":";
    json += isnan(temperature_) ? "null" : String(temperature_, 2);
    json += ",\"time\":\"" + time_ + "\"";
    json += ",\"connected\":";
    json += connected_ ? "true" : "false";
    json += ",\"ip\":\"" + ip_ + "\"";
    json += ",\"bench\":";
    json += bench_ ? "true" : "false";
    // Для панели: нагрев, мощность, уставка и виртуальный датчик стенда.
    json += ",\"run\":";
    json += switchState(0) ? "true" : "false";
    json += ",\"heater\":";
    json += heater_ ? "true" : "false";
    json += ",\"power\":" + String(power_, 3);
    json += ",\"setpoint\":" + String(setpoint_, 1);
    json += ",\"benchSensors\":[{\"id\":\"temp\",\"name\":\"Температура NTC\",\"unit\":\"°C\",\"fault\":";
    json += benchFault_ ? "true" : "false";
    json += ",\"value\":";
    if (benchTemperatureSet_ && !benchFault_) {
      json += String(benchTemperature_, 1);
    } else {
      json += "null";
    }
    json += "}]";
    json += ",\"alarmActive\":";
    if (activeAlarm_ >= 0) {
      json += "\"" + escapeJson(alarms_[activeAlarm_].name) + "\"";
    } else {
      json += "null";
    }
    json += ",\"alarms\":[";
    for (int i = 0; i < alarmCount_; i++) {
      if (i > 0) json += ",";
      json += "{\"name\":\"" + escapeJson(alarms_[i].name) + "\",\"enabled\":";
      json += alarms_[i].enabled ? "true" : "false";
      json += ",\"minutes\":" + String(alarms_[i].minutes);
      json += ",\"days\":" + String(alarms_[i].days);
      json += ",\"target\":" + String(alarms_[i].target, 1);
      json += ",\"duration\":" + String(alarms_[i].duration) + "}";
    }
    json += "]";
    json += ",\"threshold\":" + String(threshold_, 1);
    json += ",\"period\":" + String(period_);
    // Версия и момент компиляции доступны и упрощённой веб-панели.
    json += ",\"firmwareVersion\":\"" + String(FBD_FIRMWARE_VERSION) + "\"";
    json += ",\"firmwareBuildDate\":\"" + String(FBD_FIRMWARE_BUILD_DATE) + "\"";
    json += ",\"firmwareBuildTime\":\"" + String(FBD_FIRMWARE_BUILD_TIME) + "\"";
    json += "}";
    server_.send(200, "application/json", json);
  }

  void handleSettings() {
    if (server_.hasArg("threshold")) {
      threshold_ = server_.arg("threshold").toFloat();
      prefs_.putFloat("threshold", threshold_);
    }
    if (server_.hasArg("period")) {
      period_ = max(500L, server_.arg("period").toInt());
      prefs_.putInt("period", (int)period_);
    }
    server_.send(200, "text/plain", "ok");
    Serial.printf("Настройки: порог %.1f, период %d мс\n", threshold_, (int)period_);
  }

  void handleBench() {
    bench_ = server_.hasArg("on") ? server_.arg("on") == "1" : !bench_;
    prefs_.putBool("bench", bench_);
    Serial.printf("Стенд: %s\n", bench_ ? "включён" : "выключен");
    server_.send(200, "text/plain", "ok");
  }

  void handleAlarms() {
    int index = server_.arg("index").toInt();
    if (index >= 0 && index < alarmCount_) {
      if (server_.hasArg("name")) alarms_[index].name = server_.arg("name");
      if (server_.hasArg("enabled")) alarms_[index].enabled = server_.arg("enabled") == "1";
      if (server_.hasArg("time")) {
        int minutes = parseMinutes(server_.arg("time"));
        if (minutes >= 0) alarms_[index].minutes = minutes;
      }
      if (server_.hasArg("days")) alarms_[index].days = server_.arg("days").toInt();
      if (server_.hasArg("target")) alarms_[index].target = server_.arg("target").toFloat();
      if (server_.hasArg("duration")) alarms_[index].duration = max(1L, server_.arg("duration").toInt());
      saveAlarms();
      Serial.printf("Будильник %d: %02d:%02d, дней %d, %.1f °C, %d мин\n",
                    index, alarms_[index].minutes / 60, alarms_[index].minutes % 60,
                    alarms_[index].days, alarms_[index].target, alarms_[index].duration);
    }
    server_.send(200, "text/plain", "ok");
  }

  int parseMinutes(const String& value) {
    int colon = value.indexOf(':');
    if (colon < 0) return -1;
    int hour = value.substring(0, colon).toInt();
    int minute = value.substring(colon + 1).toInt();
    if (hour < 0 || hour > 23 || minute < 0 || minute > 59) return -1;
    return hour * 60 + minute;
  }

  static String escapeJson(const String& value) {
    String result = value;
    result.replace("\\", "\\\\");
    result.replace("\"", "\\\"");
    result.replace("\n", " ");
    result.replace("\r", " ");
    return result;
  }

  String alarmKey(int index, const char* suffix) {
    return "a" + String(index) + "_" + suffix;
  }

  void loadAlarms() {
    alarmCount_ = kAlarmDefaultsCount;
    if (alarmCount_ > kMaxAlarms) alarmCount_ = kMaxAlarms;
    for (int i = 0; i < alarmCount_; i++) {
      alarms_[i] = kAlarmDefaults[i];
      String enabledKey = alarmKey(i, "en");
      if (prefs_.isKey(enabledKey.c_str())) {
        alarms_[i].enabled = prefs_.getBool(enabledKey.c_str(), alarms_[i].enabled);
        alarms_[i].name = prefs_.getString(alarmKey(i, "name").c_str(), alarms_[i].name);
        alarms_[i].minutes = prefs_.getInt(alarmKey(i, "time").c_str(), alarms_[i].minutes);
        alarms_[i].days = prefs_.getInt(alarmKey(i, "days").c_str(), alarms_[i].days);
        alarms_[i].target = prefs_.getFloat(alarmKey(i, "target").c_str(), alarms_[i].target);
        alarms_[i].duration = prefs_.getInt(alarmKey(i, "dur").c_str(), alarms_[i].duration);
      }
    }
  }

  void saveAlarms() {
    for (int i = 0; i < alarmCount_; i++) {
      prefs_.putBool(alarmKey(i, "en").c_str(), alarms_[i].enabled);
      prefs_.putString(alarmKey(i, "name").c_str(), alarms_[i].name);
      prefs_.putInt(alarmKey(i, "time").c_str(), alarms_[i].minutes);
      prefs_.putInt(alarmKey(i, "days").c_str(), alarms_[i].days);
      prefs_.putFloat(alarmKey(i, "target").c_str(), alarms_[i].target);
      prefs_.putInt(alarmKey(i, "dur").c_str(), alarms_[i].duration);
    }
  }

  float threshold() const { return threshold_; }
  long period() const { return period_; }
  bool benchEnabled() const { return bench_; }
  bool alarmActive() const { return activeAlarm_ >= 0; }

 private:
  WebServer server_;
  Preferences prefs_;
  float temperature_ = NAN;
  String time_ = "--:--:--";
  bool connected_ = false;
  String ip_;
  String ssid_;
  float threshold_ = @@DEFAULT_THRESHOLD@@f;
  long period_ = @@DEFAULT_PERIOD@@;
  bool bench_ = false;
  // Вместимость реестра приходит из паспорта владельца (codegen.services.switches.capacity)
  // одним #define: второго источника истины нет, превышение проверяет композер.
#ifndef FBD_MAX_SWITCHES
#define FBD_MAX_SWITCHES 8
#endif
  static const int kMaxSwitches = FBD_MAX_SWITCHES;
  const char* switchKeys_[kMaxSwitches];
  void* switchCtx_[kMaxSwitches];
  void (*switchToggle_[kMaxSwitches])(void*);
  bool (*switchValue_[kMaxSwitches])(void*);
  void (*switchPulse_[kMaxSwitches])(void*) = {};
  int switchCount_ = 0;
  String (*signalsFn_)() = nullptr;
  // Состояние и стенд для панели оператора (LittleFS + /api/command).
  bool heater_ = false;
  float power_ = 0;
  // Уставка задаётся аргументом конструктора (default из паспорта/схемы),
  // затем её может перекрыть сохранённое значение в NVS (см. begin()).
  float setpoint_;
  bool panelMounted_ = false;
  bool benchTemperatureSet_ = false;
  float benchTemperature_ = 0;
  // Команда температуры стенда: pending_ — пришла с HTTP, fresh_ — отдаётся этот скан.
  bool benchTempPending_ = false;
  bool benchTempFresh_ = false;
  bool benchFault_ = false;
  static const int kMaxAlarms = 8;
  AlarmDef alarms_[kMaxAlarms];
  int alarmCount_ = 0;
  int activeAlarm_ = -1;
  unsigned long lastAlarmCheck_ = 0;

  static const char PAGE[] PROGMEM;
};

const char MiniWeb::PAGE[] PROGMEM = R"HTML(
<!doctype html><html lang="ru"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>SiaPLC Demo · NTC</title>
<style>
body{margin:0;background:#0b1220;color:#e8eefb;font:15px/1.45 Segoe UI,Arial,sans-serif}
.wrap{max-width:760px;margin:0 auto;padding:18px}
.card{background:#111c30;border:1px solid #22314d;border-radius:16px;padding:16px;margin-bottom:14px}
h1{font-size:22px;margin:0 0 4px}.muted{color:#8fa1c2;font-size:13px}
.clock{font:800 44px Consolas,monospace;letter-spacing:2px;color:#7ee7c4}
.temp{font:900 54px Consolas,monospace;color:#ffd166}
.row{display:flex;gap:12px;flex-wrap:wrap;align-items:center}
.badge{padding:4px 9px;border-radius:999px;background:#0b1c2a;border:1px solid #24506b;color:#7ee7c4;font-weight:700}
input{width:110px;padding:8px;border-radius:8px;border:1px solid #22314d;background:#0a1322;color:#e8eefb}
button{padding:8px 12px;border-radius:9px;border:0;background:#2f6bff;color:#fff;font-weight:800}
</style></head><body><div class="wrap">
<div class="card"><h1>@@DEVICE_TITLE@@</h1><div class="muted">ESP32-S3 · Wi-Fi + NTC · мини-веб</div>
<div class="clock" id="clock">--:--:--</div><div class="badge" id="alarmBanner" style="display:none;margin-top:8px"></div></div>
<div class="card"><div class="muted">Температура NTC</div><div class="temp"><span id="t">--</span> °C</div>
<div class="row"><span class="badge" id="wifi">Wi-Fi: --</span><span class="muted" id="ip"></span></div></div>
<div class="card"><div class="muted">Настройки</div>
<div class="row" style="margin-top:8px">
<label>Порог, °C <input id="threshold" type="number" step="0.5"></label>
<label>Печать, мс <input id="period" type="number" step="500"></label>
<button onclick="save()">Сохранить</button><span class="muted" id="saved"></span>
</div></div>
<div class="card"><div class="muted">Стенд</div>
<div class="row" style="margin-top:8px"><button id="benchBtn" onclick="toggleBench()">Стенд: выключен</button><span class="muted" id="benchHint">живой датчик NTC</span></div></div>
<div class="card"><div class="muted">Программы и будильники</div><div id="alarms" class="muted" style="margin-top:8px"></div></div>
<div class="muted">Светодиод: жёлтый — подключение, зелёный — Wi-Fi есть, красный — AP.</div>
</div>
<script>
let alarmsRendered = false;
function escHtml(value){
 return String(value==null?'':value).replace(/[&<>"']/g,function(c){return {'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c];});
}
function timeText(minutes){
 const h=String(Math.floor(minutes/60)).padStart(2,'0');
 const m=String(minutes%60).padStart(2,'0');
 return h+':'+m;
}
function renderAlarms(alarms){
 const box=document.getElementById('alarms');
 if(!alarms||!alarms.length){box.textContent='Пока нет программ — добавьте их в programs.json проекта.';return;}
 const names=['Пн','Вт','Ср','Чт','Пт','Сб','Вс'];
 box.innerHTML=alarms.map(function(a,i){
  const days=names.map(function(d,di){
   return '<label style="margin-right:5px"><input id="a'+i+'_d'+di+'" type="checkbox" '+(a.days & (1<<di)?'checked':'')+'>'+d+'</label>';
  }).join('');
  return '<div style="padding:8px 0;border-bottom:1px solid #22314d">'+
   '<div class="row"><input id="a'+i+'_name" value="'+escHtml(a.name||'')+'" style="width:150px">'+
   '<input id="a'+i+'_time" type="time" value="'+timeText(a.minutes)+'">'+
   '<label><input id="a'+i+'_en" type="checkbox" '+(a.enabled?'checked':'')+'> вкл</label></div>'+
   '<div class="row" style="margin-top:6px">'+days+'</div>'+
   '<div class="row" style="margin-top:6px"><label>Цель, °C <input id="a'+i+'_target" type="number" step="0.5" value="'+a.target+'"></label>'+
   '<label>Мин <input id="a'+i+'_dur" type="number" step="1" value="'+a.duration+'"></label>'+
   '<button onclick="saveAlarm('+i+')">Сохранить</button><span class="muted" id="a'+i+'_saved"></span></div></div>';
 }).join('');
}
async function saveAlarm(i){
 const p=new URLSearchParams();
 p.set('index',i);p.set('name',document.getElementById('a'+i+'_name').value);
 p.set('enabled',document.getElementById('a'+i+'_en').checked?'1':'0');
 p.set('time',document.getElementById('a'+i+'_time').value);
 p.set('target',document.getElementById('a'+i+'_target').value);
 p.set('duration',document.getElementById('a'+i+'_dur').value);
 let mask=0;for(let d=0;d<7;d++){if(document.getElementById('a'+i+'_d'+d).checked)mask|=1<<d;}
 p.set('days',mask);
 await fetch('/alarms',{method:'POST',body:p});
 document.getElementById('a'+i+'_saved').textContent='сохранено';
}
renderAlarms([]);
async function state(){
 const r=await fetch('/api/state');const j=await r.json();
 document.getElementById('clock').textContent=j.time||'--:--:--';
 document.getElementById('t').textContent=(j.temperature===null||j.temperature===undefined||isNaN(j.temperature))?'--':Number(j.temperature).toFixed(1);
 document.getElementById('wifi').textContent='Wi-Fi: '+(j.connected?'подключён':'нет связи');
 document.getElementById('ip').textContent=j.ip||'';
 document.getElementById('threshold').value=j.threshold;
 document.getElementById('period').value=j.period;
 const bench=document.getElementById('benchBtn');
 if(bench){bench.textContent='Стенд: '+(j.bench?'включён':'выключен');document.getElementById('benchHint').textContent=j.bench?'имитатор ThermalSim':'живой датчик NTC';}
 if(!alarmsRendered){renderAlarms(j.alarms||[]);alarmsRendered=true;}
 const banner=document.getElementById('alarmBanner');
 if(j.alarmActive){banner.style.display='inline-block';banner.textContent='Будильник: '+j.alarmActive;}
 else{banner.style.display='none';banner.textContent='';}
}
async function save(){
 const b=new URLSearchParams();b.set('threshold',document.getElementById('threshold').value);
 b.set('period',document.getElementById('period').value);
 await fetch('/settings',{method:'POST',body:b});
 document.getElementById('saved').textContent='сохранено';
 setTimeout(()=>document.getElementById('saved').textContent='',2000);
}
async function toggleBench(){
 await fetch('/bench',{method:'POST'});
 state();
}
state();setInterval(state,@@REFRESH_MS@@);
</script></body></html>
)HTML";
