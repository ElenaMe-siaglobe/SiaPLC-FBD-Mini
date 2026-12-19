/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Blink {
 public:
  explicit Blink(uint32_t periodMs) : periodMs_(periodMs) {}
  void begin() {}
  // Время приходит из update(now), а не из millis(): так стенд (IHal/BenchHal)
  // управляет ходом времени и перемоткой при тестировании.
  void update(uint32_t now) {
    if (!running_) { running_ = true; start_ = now; return; }
    if (now - start_ >= periodMs_) { start_ = now; on_ = !on_; }
  }
  bool q() const { return on_; }
 private:
  uint32_t periodMs_;
  uint32_t start_ = 0;
  bool on_ = false;
  bool running_ = false;
};
