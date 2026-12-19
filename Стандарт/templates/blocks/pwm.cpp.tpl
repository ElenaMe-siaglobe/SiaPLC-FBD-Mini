/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class PwmOut {
 public:
  PwmOut(int pin, int channel, uint32_t frequency, uint8_t resolution)
      : pin_(pin), channel_(channel), frequency_(frequency), resolution_(resolution) {}
  void begin() {
    g_hal->pwmSetup(channel_, frequency_, resolution_);
    g_hal->pwmAttach(pin_, channel_);
    setDuty(0);
  }
  void update(uint32_t) {
    uint32_t maxDuty = (1UL << resolution_) - 1;
    float duty = duty_ < 0 ? 0 : (duty_ > 100 ? 100 : duty_);
    g_hal->pwmWrite(channel_, (uint32_t)(maxDuty * duty / 100.0));
  }
  void setDuty(float value) { duty_ = value; }
  float duty() const { return duty_; }
 private:
  int pin_; int channel_; uint32_t frequency_; uint8_t resolution_; float duty_ = 0;
};
