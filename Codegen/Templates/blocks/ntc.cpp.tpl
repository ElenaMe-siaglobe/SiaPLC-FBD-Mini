/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class NtcSensor {
 public:
  NtcSensor(int pin, double r25, double beta, double divider)
      : pin_(pin), r25_(r25), beta_(beta), divider_(divider), temperature_(NAN) {}
  void begin() { g_hal->pinModeInput(pin_, false); g_hal->analogReadResolution(12); }
  void update(uint32_t) {
    if (benchFault_) { temperature_ = NAN; valid_ = false; return; }
    if (benchTemperatureSet_) { temperature_ = benchTemperature_; valid_ = true; return; }
    int raw = g_hal->analogRead(pin_);
    if (raw <= 0 || raw >= 4095) { temperature_ = NAN; valid_ = false; return; }
    double resistance = divider_ * (4095.0 - raw) / raw;
    double kelvin = 1.0 / (1.0 / 298.15 + log(resistance / r25_) / beta_);
    float value = static_cast<float>(kelvin - 273.15);
    valid_ = isfinite(value) != 0;
    temperature_ = valid_ ? value : NAN;
  }
  bool valid() const { return valid_; }
  float temperature() const { return temperature_; }
  // Стендовый режим: подмена только чтения датчика, логика/защиты работают.
  void benchSetTemperature(float value) { benchTemperature_ = value; benchTemperatureSet_ = true; benchFault_ = false; }
  void benchSetFault(bool value) { benchFault_ = value; }
  void benchClear() { benchTemperatureSet_ = false; benchFault_ = false; }
 private:
  int pin_; double r25_; double beta_; double divider_; float temperature_; bool valid_ = false;
  bool benchTemperatureSet_ = false;
  bool benchFault_ = false;
  float benchTemperature_ = 0;
};
