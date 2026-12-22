/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Purge {
 public:
  Purge(float targetC, uint32_t holdSeconds, uint32_t timeoutSeconds)
      : target_(targetC), holdMs_(holdSeconds * 1000UL), timeoutMs_(timeoutSeconds * 1000UL) {}
  void begin() {}
  void setStart(bool value) { in_ = value; }
  void setTemperature(float value) { temperature_ = value; }
  float target() const { return target_; }
  void setTarget(float value) {
    if (!isfinite(value)) return;
    target_ = value < 0.0f ? 0.0f : (value > 125.0f ? 125.0f : value);
  }
  void update(uint32_t now) {
    if (!in_) {
      phase_ = 0;
      done_ = false;
      atTemp_ = false;
      return;
    }
    if (phase_ == 0) { phase_ = 1; startMs_ = now; holdStart_ = 0; }
    atTemp_ = !isnan(temperature_) && temperature_ >= target_;
    if (phase_ == 1) {
      if (atTemp_) { phase_ = 2; holdStart_ = now; }
      else if (now - startMs_ >= timeoutMs_) { done_ = true; phase_ = 3; }
    } else if (phase_ == 2) {
      if (now - holdStart_ >= holdMs_) { done_ = true; phase_ = 3; }
    }
  }
  bool done() const { return done_; }
  bool atTemp() const { return atTemp_; }
 private:
  float target_;
  float temperature_ = NAN;
  uint32_t holdMs_;
  uint32_t timeoutMs_;
  bool in_ = false;
  bool done_ = false;
  bool atTemp_ = false;
  int phase_ = 0;
  uint32_t startMs_ = 0;
  uint32_t holdStart_ = 0;
};
