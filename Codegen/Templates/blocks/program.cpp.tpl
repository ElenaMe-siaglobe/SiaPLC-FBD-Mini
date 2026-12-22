/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <ArduinoJson.h>
#include <Preferences.h>

// Скомпилированные умолчания для конкретного проекта. Генератор подставляет
// сюда данные programs.json; без файла массив пустой и работает прежний presets.
struct ProgramRecipeDefault {
  const char* id;
  const char* name;
  float tempC;
  uint32_t holdSec;
  float purgeTempC;
  uint32_t purgeSec;
};
struct ProgramPurgeProfileDefault {
  const char* id;
  float tempC;
  uint32_t holdSec;
};
@@PROGRAM_DEFAULTS@@

class ProgramRun {
 public:
  static const int kCapacity = 16;

  ProgramRun(const char* presets, int count, float toleranceC, uint32_t purgeTimeoutSeconds)
      : presets_(presets),
        defaultCount_(count > kCapacity ? kCapacity : (count < 1 ? 1 : count)),
        tolerance_(toleranceC > 0 ? toleranceC : 0.5f),
        purgeTimeoutMs_(purgeTimeoutSeconds * 1000UL) {}

  void begin() {
    ResetMemoryToDefaults();
    if (!LoadPersistent()) {
      SavePersistent();
    }
    if (preset_ < 0 || preset_ >= count_) preset_ = 0;
    target_ = count_ > 0 ? recipes_[preset_].tempC : 0;
    status_ = "ожидание";
  }

  void setStart(bool value) { start_ = value; }
  void setReset(bool value) { reset_ = value; }
  // Команды из HMI: одноразовые импульсы, не залипают.
  void start() { hmiStart_ = true; }
  void reset() { hmiReset_ = true; }
  void setTemperature(float value) { temperature_ = value; }
  void setSensorValid(bool value) { sensorValid_ = value; }
  // Авария от супервизора безопасности: программа обязана остановить нагрев и продувку.
  void setFault(bool value) { fault_ = value; }

  // Выбор рецепта — только на остановленной программе. Во время цикла он игнорируется.
  void setPreset(int value) {
    if (IsRunning()) return;
    SelectIndex(value, true);
  }

  void update(uint32_t now) {
    bool startEdge = (start_ && !prevStart_) || hmiStart_;
    bool resetEdge = (reset_ && !prevReset_) || hmiReset_;
    hmiStart_ = false;
    hmiReset_ = false;
    prevStart_ = start_;
    prevReset_ = reset_;

    if (resetEdge) { Stop("сброс"); }
    if (!sensorValid_ && phase_ != 0 && phase_ != 4) { Stop("авария датчика"); }
    if (fault_ && phase_ != 0) { Stop("авария"); }

    if (startEdge && phase_ == 0 && !fault_) {
      done_ = false;
      if (!sensorValid_) {
        status_ = "нет датчика";
      } else if (queueEnabled_ && queueCount_ > 0) {
        queuePos_ = 0;
        preset_ = queue_[0];
        StartRecipe(now);
      } else {
        queuePos_ = -1;
        StartRecipe(now);
      }
    }

    switch (phase_) {
      case 1: {
        purgeActive_ = true;
        heating_ = true;
        purgeAtTemp_ = !isnan(temperature_) && temperature_ >= recipes_[preset_].purgeTempC - tolerance_;
        if (purgeAtTemp_ && purgeHoldStart_ == 0) { purgeHoldStart_ = now; }
        if (purgeHoldStart_ != 0 && now - purgeHoldStart_ >= recipes_[preset_].purgeSec * 1000UL) {
          phase_ = 2;
          runStart_ = now;
          purgeActive_ = false;
          target_ = recipes_[preset_].tempC;
          status_ = "нагрев";
        } else if (purgeHoldStart_ == 0 && now - runStart_ >= purgeTimeoutMs_) {
          Stop("нет продувки");
        }
        break;
      }
      case 2:
        heating_ = true;
        if (!isnan(temperature_) && temperature_ >= recipes_[preset_].tempC - tolerance_) {
          phase_ = 3;
          holdStart_ = now;
          status_ = "выдержка";
        }
        break;
      case 3: {
        heating_ = true;
        uint32_t durationMs = recipes_[preset_].holdSec * 1000UL;
        uint32_t elapsed = now - holdStart_;
        if (elapsed >= durationMs) {
          remaining_ = 0;
          progress_ = 100;
          // Очередь выполняет рецепты подряд. Без очереди — прежний один цикл.
          if (queueEnabled_ && queuePos_ >= 0 && queuePos_ + 1 < queueCount_) {
            queuePos_++;
            preset_ = queue_[queuePos_];
            StartRecipe(now);
          } else {
            queuePos_ = -1;
            phase_ = 4;
            done_ = true;
            heating_ = false;
            purgeActive_ = false;
            status_ = "готово";
          }
        } else {
          remaining_ = (durationMs - elapsed) / 1000.0f;
          progress_ = durationMs == 0 ? 100 : (100.0f * elapsed / durationMs);
        }
        break;
      }
      default:
        if (phase_ == 0) { remaining_ = 0; progress_ = 0; }
        break;
    }
  }

