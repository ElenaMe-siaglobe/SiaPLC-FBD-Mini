/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Tof {
 public:
  explicit Tof(uint32_t delayMs) : delayMs_(delayMs) {}
  void begin() {}
  void setIn(bool value) { in_ = value; }
  void update(uint32_t now) {
    if (in_) { q_ = true; et_ = 0; running_ = false; return; }
    if (!q_) { et_ = 0; return; }
    // Явный флаг вместо start_ == 0: ноль - законное значение времени.
    if (!running_) { running_ = true; start_ = now; }
    et_ = now - start_;
    if (et_ >= delayMs_) { q_ = false; et_ = delayMs_; }
  }
  bool q() const { return q_; }
  uint32_t et() const { return et_; }
 private:
  uint32_t delayMs_; bool in_ = false; bool q_ = false;
  uint32_t et_ = 0; uint32_t start_ = 0; bool running_ = false;
};
