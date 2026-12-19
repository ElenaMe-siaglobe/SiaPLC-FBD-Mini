/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Mcp4725 {
 public:
  explicit Mcp4725(uint8_t address) : address_(address) {}
  void begin() { g_hal->i2cBegin(); write(0); }
  void setValue(float value) { value_ = value; }
  void update(uint32_t) {
    if (value_ == sent_) { return; }
    write(value_);
    sent_ = value_;
  }
  float value() const { return value_; }
 private:
  void write(float value) {
    float clamped = value < 0 ? 0 : (value > 1 ? 1 : value);
    uint16_t code = static_cast<uint16_t>(clamped * 4095.0f);
    Wire.beginTransmission(address_);
    Wire.write(static_cast<uint8_t>(code >> 8));
    Wire.write(static_cast<uint8_t>(code & 0xFF));
    Wire.endTransmission();
  }
  uint8_t address_;
  float value_ = 0;
  float sent_ = -1;
};