  float target() const { return target_; }
  bool heating() const { return heating_; }
  float remaining() const { return remaining_; }
  float progress() const { return progress_; }
  String status() const { return status_; }
  bool done() const { return done_; }
  bool purgeActive() const { return purgeActive_; }
  bool purgeAtTemp() const { return purgeAtTemp_; }
  // Номер выбранной программы: по нему HMI показывает название пресета.
  int presetIndex() const { return preset_; }

  // ───────────────────────── HTTP-контракт рецептов и очереди ─────────────────────────
  String apiProgramsJson() const {
    JsonDocument doc;
    JsonObject root = doc.to<JsonObject>();
    root["ok"] = true;
    root["source"] = "device";
    root["count"] = count_;
    root["capacity"] = kCapacity;
    root["running"] = IsRunning();
    root["activeIndex"] = preset_;
    root["activeId"] = count_ > 0 ? recipes_[preset_].id : "";
    root["queueEnabled"] = queueEnabled_;
    // Метаданные полей для штатного виджета HMI-Mini «Программы и очередь»
    // (programs_board): он строит подписи и редактор по этому списку.
    JsonArray fields = root["fields"].to<JsonArray>();
    JsonObject fieldName = fields.add<JsonObject>();
    fieldName["id"] = "name"; fieldName["label"] = "Название"; fieldName["type"] = "string"; fieldName["unit"] = "";
    JsonObject fieldTemp = fields.add<JsonObject>();
    fieldTemp["id"] = "tempC"; fieldTemp["label"] = "Температура стерилизации"; fieldTemp["type"] = "temperature";
    fieldTemp["unit"] = "°C"; fieldTemp["min"] = 0; fieldTemp["max"] = 140; fieldTemp["step"] = 0.1;
    JsonObject fieldHold = fields.add<JsonObject>();
    fieldHold["id"] = "holdMin"; fieldHold["label"] = "Выдержка"; fieldHold["type"] = "duration";
    fieldHold["unit"] = "мин"; fieldHold["min"] = 0; fieldHold["max"] = 1440; fieldHold["step"] = 0.1;
    JsonObject fieldPurgeTemp = fields.add<JsonObject>();
    fieldPurgeTemp["id"] = "purgeTempC"; fieldPurgeTemp["label"] = "Продувка: температура"; fieldPurgeTemp["type"] = "temperature";
    fieldPurgeTemp["unit"] = "°C"; fieldPurgeTemp["min"] = 0; fieldPurgeTemp["max"] = 140; fieldPurgeTemp["step"] = 0.1;
    JsonObject fieldPurgeSec = fields.add<JsonObject>();
    fieldPurgeSec["id"] = "purgeSec"; fieldPurgeSec["label"] = "Продувка: выдержка"; fieldPurgeSec["type"] = "duration";
    fieldPurgeSec["unit"] = "с"; fieldPurgeSec["min"] = 0; fieldPurgeSec["max"] = 86400; fieldPurgeSec["step"] = 1;
    root["groups"].to<JsonArray>();
    root["purgeProfiles"].to<JsonArray>();
    JsonArray queue = root["queue"].to<JsonArray>();
    for (int i = 0; i < queueCount_; i++) {
      int index = queue_[i];
      JsonObject step = queue.add<JsonObject>();
      step["kind"] = "program";
      step["programId"] = recipes_[index].id;
    }
    JsonArray programs = root["programs"].to<JsonArray>();
    for (int i = 0; i < count_; i++) {
      JsonObject item = programs.add<JsonObject>();
      item["id"] = recipes_[i].id;
      item["no"] = i + 1;
      item["name"] = recipes_[i].name;
      item["temp"] = recipes_[i].tempC;
      item["tempC"] = recipes_[i].tempC;
      item["holdMin"] = recipes_[i].holdSec / 60.0f;
      item["holdSec"] = recipes_[i].holdSec;
      item["purgeTempC"] = recipes_[i].purgeTempC;
      item["purgeSec"] = recipes_[i].purgeSec;
      item["active"] = i == preset_;
    }
    String out;
    serializeJson(doc, out);
    return out;
  }

