/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio / SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Плавный пуск насоса/ТЭНа: ШИМ нарастает от 0 до target за rampMs.
class SoftStart {
 public:
  explicit SoftStart(uint32_t rampMs) : rampMs_(rampMs) {}
  void begin() {
    out_ = 0;
    progress_ = 0;
    running_ = false;
    startMs_ = 0;
  }
  void setEnable(bool value) {
    if (value && !enable_) startMs_ = 0;
    enable_ = value;
  }
  void setTarget(float value) {
    target_ = value < 0.0f ? 0.0f : (value > 1.0f ? 1.0f : value);
  }
  void update(uint32_t now) {
    if (!enable_) {
      running_ = false;
      progress_ = 0;
      out_ = 0;
      return;
    }
    if (!running_) {
      running_ = true;
      startMs_ = now;
    }
    uint32_t elapsed = now - startMs_;
    float ratio = rampMs_ == 0 ? 1.0f : static_cast<float>(elapsed) / static_cast<float>(rampMs_);
    if (ratio > 1.0f) ratio = 1.0f;
    progress_ = ratio;
    out_ = target_ * ratio;
  }
  float out() const { return out_; }
  bool running() const { return running_; }
  float progress() const { return progress_; }
 private:
  uint32_t rampMs_;
  uint32_t startMs_ = 0;
  bool enable_ = false;
  bool running_ = false;
  float target_ = 1.0f;
  float out_ = 0;
  float progress_ = 0;
};
