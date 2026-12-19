/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Adc {
 public:
  Adc(int pin, float outMin, float outMax) : pin_(pin), outMin_(outMin), outMax_(outMax) {}
  void begin() { g_hal->pinModeInput(pin_, false); g_hal->analogReadResolution(12); }
  void update(uint32_t) {
    raw_ = g_hal->analogRead(pin_);
    value_ = outMin_ + (outMax_ - outMin_) * raw_ / 4095.0f;
  }
  int raw() const { return raw_; }
  float value() const { return value_; }
 private:
  int pin_; float outMin_; float outMax_; int raw_ = 0; float value_ = 0;
};