  String apiProgramsCommand(const String& action, const String& body) {
    if (action == "reset") return ApiReset();
    if (action == "save") return ApiSave(body);
    if (action == "select") return ApiSelect(body);
    if (action == "queue") return ApiQueue(body);
    return ApiError("неизвестное действие: " + action);
  }

 private:
  struct ProgramRecipe {
    char id[12];
    char name[64];
    float tempC;
    uint32_t holdSec;
    float purgeTempC;
    uint32_t purgeSec;
  };

  static void CopyText(char* target, size_t size, const char* source) {
    if (!target || size == 0) return;
    if (!source) source = "";
    strncpy(target, source, size - 1);
    target[size - 1] = 0;
  }

  static bool ReadNumber(JsonObjectConst item, const char* key, float& value) {
    JsonVariantConst node = item[key];
    if (node.isNull()) return false;
    if (!(node.is<float>() || node.is<double>() || node.is<int>() || node.is<long>())) return false;
    value = node.as<float>();
    return isfinite(value);
  }

  static bool ParseRecipe(JsonObjectConst item, ProgramRecipe& out, String& error) {
    memset(&out, 0, sizeof(out));
    const char* id = item["id"] | "";
    const char* name = item["name"] | "";
    if (strlen(id) == 0 || strlen(id) >= sizeof(out.id)) { error = "id программы: от 1 до 11 символов"; return false; }
    if (strlen(name) == 0 || strlen(name) >= sizeof(out.name)) { error = "название программы: от 1 до 63 байт"; return false; }
    CopyText(out.id, sizeof(out.id), id);
    CopyText(out.name, sizeof(out.name), name);

    float temp = 0;
    if (!ReadNumber(item, "tempC", temp) && !ReadNumber(item, "temp", temp)) {
      error = String("программа «") + name + "»: нет температуры";
      return false;
    }
    if (!(temp >= 0.0f && temp <= 140.0f)) { error = String("программа «") + name + "»: температура 0…140 °C"; return false; }
    out.tempC = temp;

    float seconds = -1.0f;
    // Штатный редактор HMI присылает минуты (holdMin). Старые клиенты —
    // секунды (holdSec); если пришли оба поля, доверяем явным минутам.
    if (ReadNumber(item, "holdMin", seconds)) {
      seconds *= 60.0f;
    } else if (ReadNumber(item, "holdSec", seconds)) {
      // секунды уже в секундах
    } else {
      error = String("программа «") + name + "»: нет выдержки";
      return false;
    }
    if (!(seconds >= 0.0f && seconds <= 86400.0f)) { error = String("программа «") + name + "»: выдержка 0…24 ч"; return false; }
    out.holdSec = static_cast<uint32_t>(lroundf(seconds));

    float purgeTemp = 0;
    float purgeSeconds = 0;
    bool hasPurgeTemp = ReadNumber(item, "purgeTempC", purgeTemp);
    bool hasPurgeSec = ReadNumber(item, "purgeSec", purgeSeconds);
    if (!hasPurgeTemp && !hasPurgeSec) {
      // Старый редактор присылает id профиля продувки. Числовую пару берём
      // из скомпилированных purgeProfiles — она меняется только правкой JSON.
      const char* profileId = item["purge"] | "";
      if (strlen(profileId) > 0) {
        for (size_t p = 0; p < FBD_PROGRAM_PURGE_PROFILES_COUNT; p++) {
          if (strcmp(profileId, FBD_PROGRAM_PURGE_PROFILES[p].id) == 0) {
            purgeTemp = FBD_PROGRAM_PURGE_PROFILES[p].tempC;
            purgeSeconds = static_cast<float>(FBD_PROGRAM_PURGE_PROFILES[p].holdSec);
            hasPurgeTemp = true;
            hasPurgeSec = true;
            break;
          }
        }
      }
    }
    if (!hasPurgeTemp && hasPurgeSec) purgeTemp = 0;
    if (hasPurgeTemp && !hasPurgeSec) purgeSeconds = 0;
    if (!(purgeSeconds >= 0.0f && purgeSeconds <= 86400.0f)) { error = String("программа «") + name + "»: продувка 0…24 ч"; return false; }
    if (purgeSeconds > 0.0f) {
      // Продувка может быть и выше конечной уставки: камеру прогревают,
      // выдерживают, затем выводят на рабочую температуру рецепта.
      if (!(purgeTemp > 0.0f && purgeTemp <= 140.0f)) { error = String("программа «") + name + "»: температура продувки 1…140 °C"; return false; }
    } else {
      purgeTemp = 0;
      purgeSeconds = 0;
    }
    out.purgeTempC = purgeTemp;
    out.purgeSec = static_cast<uint32_t>(lroundf(purgeSeconds));
    return true;
  }

