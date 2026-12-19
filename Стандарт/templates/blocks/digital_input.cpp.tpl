/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class DigitalInput {
 public:
  DigitalInput(int pin, bool activeLow, bool pullup, uint16_t debounceMs)
      : pin_(pin), activeLow_(activeLow), pullup_(pullup), debounceMs_(debounceMs) {}
  void begin() { g_hal->pinModeInput(pin_, pullup_); }
  void update(uint32_t now) {
    bool raw = g_hal->digitalRead(pin_) != 0;
    bool level = activeLow_ ? !raw : raw;
    if (level != pending_) { pending_ = level; changedAt_ = now; }
    if (pending_ != stable_ && now - changedAt_ >= debounceMs_) { stable_ = pending_; }
  }
  bool value() const { return stable_; }
 private:
  int pin_; bool activeLow_; bool pullup_; uint16_t debounceMs_;
  bool pending_ = false; bool stable_ = false; uint32_t changedAt_ = 0;
};
