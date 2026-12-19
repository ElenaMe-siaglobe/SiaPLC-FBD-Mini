/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Hc595Expander {
 public:
  Hc595Expander(uint8_t data, uint8_t clock, uint8_t latch, uint8_t bits)
      : data_(data), clock_(clock), latch_(latch), bits_(bits < 1 ? 1 : (bits > 16 ? 16 : bits)) {}
  void begin() {
    g_hal->pinModeOutput(data_);
    g_hal->pinModeOutput(clock_);
    g_hal->pinModeOutput(latch_);
    g_hal->digitalWrite(data_, false);
    g_hal->digitalWrite(clock_, false);
    g_hal->digitalWrite(latch_, false);
    write(0);
  }
  void setValue(int value) { value_ = static_cast<uint32_t>(value); }
  void update(uint32_t) {
    if (value_ == sent_) { return; }
    write(value_);
    sent_ = value_;
  }
  int value() const { return static_cast<int>(value_); }
 private:
  void write(uint32_t value) {
    for (uint8_t bit = 0; bit < bits_; ++bit) {
      g_hal->digitalWrite(data_, (value & (1UL << bit)) != 0);
      g_hal->delayMicroseconds(1);
      g_hal->digitalWrite(clock_, true);
      g_hal->delayMicroseconds(1);
      g_hal->digitalWrite(clock_, false);
    }
    g_hal->digitalWrite(latch_, true);
    g_hal->delayMicroseconds(1);
    g_hal->digitalWrite(latch_, false);
  }
  uint8_t data_, clock_, latch_, bits_;
  uint32_t value_ = 0;
  uint32_t sent_ = 0;
};
