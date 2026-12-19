/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class SpeedCounterBlock {
 public:
  SpeedCounterBlock(uint32_t windowMs, uint32_t ppr)
      : windowMs_(windowMs == 0 ? 1000 : windowMs), ppr_(ppr == 0 ? 1 : ppr) {}
  void begin() { lastMs_ = g_hal->millis(); count_ = 0; }
  void setPulse(bool value) { pulse_ = value; }
  void update(uint32_t now) {
    if (pulse_ && !prev_) { count_++; }
    prev_ = pulse_;
    uint32_t elapsed = static_cast<uint32_t>(now - lastMs_);
    if (elapsed < windowMs_) { return; }
    hz_ = static_cast<float>(count_) * 1000.0f / static_cast<float>(elapsed);
    periodMs_ = count_ > 0 ? static_cast<int>(elapsed / count_) : 0;
    rpm_ = hz_ * 60.0f / static_cast<float>(ppr_);
    count_ = 0;
    lastMs_ = now;
  }
  float hz() const { return hz_; }
  float rpm() const { return rpm_; }
  int periodMs() const { return periodMs_; }
 private:
  uint32_t windowMs_;
  uint32_t ppr_;
  uint32_t lastMs_ = 0;
  uint32_t count_ = 0;
  bool pulse_ = false;
  bool prev_ = false;
  float hz_ = 0;
  float rpm_ = 0;
  int periodMs_ = 0;
};