  static String ApiError(const String& message) {
    JsonDocument doc;
    doc["ok"] = false;
    doc["error"] = message;
    String out;
    serializeJson(doc, out);
    return out;
  }

  int FindId(const char* id) const {
    if (!id || !*id) return -1;
    for (int i = 0; i < count_; i++) if (strcmp(recipes_[i].id, id) == 0) return i;
    return -1;
  }

  bool IsRunning() const { return phase_ == 1 || phase_ == 2 || phase_ == 3; }

  void SelectIndex(int value, bool persist) {
    if (value < 0) value = 0;
    if (value >= count_) value = count_ - 1;
    if (value < 0) value = 0;
    preset_ = value;
    if (!IsRunning()) {
      phase_ = 0;
      done_ = false;
      heating_ = false;
      purgeActive_ = false;
      purgeAtTemp_ = false;
      progress_ = 0;
      remaining_ = 0;
      target_ = count_ > 0 ? recipes_[preset_].tempC : 0;
      status_ = "ожидание";
    }
    if (persist) PersistActive();
  }

  void ResetMemoryToDefaults() {
    memset(recipes_, 0, sizeof(recipes_));
    memset(queue_, 0, sizeof(queue_));
    count_ = 0;
    queueCount_ = 0;
    queueEnabled_ = FBD_PROGRAM_DEFAULT_QUEUE_ENABLED;
    preset_ = 0;
    queuePos_ = -1;

    if (FBD_PROGRAM_DEFAULTS_COUNT > 0) {
      for (int i = 0; i < FBD_PROGRAM_DEFAULTS_COUNT && i < kCapacity; i++) {
        CopyText(recipes_[i].id, sizeof(recipes_[i].id), FBD_PROGRAM_DEFAULTS[i].id);
        CopyText(recipes_[i].name, sizeof(recipes_[i].name), FBD_PROGRAM_DEFAULTS[i].name);
        recipes_[i].tempC = FBD_PROGRAM_DEFAULTS[i].tempC;
        recipes_[i].holdSec = FBD_PROGRAM_DEFAULTS[i].holdSec;
        recipes_[i].purgeTempC = FBD_PROGRAM_DEFAULTS[i].purgeTempC;
        recipes_[i].purgeSec = FBD_PROGRAM_DEFAULTS[i].purgeSec;
      }
      count_ = FBD_PROGRAM_DEFAULTS_COUNT > kCapacity ? kCapacity : FBD_PROGRAM_DEFAULTS_COUNT;
      for (int i = 0; i < FBD_PROGRAM_DEFAULT_QUEUE_COUNT && queueCount_ < kCapacity; i++) {
        int index = FBD_PROGRAM_DEFAULT_QUEUE[i];
        if (index >= 0 && index < count_) queue_[queueCount_++] = static_cast<uint8_t>(index);
      }
      if (queueCount_ == 0) queueEnabled_ = false;
    } else {
      count_ = defaultCount_;
      for (int i = 0; i < count_; i++) {
        snprintf(recipes_[i].id, sizeof(recipes_[i].id), "p%d", i + 1);
        snprintf(recipes_[i].name, sizeof(recipes_[i].name), "Программа %d", i + 1);
      }
      ParsePresets();
    }
  }

