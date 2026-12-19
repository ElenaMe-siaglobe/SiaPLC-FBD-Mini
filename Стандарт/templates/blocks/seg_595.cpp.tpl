/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Seg595Display {
 public:
  Seg595Display(uint8_t data, uint8_t clock, uint8_t latch, uint8_t digits, bool commonAnode, bool leadingZeros)
      : data_(data), clock_(clock), latch_(latch), digits_(digits < 1 ? 1 : (digits > 4 ? 4 : digits)),
        commonAnode_(commonAnode), leadingZeros_(leadingZeros) {}
  void begin() {
    g_hal->pinModeOutput(data_);
    g_hal->pinModeOutput(clock_);
    g_hal->pinModeOutput(latch_);
    g_hal->digitalWrite(clock_, false);
    g_hal->digitalWrite(latch_, false);
  }
  void setValue(float value) { value_ = value; }
  void setColon(bool value) { colon_ = value; }
  float value() const { return value_; }
  bool colon() const { return colon_; }
  void update(uint32_t) {
    int number = static_cast<int>(lroundf(value_));
    if (number < 0) { number = 0; }
    int limit = 1; for (uint8_t i = 0; i < digits_; ++i) { limit *= 10; }
    if (number >= limit) { number = limit - 1; }
    uint8_t segments[4] = {0, 0, 0, 0};
    for (int index = static_cast<int>(digits_) - 1; index >= 0; --index) {
      segments[index] = segmentOf(number % 10);
      number /= 10;
    }
    if (!leadingZeros_) {
      bool significant = false;
      for (int index = 0; index < static_cast<int>(digits_) - 1; ++index) {
        if (segments[index] != 0) { significant = true; }
        if (!significant) { segments[index] = 0; }
      }
    }
    if (colon_ && digits_ > 1) { segments[digits_ / 2 - 1] |= 0x80; }
    for (int index = 0; index < static_cast<int>(digits_); ++index) {
      scan(index, segments[index]);
    }
  }
 private:
  static uint8_t segmentOf(int digit) {
    static const uint8_t table[10] = {0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F};
    return digit >= 0 && digit <= 9 ? table[digit] : 0x00;
  }
  void shiftByte(uint8_t value) {
    for (int bit = 0; bit < 8; ++bit) {
      g_hal->digitalWrite(data_, (value & 0x80) != 0);
      value <<= 1;
      g_hal->digitalWrite(clock_, true);
      g_hal->delayMicroseconds(1);
      g_hal->digitalWrite(clock_, false);
    }
  }
  void latch() {
    g_hal->digitalWrite(latch_, true);
    g_hal->delayMicroseconds(1);
    g_hal->digitalWrite(latch_, false);
  }
  void scan(int index, uint8_t segments) {
    uint8_t digitMask = static_cast<uint8_t>(~static_cast<uint8_t>(1U << index));
    uint8_t outgoingSegments = commonAnode_ ? static_cast<uint8_t>(~segments) : segments;
    uint8_t outgoingDigits = commonAnode_ ? digitMask : static_cast<uint8_t>(1U << index);
    shiftByte(outgoingSegments);
    shiftByte(outgoingDigits);
    latch();
  }
  uint8_t data_, clock_, latch_, digits_;
  bool commonAnode_, leadingZeros_;
  float value_ = 0;
  bool colon_ = false;
};
