/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Buzzer {
 public:
  Buzzer(int pin, bool activeHigh) : pin_(pin), activeHigh_(activeHigh) {}
  void begin() { g_hal->pinModeOutput(pin_); set(false); }
  void update(uint32_t) { g_hal->digitalWrite(pin_, activeHigh_ ? on_ : !on_); }
  void set(bool value) { on_ = value; }
  void toggle() { on_ = !on_; }
  bool isOn() const { return on_; }
 private:
  int pin_; bool activeHigh_; bool on_ = false;
};
