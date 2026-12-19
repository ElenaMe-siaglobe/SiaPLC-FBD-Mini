/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Hcsr04 {
 public:
  Hcsr04(int trigPin, int echoPin) : trigPin_(trigPin), echoPin_(echoPin) {}
  void begin() {
    g_hal->pinModeOutput(trigPin_);
    g_hal->pinModeInput(echoPin_, false);
    g_hal->digitalWrite(trigPin_, false);
  }
  void update(uint32_t now) {
    if (state_ == 0) {
      if (now - cycleMs_ < 100) return;
      cycleMs_ = now;
      g_hal->digitalWrite(trigPin_, true);
      pulseAt_ = now;
      state_ = 1;
      return;
    }
    if (state_ == 1) {
      if (now - pulseAt_ < 1) return;
      g_hal->digitalWrite(trigPin_, false);
      echoAt_ = now;
      state_ = 2;
      return;
    }
    bool echo = g_hal->digitalRead(echoPin_) != 0;
    if (state_ == 2) {
      if (echo) { echoStart_ = now; state_ = 3; }
      else if (now - echoAt_ > 50) { distanceCm_ = NAN; state_ = 0; }
      return;
    }
    if (echo) {
      if (now - echoStart_ > 100) { distanceCm_ = NAN; state_ = 0; }
      return;
    }
    uint32_t duration = now - echoStart_;
    distanceCm_ = duration > 0 ? duration * 0.0343f / 2.0f : NAN;
    state_ = 0;
  }
  float distanceCm() const { return distanceCm_; }
 private:
  int trigPin_; int echoPin_; int state_ = 0;
  uint32_t cycleMs_ = 0; uint32_t pulseAt_ = 0; uint32_t echoAt_ = 0; uint32_t echoStart_ = 0;
  float distanceCm_ = NAN;
};
