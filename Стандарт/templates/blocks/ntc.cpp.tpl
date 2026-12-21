/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class NtcSensor {
 public:
  NtcSensor(int pin, double r25, double beta, double divider)
      : pin_(pin), r25_(r25), beta_(beta), divider_(divider), temperature_(NAN) {}
  void begin() { g_hal->pinModeInput(pin_, false); g_hal->analogReadResolution(12); }
  void update(uint32_t) {
    if (benchFault_) { temperature_ = NAN; valid_ = false; stableCount_ = 0; return; }
    if (benchTemperatureSet_) { temperature_ = benchTemperature_; valid_ = true; stableCount_ = 0; return; }
    int raw = g_hal->analogRead(pin_);
    if (raw <= 0 || raw >= 4095) { temperature_ = NAN; valid_ = false; stableCount_ = 0; return; }
    double resistance = divider_ * (4095.0 - raw) / raw;
    double kelvin = 1.0 / (1.0 / 298.15 + log(resistance / r25_) / beta_);
    float value = static_cast<float>(kelvin - 273.15);
    // Исправный NTC не может дать произвольные −77 °C из плавающего ADC.
    // Сырой отсчёт внутри 12 бит ещё не означает, что это температура:
    // сначала проверяем физические границы и устойчивость нескольких замеров.
    if (!isfinite(value) || value < kMinValidC || value > kMaxValidC) {
      valid_ = false;
      stableCount_ = 0;
      previousC_ = NAN;
      temperature_ = NAN;
      return;
    }
    stableCount_ = (stableCount_ > 0 && isfinite(previousC_) && fabs(value - previousC_) <= kMaxStepC)
        ? (stableCount_ >= kStableReadings ? kStableReadings : static_cast<uint8_t>(stableCount_ + 1)) : 1;
    previousC_ = value;
    valid_ = stableCount_ >= kStableReadings;
    temperature_ = valid_ ? value : NAN;
  }
  bool valid() const { return valid_; }
  float temperature() const { return temperature_; }
  // Стендовый режим: подмена только чтения датчика, логика/защиты работают.
  void benchSetTemperature(float value) { benchTemperature_ = value; benchTemperatureSet_ = true; benchFault_ = false; }
  void benchSetFault(bool value) { benchFault_ = value; }
  void benchClear() { benchTemperatureSet_ = false; benchFault_ = false; stableCount_ = 0; previousC_ = NAN; }
 private:
  int pin_; double r25_; double beta_; double divider_; float temperature_; bool valid_ = false;
  bool benchTemperatureSet_ = false;
  bool benchFault_ = false;
  float benchTemperature_ = 0;
  // Правдоподобный диапазон NTC и фильтр дребезга: три соседних замера
  // не должны прыгать больше чем на 5 °C. Одиночный выброс не становится
  // «измерением»; после трёх согласованных значений valid снова поднимается.
  static constexpr float kMinValidC = -55.0f;
  static constexpr float kMaxValidC = 200.0f;
  static constexpr float kMaxStepC = 5.0f;
  static constexpr uint8_t kStableReadings = 3;
  uint8_t stableCount_ = 0;
  float previousC_ = NAN;
};
