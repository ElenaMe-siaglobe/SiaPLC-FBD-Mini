/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class PiezoBuzzer {
 public:
  explicit PiezoBuzzer(uint8_t pin) : pin_(pin) {}
  void begin() { g_hal->pinModeOutput(pin_); g_hal->digitalWrite(pin_, false); }
  void setOn(bool value) { on_ = value; }
  void setFreq(int value) { freq_ = value; }
  void setDuration(int value) { durationMs_ = value; }
  void update(uint32_t now) {
    if (!on_ || freq_ <= 0) {
      if (sounding_) { noTone(pin_); sounding_ = false; }
      return;
    }
    if (!sounding_ || freq_ != soundingFreq_ || durationMs_ != soundingDuration_) {
      tone(pin_, static_cast<unsigned int>(freq_), durationMs_ > 0 ? static_cast<unsigned long>(durationMs_) : 0UL);
      sounding_ = true;
      soundingFreq_ = freq_;
      soundingDuration_ = durationMs_;
      startedMs_ = now;
      return;
    }
    if (durationMs_ > 0 && static_cast<uint32_t>(now - startedMs_) >= static_cast<uint32_t>(durationMs_)) {
      sounding_ = false;
    }
  }
  bool on() const { return on_; }
  bool isOn() const { return on_; }
  int freq() const { return freq_; }
  int durationMs() const { return durationMs_; }
 private:
  uint8_t pin_;
  bool on_ = false;
  int freq_ = 0;
  int durationMs_ = 200;
  bool sounding_ = false;
  int soundingFreq_ = 0;
  int soundingDuration_ = 0;
  uint32_t startedMs_ = 0;
};