  void ParsePresets() {
    const char* p = presets_;
    for (int i = 0; i < count_ && p != nullptr && *p != 0; i++) {
      float target = 0, duration = 0, purgeTemp = 0, purgeSec = 0;
      p = ReadCompactNumber(p, target);
      if (p != nullptr && *p == ':') { p = ReadCompactNumber(p + 1, duration); }
      if (p != nullptr && *p == ':') { p = ReadCompactNumber(p + 1, purgeTemp); }
      if (p != nullptr && *p == ':') { p = ReadCompactNumber(p + 1, purgeSec); }
      if (p == nullptr) { break; }
      recipes_[i].tempC = target;
      recipes_[i].holdSec = static_cast<uint32_t>(duration);
      recipes_[i].purgeTempC = purgeTemp;
      recipes_[i].purgeSec = static_cast<uint32_t>(purgeSec);
      while (*p != 0 && *p != ';') { p++; }
      if (*p == ';') { p++; }
    }
  }

  static const char* ReadCompactNumber(const char* p, float& out) {
    char* end = nullptr;
    double value = strtod(p, &end);
    if (end == p) { return nullptr; }
    out = static_cast<float>(value);
    return end;
  }

  void StartRecipe(uint32_t now) {
    done_ = false;
    progress_ = 0;
    remaining_ = 0;
    if (preset_ < 0 || preset_ >= count_) return;
    if (recipes_[preset_].purgeSec > 0) {
      phase_ = 1;
      runStart_ = now;
      purgeHoldStart_ = 0;
      target_ = recipes_[preset_].purgeTempC;
      purgeAtTemp_ = false;
      purgeActive_ = true;
      heating_ = true;
      status_ = "продувка";
    } else {
      phase_ = 2;
      runStart_ = now;
      purgeAtTemp_ = false;
      purgeActive_ = false;
      target_ = recipes_[preset_].tempC;
      heating_ = true;
      status_ = "нагрев";
    }
  }

  void Stop(const char* reason) {
    phase_ = 0;
    heating_ = false;
    purgeActive_ = false;
    purgeAtTemp_ = false;
    queuePos_ = -1;
    remaining_ = 0;
    progress_ = 0;
    status_ = reason;
  }

  static void RecipeJson(JsonObject item, const ProgramRecipe& recipe) {
    item["id"] = recipe.id;
    item["name"] = recipe.name;
    item["tempC"] = recipe.tempC;
    item["holdSec"] = recipe.holdSec;
    item["purgeTempC"] = recipe.purgeTempC;
    item["purgeSec"] = recipe.purgeSec;
  }

