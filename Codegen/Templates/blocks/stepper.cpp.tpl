/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StepperMotor {
 public:
  StepperMotor(uint8_t stepPin, uint8_t dirPin, int8_t enablePin, bool invertDir, bool enableActiveLow, uint32_t stepsPerRev)
      : stepPin_(stepPin), dirPin_(dirPin), enablePin_(enablePin), invertDir_(invertDir),
        enableActiveLow_(enableActiveLow), stepsPerRev_(stepsPerRev == 0 ? 200 : stepsPerRev) {}
  void begin() {
    g_hal->pinModeOutput(stepPin_);
    g_hal->pinModeOutput(dirPin_);
    g_hal->digitalWrite(stepPin_, false);
    if (enablePin_ >= 0) {
      g_hal->pinModeOutput(enablePin_);
      g_hal->digitalWrite(enablePin_, enableActiveLow_ ? true : false);
    }
    lastStepUs_ = g_hal->micros();
  }
  void setTarget(int value) { target_ = value; }
  void setSpeedHz(int value) { speedHz_ = value < 1 ? 1 : (value > 5000 ? 5000 : value); }
  void setEnabled(bool value) { enabled_ = value; }
  void update(uint32_t) {
    if (!enabled_) {
      if (stepLevel_) { stepLevel_ = false; g_hal->digitalWrite(stepPin_, false); }
      moving_ = false;
      return;
    }
    if (enablePin_ >= 0) { g_hal->digitalWrite(enablePin_, enableActiveLow_ ? false : true); }

    int error = target_ - position_;
    if (error == 0) {
      if (stepLevel_) { stepLevel_ = false; g_hal->digitalWrite(stepPin_, false); }
      moving_ = false;
      return;
    }

    moving_ = true;
    bool forward = error > 0;
    g_hal->digitalWrite(dirPin_, invertDir_ ? !forward : forward);

    uint32_t speed = static_cast<uint32_t>(speedHz_);
    uint32_t halfPeriodUs = 500000UL / speed;
    if (halfPeriodUs < 200UL) { halfPeriodUs = 200UL; }
    uint32_t now = g_hal->micros();
    if ((uint32_t)(now - lastStepUs_) < halfPeriodUs) { return; }
    lastStepUs_ = now;
    stepLevel_ = !stepLevel_;
    g_hal->digitalWrite(stepPin_, stepLevel_);
    if (stepLevel_) {
      position_ += forward ? 1 : -1;
    }
  }
  int position() const { return position_; }
  bool moving() const { return moving_; }
 private:
  uint8_t stepPin_, dirPin_;
  int8_t enablePin_;
  bool invertDir_, enableActiveLow_;
  uint32_t stepsPerRev_;
  int target_ = 0;
  int position_ = 0;
  int speedHz_ = 400;
  bool enabled_ = false;
  bool moving_ = false;
  bool stepLevel_ = false;
  uint32_t lastStepUs_ = 0;
};
