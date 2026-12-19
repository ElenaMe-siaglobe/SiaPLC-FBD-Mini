/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class SegGpioDisplay {
 public:
  SegGpioDisplay(uint8_t a, uint8_t b, uint8_t c, uint8_t d, uint8_t e, uint8_t f, uint8_t g, uint8_t dp,
                 uint8_t dig1, uint8_t dig2, uint8_t dig3, uint8_t dig4, bool commonAnode, bool leadingZeros)
      : commonAnode_(commonAnode), leadingZeros_(leadingZeros) {
    segments_[0] = a; segments_[1] = b; segments_[2] = c; segments_[3] = d;
    segments_[4] = e; segments_[5] = f; segments_[6] = g; dpPin_ = dp;
    digits_[0] = dig1; digits_[1] = dig2; digits_[2] = dig3; digits_[3] = dig4;
  }
  void begin() {
    for (int index = 0; index < 7; ++index) {
      g_hal->pinModeOutput(segments_[index]);
      g_hal->digitalWrite(segments_[index], !commonAnode_);
    }
    g_hal->pinModeOutput(dpPin_);
    g_hal->digitalWrite(dpPin_, !commonAnode_);
    for (int index = 0; index < 4; ++index) {
      g_hal->pinModeOutput(digits_[index]);
      g_hal->digitalWrite(digits_[index], !commonAnode_);
    }
  }
  void setValue(float value) { value_ = value; }
  void setColon(bool value) { colon_ = value; }
  float value() const { return value_; }
  bool colon() const { return colon_; }
  void update(uint32_t) {
    int number = static_cast<int>(lroundf(value_));
    if (number < 0) { number = 0; }
    if (number > 9999) { number = 9999; }
    uint8_t segments[4] = {0, 0, 0, 0};
    for (int index = 3; index >= 0; --index) {
      segments[index] = segmentOf(number % 10);
      number /= 10;
    }
    if (!leadingZeros_) {
      bool significant = false;
      for (int index = 0; index < 3; ++index) {
        if (segments[index] != 0) { significant = true; }
        if (!significant) { segments[index] = 0; }
      }
    }
    if (colon_) { segments[1] |= 0x80; }
    for (int index = 0; index < 4; ++index) {
      displayDigit(index, segments[index]);
    }
  }
 private:
  static uint8_t segmentOf(int digit) {
    static const uint8_t table[10] = {0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F};
    return digit >= 0 && digit <= 9 ? table[digit] : 0x00;
  }
  void displayDigit(int index, uint8_t value) {
    for (int index2 = 0; index2 < 4; ++index2) {
      g_hal->digitalWrite(digits_[index2], !commonAnode_);
    }
    for (int bit = 0; bit < 7; ++bit) {
      bool on = (value & (1U << bit)) != 0;
      g_hal->digitalWrite(segments_[bit], commonAnode_ ? !on : on);
    }
    bool point = (value & 0x80) != 0;
    g_hal->digitalWrite(dpPin_, commonAnode_ ? !point : point);
    g_hal->digitalWrite(digits_[index], commonAnode_);
  }
  uint8_t segments_[7];
  uint8_t dpPin_;
  uint8_t digits_[4];
  bool commonAnode_, leadingZeros_;
  float value_ = 0;
  bool colon_ = false;
};