  bool LoadPersistent() {
    Preferences prefs;
    if (!prefs.begin(FBD_DEVICE_NS, true)) return false;
    if (!prefs.isKey("progVersion") || prefs.getUInt("progVersion", 0) != FBD_PROGRAM_DEFAULTS_HASH) {
      prefs.end();
      return false;
    }
    int saved = prefs.getUChar("progCount", 0);
    if (saved < 1 || saved > kCapacity) { prefs.end(); return false; }
    ProgramRecipe next[kCapacity] = {};
    for (int i = 0; i < saved; i++) {
      char key[12];
      snprintf(key, sizeof(key), "prog%u", (unsigned)i);
      String encoded = prefs.getString(key, "");
      if (encoded.length() == 0) { prefs.end(); return false; }
      JsonDocument doc;
      if (deserializeJson(doc, encoded) != DeserializationError::Ok || !doc.is<JsonObjectConst>()) {
        prefs.end();
        return false;
      }
      String error;
      if (!ParseRecipe(doc.as<JsonObjectConst>(), next[i], error)) { prefs.end(); return false; }
      for (int j = 0; j < i; j++) if (strcmp(next[i].id, next[j].id) == 0) { prefs.end(); return false; }
    }
    String queueText = prefs.getString("progQueue", "");
    bool queueOn = prefs.getBool("progQueueOn", false);
    int active = prefs.getUChar("progActive", 0);
    prefs.end();

    uint8_t nextQueue[kCapacity] = {};
    int nextQueueCount = 0;
    int start = 0;
    for (size_t at = 0; at <= queueText.length() && nextQueueCount < kCapacity; at++) {
      if (at == queueText.length() || queueText[at] == ',') {
        if (at > static_cast<size_t>(start)) {
          int index = queueText.substring(start, at).toInt();
          if (index >= 0 && index < saved) nextQueue[nextQueueCount++] = static_cast<uint8_t>(index);
        }
        start = at + 1;
      }
    }

    memcpy(recipes_, next, sizeof(next));
    memcpy(queue_, nextQueue, sizeof(nextQueue));
    count_ = saved;
    queueCount_ = nextQueueCount;
    queueEnabled_ = queueOn && queueCount_ > 0;
    preset_ = active >= 0 && active < count_ ? active : 0;
    return true;
  }

  bool SavePersistent() {
    Preferences prefs;
    if (!prefs.begin(FBD_DEVICE_NS, false)) return false;
    bool ok = true;
    for (int i = 0; i < count_; i++) {
      JsonDocument doc;
      RecipeJson(doc.to<JsonObject>(), recipes_[i]);
      String encoded;
      serializeJson(doc, encoded);
      char key[12];
      snprintf(key, sizeof(key), "prog%u", (unsigned)i);
      if (prefs.putString(key, encoded) == 0) ok = false;
    }
    if (prefs.putUChar("progCount", static_cast<uint8_t>(count_)) == 0) ok = false;
    if (queueCount_ > 0) {
      String queueText;
      for (int i = 0; i < queueCount_; i++) {
        if (i) queueText += ',';
        queueText += String(queue_[i]);
      }
      if (prefs.putString("progQueue", queueText) == 0) ok = false;
    } else if (!prefs.remove("progQueue")) {
      // ключа уже нет — это нормально
    }
    if (prefs.putBool("progQueueOn", queueEnabled_) == 0) ok = false;
    if (prefs.putUChar("progActive", static_cast<uint8_t>(preset_)) == 0) ok = false;
    if (ok && prefs.putUInt("progVersion", FBD_PROGRAM_DEFAULTS_HASH) == 0) ok = false;
    // Если запись не удалась, версия не обновляется: после перезагрузки снова умолчания.
    if (!ok) prefs.remove("progVersion");
    prefs.end();
    return ok;
  }

  bool PersistActive() {
    Preferences prefs;
    if (!prefs.begin(FBD_DEVICE_NS, false)) return false;
    bool ok = prefs.putUChar("progActive", static_cast<uint8_t>(preset_)) > 0;
    prefs.end();
    return ok;
  }

