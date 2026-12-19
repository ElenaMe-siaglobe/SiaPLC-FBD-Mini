/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Button {
 public:
  Button(int pin, bool activeLow, bool pullup, uint16_t debounceMs, uint16_t longMs)
      : pin_(pin), activeLow_(activeLow), pullup_(pullup), debounceMs_(debounceMs), longMs_(longMs) {}
  void begin() { g_hal->pinModeInput(pin_, pullup_); }
  void update(uint32_t now) {
    short_ = false;
    long_ = false;
    bool raw = g_hal->digitalRead(pin_) != 0;
    bool level = activeLow_ ? !raw : raw;
    if (level != pending_) { pending_ = level; changedAt_ = now; }
    if (pending_ != stable_ && now - changedAt_ >= debounceMs_) {
      bool next = pending_;
      if (next && !stable_) { pressStart_ = now; longFired_ = false; }
      if (!next && stable_ && !longFired_) { short_ = true; }
      stable_ = next;
    }
    if (stable_ && !longFired_ && now - pressStart_ >= longMs_) {
      long_ = true;
      longFired_ = true;
    }
  }
  bool pressed() const { return stable_; }
  bool shortPress() const { return short_; }
  bool longPress() const { return long_; }
 private:
  int pin_; bool activeLow_; bool pullup_; uint16_t debounceMs_; uint16_t longMs_;
  bool pending_ = false; bool stable_ = false; bool short_ = false; bool long_ = false;
  bool longFired_ = false; uint32_t changedAt_ = 0; uint32_t pressStart_ = 0;
};
