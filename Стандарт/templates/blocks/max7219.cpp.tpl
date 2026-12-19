/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Max7219Display {
 public:
  Max7219Display(uint8_t din, uint8_t clk, uint8_t cs, uint8_t brightness, uint8_t digits, bool leadingZeros)
      : din_(din), clk_(clk), cs_(cs), brightness_(brightness > 15 ? 15 : brightness),
        digits_(digits < 1 ? 1 : (digits > 8 ? 8 : digits)), leadingZeros_(leadingZeros) {}
  void begin() {
    g_hal->pinModeOutput(din_);
    g_hal->pinModeOutput(clk_);
    g_hal->pinModeOutput(cs_);
    g_hal->digitalWrite(clk_, false);
    g_hal->digitalWrite(cs_, true);
    write(0x0F, 0x00);
    write(0x0B, static_cast<uint8_t>(digits_ - 1));
    write(0x09, 0x00);
    write(0x0A, brightness_);
    write(0x0C, 0x01);
    writeSegments();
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
    if (number == lastValue_ && colon_ == lastColon_) { return; }
    lastValue_ = number;
    lastColon_ = colon_;
    writeSegments();
  }
 private:
  static uint8_t segmentOf(int digit) {
    static const uint8_t table[10] = {0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F};
    return digit >= 0 && digit <= 9 ? table[digit] : 0x00;
  }
  void write(uint8_t reg, uint8_t data) {
    g_hal->digitalWrite(cs_, false);
    uint16_t value = (static_cast<uint16_t>(reg) << 8) | data;
    for (int bit = 15; bit >= 0; --bit) {
      g_hal->digitalWrite(clk_, false);
      g_hal->digitalWrite(din_, (value >> bit) & 0x01);
      g_hal->delayMicroseconds(1);
      g_hal->digitalWrite(clk_, true);
      g_hal->delayMicroseconds(1);
    }
    g_hal->digitalWrite(cs_, true);
  }
  void writeSegments() {
    int number = lastValue_;
    uint8_t digits[8] = {0, 0, 0, 0, 0, 0, 0, 0};
    for (int index = static_cast<int>(digits_) - 1; index >= 0; --index) {
      digits[index] = segmentOf(number % 10);
      number /= 10;
    }
    if (!leadingZeros_) {
      bool significant = false;
      for (int index = 0; index < static_cast<int>(digits_) - 1; ++index) {
        if (digits[index] != 0) { significant = true; }
        if (!significant) { digits[index] = 0; }
      }
    }
    if (colon_ && digits_ > 1) { digits[digits_ / 2 - 1] |= 0x80; }
    for (int index = 0; index < static_cast<int>(digits_); ++index) {
      write(static_cast<uint8_t>(digits_ - index), digits[index]);
    }
  }
  uint8_t din_;
  uint8_t clk_;
  uint8_t cs_;
  uint8_t brightness_;
  uint8_t digits_;
  bool leadingZeros_;
  float value_ = 0;
  bool colon_ = false;
  int lastValue_ = -1;
  bool lastColon_ = false;
};
