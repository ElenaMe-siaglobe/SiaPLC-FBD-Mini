/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Tp {
 public:
  explicit Tp(uint32_t delayMs) : delayMs_(delayMs) {}
  void begin() {}
  void setIn(bool value) {
    if (value && !prev_ && !active_) { active_ = true; startPending_ = true; }
    prev_ = value;
  }
  void update(uint32_t now) {
    if (startPending_) { start_ = now; startPending_ = false; }
    if (!active_) { q_ = false; et_ = 0; return; }
    et_ = now - start_;
    q_ = et_ < delayMs_;
    if (!q_) { active_ = false; et_ = delayMs_; }
  }
  bool q() const { return q_; }
  uint32_t et() const { return et_; }
 private:
  uint32_t delayMs_; bool prev_ = false; bool active_ = false; bool startPending_ = false;
  bool q_ = false; uint32_t et_ = 0; uint32_t start_ = 0;
};
