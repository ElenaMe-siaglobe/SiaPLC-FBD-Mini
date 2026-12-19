/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class RgbLed {
 public:
  RgbLed(uint8_t rPin, uint8_t gPin, uint8_t bPin, uint8_t rChannel, uint8_t gChannel, uint8_t bChannel,
         uint32_t frequency, uint8_t resolution)
      : rPin_(rPin), gPin_(gPin), bPin_(bPin), rChannel_(rChannel), gChannel_(gChannel), bChannel_(bChannel),
        frequency_(frequency), resolution_(resolution > 14 ? 14 : resolution) {
    maxDuty_ = (1UL << resolution_) - 1UL;
  }
  void begin() {
    g_hal->pwmSetup(rChannel_, frequency_, resolution_);
    g_hal->pwmSetup(gChannel_, frequency_, resolution_);
    g_hal->pwmSetup(bChannel_, frequency_, resolution_);
    g_hal->pwmAttach(rPin_, rChannel_);
    g_hal->pwmAttach(gPin_, gChannel_);
    g_hal->pwmAttach(bPin_, bChannel_);
  }
  void setR(float value) { r_ = value; }
  void setG(float value) { g_ = value; }
  void setB(float value) { b_ = value; }
  void update(uint32_t) {
    g_hal->pwmWrite(rChannel_, dutyOf(r_));
    g_hal->pwmWrite(gChannel_, dutyOf(g_));
    g_hal->pwmWrite(bChannel_, dutyOf(b_));
  }
  float r() const { return r_; }
  float g() const { return g_; }
  float b() const { return b_; }
 private:
  uint32_t dutyOf(float value) const {
    if (value <= 0) { return 0; }
    if (value >= 1) { return maxDuty_; }
    return static_cast<uint32_t>(value * static_cast<float>(maxDuty_));
  }
  uint8_t rPin_, gPin_, bPin_, rChannel_, gChannel_, bChannel_;
  uint32_t frequency_;
  uint8_t resolution_;
  uint32_t maxDuty_ = 255;
  float r_ = 0, g_ = 0, b_ = 0;
};
