/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class DigitalOutput {
 public:
  DigitalOutput(int pin, bool activeLow) : pin_(pin), activeLow_(activeLow) {}
  void begin() { g_hal->pinModeOutput(pin_); set(false); }
  void update(uint32_t) {}
  void set(bool value) {
    on_ = value;
    g_hal->digitalWrite(pin_, activeLow_ ? !value : value);
  }
  void toggle() { set(!on_); }
  bool isOn() const { return on_; }
 private:
  int pin_; bool activeLow_; bool on_ = false;
};
