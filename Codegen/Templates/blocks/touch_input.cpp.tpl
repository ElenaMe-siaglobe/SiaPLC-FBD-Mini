/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class TouchInput {
 public:
  TouchInput(uint8_t pin, uint16_t threshold, uint32_t pollMs)
      : pin_(pin), threshold_(threshold), pollMs_(pollMs == 0 ? 30 : pollMs) {}
  void begin() {
    g_hal->pinModeInput(pin_, false);
    lastMs_ = g_hal->millis();
    readTouch();
  }
  void update(uint32_t now) {
    if ((uint32_t)(now - lastMs_) < pollMs_) { return; }
    lastMs_ = now;
    readTouch();
  }
  bool pressed() const { return pressed_; }
  int value() const { return value_; }
 private:
  void readTouch() {
    value_ = g_hal->touchRead(pin_);
    pressed_ = value_ < static_cast<int>(threshold_);
  }
  uint8_t pin_;
  uint16_t threshold_;
  uint32_t pollMs_;
  uint32_t lastMs_ = 0;
  int value_ = 100000;
  bool pressed_ = false;
};
