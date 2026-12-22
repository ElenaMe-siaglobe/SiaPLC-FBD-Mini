/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class PulseGen {
 public:
  PulseGen(uint32_t onMs, uint32_t offMs) : onMs_(onMs), offMs_(offMs) {}
  // Время берём у HAL: в стенде это виртуальные часы, а не реальные.
  void begin() { lastMs_ = g_hal->millis(); }
  void setEnable(bool value) { enable_ = value; }
  uint32_t onMs() const { return onMs_; }
  uint32_t offMs() const { return offMs_; }
  void setOnMs(uint32_t value) { onMs_ = value < 100UL ? 100UL : (value > 10000UL ? 10000UL : value); }
  void setOffMs(uint32_t value) { offMs_ = value < 100UL ? 100UL : (value > 10000UL ? 10000UL : value); }
  void update(uint32_t now) {
    if (!enable_) { q_ = false; lastMs_ = now; return; }
    uint32_t interval = q_ ? offMs_ : onMs_;
    if (interval == 0) { interval = 1; }
    if (now - lastMs_ >= interval) { q_ = !q_; lastMs_ = now; }
  }
  bool q() const { return q_; }
 private:
  bool enable_ = false; bool q_ = false; uint32_t onMs_; uint32_t offMs_; uint32_t lastMs_ = 0;
};
