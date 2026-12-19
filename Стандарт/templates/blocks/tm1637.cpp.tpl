/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Tm1637Display {
 public:
  Tm1637Display(uint8_t clk, uint8_t dio, uint8_t brightness, bool leadingZeros)
      : clk_(clk), dio_(dio), brightness_(brightness > 7 ? 7 : brightness), leadingZeros_(leadingZeros) {}
  void begin() {
    g_hal->pinModeOutput(clk_);
    g_hal->pinModeOutput(dio_);
    g_hal->digitalWrite(clk_, true);
    g_hal->digitalWrite(dio_, true);
    writeCommand(0x40);
    writeCommand(static_cast<uint8_t>(0x88 | brightness_));
    writeSegments();
  }
  void setValue(float value) { value_ = value; }
  void setColon(bool value) { colon_ = value; }
  float value() const { return value_; }
  bool colon() const { return colon_; }
  void update(uint32_t) {
    int number = static_cast<int>(lroundf(value_));
    if (number < 0) { number = 0; }
    if (number > 9999) { number = 9999; }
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
  void start() {
    g_hal->digitalWrite(dio_, false);
    g_hal->delayMicroseconds(3);
  }
  void stop() {
    g_hal->digitalWrite(clk_, false);
    g_hal->digitalWrite(dio_, false);
    g_hal->delayMicroseconds(3);
    g_hal->digitalWrite(clk_, true);
    g_hal->digitalWrite(dio_, true);
    g_hal->delayMicroseconds(3);
  }
  void writeByte(uint8_t value) {
    for (int bit = 0; bit < 8; ++bit) {
      g_hal->digitalWrite(clk_, false);
      g_hal->digitalWrite(dio_, (value & 0x01) != 0);
      g_hal->delayMicroseconds(3);
      g_hal->digitalWrite(clk_, true);
      g_hal->delayMicroseconds(3);
      value >>= 1;
    }
    // Девятый такт: ACK от индикатора (значение не проверяем).
    g_hal->pinModeInput(dio_, true);
    g_hal->digitalWrite(clk_, false);
    g_hal->delayMicroseconds(3);
    g_hal->digitalWrite(clk_, true);
    g_hal->delayMicroseconds(3);
    g_hal->pinModeOutput(dio_);
  }
  void writeCommand(uint8_t command) { start(); writeByte(command); stop(); }
  void writeSegments() {
    int number = lastValue_;
    uint8_t digits[4] = {0, 0, 0, 0};
    for (int index = 3; index >= 0; --index) {
      digits[index] = segmentOf(number % 10);
      number /= 10;
    }
    if (!leadingZeros_) {
      bool significant = false;
      for (int index = 0; index < 3; ++index) {
        if (digits[index] != 0) { significant = true; }
        if (!significant) { digits[index] = 0; }
      }
    }
    if (colon_) { digits[1] |= 0x80; }
    start();
    writeByte(0xC0);
    for (int index = 0; index < 4; ++index) { writeByte(digits[index]); }
    stop();
  }
  uint8_t clk_;
  uint8_t dio_;
  uint8_t brightness_;
  bool leadingZeros_;
  float value_ = 0;
  bool colon_ = false;
  int lastValue_ = -1;
  bool lastColon_ = false;
};
