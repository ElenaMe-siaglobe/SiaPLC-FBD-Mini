/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ChangeNumberBlock {
 public:
  explicit ChangeNumberBlock(float epsilon) : epsilon_(epsilon < 0 ? -epsilon : epsilon) {}
  void begin() { started_ = false; pulse_ = false; }
  void setIn(float value) { in_ = value; }
  void update(uint32_t) {
    if (!started_) { prev_ = in_; started_ = true; pulse_ = false; return; }
    float diff = in_ - prev_;
    if (diff < 0) { diff = -diff; }
    pulse_ = diff > epsilon_;
    if (pulse_) { prev_ = in_; }
  }
  bool pulse() const { return pulse_; }
 private:
  float epsilon_;
  float in_ = 0;
  float prev_ = 0;
  bool started_ = false;
  bool pulse_ = false;
};
