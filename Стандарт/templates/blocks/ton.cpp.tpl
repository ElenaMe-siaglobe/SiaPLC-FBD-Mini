/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Ton {
 public:
  explicit Ton(uint32_t delayMs) : delayMs_(delayMs) {}
  void begin() {}
  void setIn(bool value) { in_ = value; }
  void update(uint32_t now) {
    if (!in_) { q_ = false; et_ = 0; running_ = false; return; }
    // Явный флаг вместо start_ == 0: ноль - законное значение времени.
    if (!running_) { running_ = true; start_ = now; }
    et_ = now - start_;
    if (et_ >= delayMs_) { et_ = delayMs_; q_ = true; }
  }
  bool q() const { return q_; }
  uint32_t et() const { return et_; }
 private:
  uint32_t delayMs_; bool in_ = false; bool q_ = false;
  uint32_t et_ = 0; uint32_t start_ = 0; bool running_ = false;
};