  String ApiReset() {
    if (IsRunning()) return ApiError("рецепты изменяются только на остановленной программе");
    ResetMemoryToDefaults();
    preset_ = 0;
    phase_ = 0;
    done_ = false;
    target_ = count_ > 0 ? recipes_[0].tempC : 0;
    status_ = "ожидание";
    if (!SavePersistent()) return ApiError("не удалось сохранить рецепты в NVS");
    return apiProgramsJson();
  }

  String ApiSave(const String& body) {
    if (IsRunning()) return ApiError("рецепты изменяются только на остановленной программе");
    JsonDocument doc;
    if (deserializeJson(doc, body) != DeserializationError::Ok || !doc.is<JsonObjectConst>()) {
      return ApiError("нужен JSON-объект с массивом programs");
    }
    JsonObjectConst root = doc.as<JsonObjectConst>();
    JsonArrayConst source = root["programs"].is<JsonArrayConst>() ? root["programs"].as<JsonArrayConst>() : JsonArrayConst();
    if (source.isNull()) return ApiError("нет массива programs");

    ProgramRecipe next[kCapacity] = {};
    int nextCount = 0;
    for (JsonObjectConst entry : source) {
      if (nextCount >= kCapacity) return ApiError("не больше 16 программ");
      String error;
      if (!ParseRecipe(entry, next[nextCount], error)) return ApiError(error);
      for (int j = 0; j < nextCount; j++) {
        if (strcmp(next[j].id, next[nextCount].id) == 0) return ApiError(String("повторяется id программы «") + next[nextCount].id + "»");
      }
      nextCount++;
    }
    if (nextCount < 1) return ApiError("нужна хотя бы одна программа");

    // Очередь и выбранный рецепт сохраняем по id, даже если номера изменились.
    char previousQueue[kCapacity][12] = {};
    int previousQueueCount = queueCount_;
    for (int i = 0; i < queueCount_; i++) CopyText(previousQueue[i], 12, recipes_[queue_[i]].id);
    char activeId[12] = {};
    if (count_ > 0) CopyText(activeId, sizeof(activeId), recipes_[preset_].id);

    ProgramRecipe backup[kCapacity];
    memcpy(backup, recipes_, sizeof(backup));
    int backupCount = count_;
    uint8_t backupQueue[kCapacity];
    memcpy(backupQueue, queue_, sizeof(backupQueue));
    int backupQueueCount = queueCount_;
    bool backupQueueEnabled = queueEnabled_;
    int backupPreset = preset_;
    bool backupDone = done_;
    int backupPhase = phase_;
    float backupTarget = target_;
    String backupStatus = status_;

    memcpy(recipes_, next, sizeof(next));
    count_ = nextCount;

    int remapped[kCapacity] = {};
    int remappedCount = 0;
    for (int i = 0; i < previousQueueCount; i++) {
      for (int j = 0; j < count_; j++) {
        if (strcmp(previousQueue[i], recipes_[j].id) == 0) { remapped[remappedCount++] = j; break; }
      }
    }
    for (int i = 0; i < remappedCount; i++) queue_[i] = static_cast<uint8_t>(remapped[i]);
    queueCount_ = remappedCount;
    if (queueCount_ == 0) queueEnabled_ = false;
    preset_ = FindId(activeId);
    if (preset_ < 0) preset_ = 0;
    phase_ = 0;
    done_ = false;
    target_ = recipes_[preset_].tempC;
    status_ = "ожидание";
    progress_ = 0;
    remaining_ = 0;

    if (!SavePersistent()) {
      memcpy(recipes_, backup, sizeof(backup));
      count_ = backupCount;
      memcpy(queue_, backupQueue, sizeof(backupQueue));
      queueCount_ = backupQueueCount;
      queueEnabled_ = backupQueueEnabled;
      preset_ = backupPreset;
      done_ = backupDone;
      phase_ = backupPhase;
      target_ = backupTarget;
      status_ = backupStatus;
      return ApiError("не удалось сохранить рецепты в NVS");
    }
    return apiProgramsJson();
  }

