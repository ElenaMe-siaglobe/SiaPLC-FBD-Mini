/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ProgramRun {
 public:
  ProgramRun(const char* presets, int count, float toleranceC, uint32_t purgeTimeoutSeconds)
      : presets_(presets),
        count_(count > 16 ? 16 : (count < 1 ? 1 : count)),
        tolerance_(toleranceC > 0 ? toleranceC : 0.5f),
        purgeTimeoutMs_(purgeTimeoutSeconds * 1000UL) {}
  void begin() {
    for (int i = 0; i < count_; i++) { presetTemp_[i] = 100; presetDur_[i] = 600; presetPurgeTemp_[i] = 0; presetPurgeSec_[i] = 0; }
    ParsePresets();
    target_ = presetTemp_[0];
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
  void setPreset(int value) {
    if (value < 0) value = 0;
    if (value >= count_) value = count_ - 1;
    preset_ = value;
    if (phase_ == 0) { target_ = presetTemp_[preset_]; }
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
      } else if (presetPurgeSec_[preset_] > 0) {
        phase_ = 1;
        runStart_ = now;
        purgeHoldStart_ = 0;
        target_ = presetPurgeTemp_[preset_];
        purgeAtTemp_ = false;
        purgeActive_ = true;
        heating_ = true;
        status_ = "продувка";
      } else {
        phase_ = 2;
        runStart_ = now;
        target_ = presetTemp_[preset_];
        heating_ = true;
        status_ = "нагрев";
      }
    }

    switch (phase_) {
      case 1: {
        purgeActive_ = true;
        heating_ = true;
        purgeAtTemp_ = !isnan(temperature_) && temperature_ >= presetPurgeTemp_[preset_] - tolerance_;
        if (purgeAtTemp_ && purgeHoldStart_ == 0) { purgeHoldStart_ = now; }
        if (purgeHoldStart_ != 0 && now - purgeHoldStart_ >= presetPurgeSec_[preset_] * 1000UL) {
          phase_ = 2;
          runStart_ = now;
          purgeActive_ = false;
          target_ = presetTemp_[preset_];
          status_ = "нагрев";
        } else if (purgeHoldStart_ == 0 && now - runStart_ >= purgeTimeoutMs_) {
          Stop("нет продувки");
        }
        break;
      }
      case 2:
        heating_ = true;
        if (!isnan(temperature_) && temperature_ >= presetTemp_[preset_] - tolerance_) {
          phase_ = 3;
          holdStart_ = now;
          status_ = "выдержка";
        }
        break;
      case 3: {
        heating_ = true;
        uint32_t durationMs = presetDur_[preset_] * 1000UL;
        uint32_t elapsed = now - holdStart_;
        if (elapsed >= durationMs) {
          remaining_ = 0;
          progress_ = 100;
          phase_ = 4;
          done_ = true;
          heating_ = false;
          status_ = "готово";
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

 private:
  void Stop(const char* reason) {
    phase_ = 0;
    heating_ = false;
    purgeActive_ = false;
    purgeAtTemp_ = false;
    remaining_ = 0;
    progress_ = 0;
    status_ = reason;
  }
  static const char* ReadNumber(const char* p, float& out) {
    char* end = nullptr;
    double value = strtod(p, &end);
    if (end == p) { return nullptr; }
    out = static_cast<float>(value);
    return end;
  }
  void ParsePresets() {
    const char* p = presets_;
    for (int i = 0; i < count_ && p != nullptr && *p != 0; i++) {
      float target = 0, duration = 0, purgeTemp = 0, purgeSec = 0;
      p = ReadNumber(p, target);
      if (p != nullptr && *p == ':') { p = ReadNumber(p + 1, duration); }
      if (p != nullptr && *p == ':') { p = ReadNumber(p + 1, purgeTemp); }
      if (p != nullptr && *p == ':') { p = ReadNumber(p + 1, purgeSec); }
      if (p == nullptr) { break; }
      presetTemp_[i] = target;
      presetDur_[i] = static_cast<uint32_t>(duration);
      presetPurgeTemp_[i] = purgeTemp;
      presetPurgeSec_[i] = static_cast<uint32_t>(purgeSec);
      while (*p != 0 && *p != ';') { p++; }
      if (*p == ';') { p++; }
    }
  }

  const char* presets_;
  int count_;
  float tolerance_;
  uint32_t purgeTimeoutMs_;
  float presetTemp_[16] = {0};
  uint32_t presetDur_[16] = {0};
  float presetPurgeTemp_[16] = {0};
  uint32_t presetPurgeSec_[16] = {0};
  int preset_ = 0;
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
