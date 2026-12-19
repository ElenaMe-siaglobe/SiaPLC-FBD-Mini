/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class DcMotor {
 public:
  DcMotor(uint8_t pwmPin, uint8_t channel, uint32_t frequency, uint8_t resolution, int8_t dirPin, bool invertDir)
      : pwmPin_(pwmPin), channel_(channel), frequency_(frequency), resolution_(resolution > 14 ? 14 : resolution),
        dirPin_(dirPin), invertDir_(invertDir) {
    maxDuty_ = (1UL << resolution_) - 1UL;
  }
  void begin() {
    g_hal->pwmSetup(channel_, frequency_, resolution_);
    g_hal->pwmAttach(pwmPin_, channel_);
    if (dirPin_ >= 0) {
      g_hal->pinModeOutput(dirPin_);
      g_hal->digitalWrite(dirPin_, false);
    }
  }
  void setSpeed(float value) { speed_ = value; }
  void setEnabled(bool value) { enabled_ = value; }
  void update(uint32_t) {
    float speed = speed_;
    if (speed > 1) { speed = 1; }
    if (speed < -1) { speed = -1; }
    bool forward = speed >= 0;
    if (!enabled_) { g_hal->pwmWrite(channel_, 0); return; }
    if (dirPin_ >= 0) {
      g_hal->digitalWrite(dirPin_, invertDir_ ? forward : !forward);
    }
    float magnitude = forward ? speed : -speed;
    g_hal->pwmWrite(channel_, static_cast<uint32_t>(magnitude * static_cast<float>(maxDuty_)));
  }
  float speed() const { return speed_; }
  bool enabled() const { return enabled_; }
 private:
  uint8_t pwmPin_, channel_;
  uint32_t frequency_;
  uint8_t resolution_;
  int8_t dirPin_;
  bool invertDir_;
  uint32_t maxDuty_ = 255;
  float speed_ = 0;
  bool enabled_ = false;
};