  String ApiSelect(const String& body) {
    if (IsRunning()) return ApiError("нельзя выбрать рецепт во время выполнения");
    JsonDocument doc;
    if (deserializeJson(doc, body) != DeserializationError::Ok || !doc.is<JsonObjectConst>()) return ApiError("нужен JSON: id или index");
    JsonObjectConst root = doc.as<JsonObjectConst>();
    int index = -1;
    const char* id = root["id"] | "";
    if (strlen(id) > 0) {
      index = FindId(id);
    } else if (!root["index"].isNull()) {
      index = root["index"].as<int>();
    }
    if (index < 0 || index >= count_) return ApiError("рецепт не найден");
    SelectIndex(index, true);
    return apiProgramsJson();
  }

  String ApiQueue(const String& body) {
    if (IsRunning()) return ApiError("очередь изменяется только на остановленной программе");
    JsonDocument doc;
    if (deserializeJson(doc, body) != DeserializationError::Ok || !doc.is<JsonObjectConst>()) return ApiError("нужен JSON-объект очереди");
    JsonObjectConst root = doc.as<JsonObjectConst>();
    uint8_t nextQueue[kCapacity] = {};
    int nextCount = 0;
    bool hasQueue = root["queue"].is<JsonArrayConst>();
    if (hasQueue) {
      for (JsonObjectConst step : root["queue"].as<JsonArrayConst>()) {
        if (nextCount >= kCapacity) return ApiError("не больше 16 шагов очереди");
        const char* kind = step["kind"] | "";
        const char* id = step["programId"] | "";
        if (strcmp(kind, "program") != 0) return ApiError("в очереди допустимы только программы");
        int index = FindId(id);
        if (index < 0) return ApiError(String("в очереди нет рецепта «") + id + "»");
        if (strstr(id, ",") != nullptr) return ApiError("id рецепта содержит запятую");
        nextQueue[nextCount++] = static_cast<uint8_t>(index);
      }
    }
    bool hasEnabled = !root["enabled"].isNull() || !root["queueEnabled"].isNull();
    bool enabled = !root["enabled"].isNull() ? root["enabled"].as<bool>() : root["queueEnabled"].as<bool>();
    uint8_t backupQueue[kCapacity];
    memcpy(backupQueue, queue_, sizeof(backupQueue));
    int backupCount = queueCount_;
    bool backupEnabled = queueEnabled_;
    if (hasQueue) { memcpy(queue_, nextQueue, sizeof(nextQueue)); queueCount_ = nextCount; }
    if (hasEnabled) queueEnabled_ = enabled;
    if (queueCount_ == 0) queueEnabled_ = false;
    if (!SavePersistent()) {
      memcpy(queue_, backupQueue, sizeof(backupQueue));
      queueCount_ = backupCount;
      queueEnabled_ = backupEnabled;
      return ApiError("не удалось сохранить очередь в NVS");
    }
    return apiProgramsJson();
  }

  const char* presets_;
  int defaultCount_;
  float tolerance_;
  uint32_t purgeTimeoutMs_;

  ProgramRecipe recipes_[kCapacity] = {};
  int count_ = 0;
  int preset_ = 0;
  uint8_t queue_[kCapacity] = {};
  int queueCount_ = 0;
  bool queueEnabled_ = false;
  int queuePos_ = -1;

  int phase_ = 0;
  bool start_ = false, prevStart_ = false;
  bool reset_ = false, prevReset_ = false;
  bool hmiStart_ = false, hmiReset_ = false;
  bool sensorValid_ = false;
  bool fault_ = false;
  float temperature_ = NAN;
  float target_ = 0;
  bool heating_ = false;
  bool done_ = false;
  bool purgeActive_ = false;
  bool purgeAtTemp_ = false;
  float remaining_ = 0;
  float progress_ = 0;
  String status_;
  uint32_t runStart_ = 0;
  uint32_t holdStart_ = 0;
  uint32_t purgeHoldStart_ = 0;
};
