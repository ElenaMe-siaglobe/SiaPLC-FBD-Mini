/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class BounceBlock {
 public:
  explicit BounceBlock(uint32_t debounceMs) : debounceMs_(debounceMs == 0 ? 1 : debounceMs) {}
  void begin() { candidate_ = false; out_ = false; lastChangeMs_ = g_hal->millis(); }
  void setIn(bool value) { in_ = value; }
  void update(uint32_t now) {
    if (in_ != candidate_) { candidate_ = in_; lastChangeMs_ = now; }
    if (candidate_ != out_ && (uint32_t)(now - lastChangeMs_) >= debounceMs_) { out_ = candidate_; }
  }
  bool out() const { return out_; }
 private:
  uint32_t debounceMs_;
  bool in_ = false;
  bool candidate_ = false;
  bool out_ = false;
  uint32_t lastChangeMs_ = 0;
};
