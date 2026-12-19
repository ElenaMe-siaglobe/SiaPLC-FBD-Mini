/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Mcp23017Expander {
 public:
  Mcp23017Expander(uint8_t address, uint16_t directionMask, uint16_t invertMask, uint32_t pollMs)
      : address_(address), direction_(directionMask), invert_(invertMask),
        pollMs_(pollMs == 0 ? 50 : pollMs) {}
  void begin() {
    g_hal->i2cBegin();
    writeRegister(0x00, static_cast<uint8_t>(direction_ & 0xFF));
    writeRegister(0x01, static_cast<uint8_t>((direction_ >> 8) & 0xFF));
    writeOutputs();
    lastMs_ = g_hal->millis();
  }
  void setOutputs(int value) { outputs_ = static_cast<uint16_t>(value); }
  void update(uint32_t now) {
    if (outputs_ != sent_) { writeOutputs(); sent_ = outputs_; }
    if ((uint32_t)(now - lastMs_) < pollMs_) { return; }
    lastMs_ = now;
    uint8_t low = 0, high = 0;
    if (!readRegister(0x12, low) || !readRegister(0x13, high)) { valid_ = false; return; }
    inputs_ = static_cast<uint16_t>(low) | (static_cast<uint16_t>(high) << 8);
    inputs_ ^= invert_;
    valid_ = true;
  }
  int inputs() const { return static_cast<int>(inputs_); }
  bool valid() const { return valid_; }
 private:
  bool writeRegister(uint8_t reg, uint8_t value) {
    Wire.beginTransmission(address_);
    Wire.write(reg);
    Wire.write(value);
    return Wire.endTransmission() == 0;
  }
  bool readRegister(uint8_t reg, uint8_t& value) {
    Wire.beginTransmission(address_);
    Wire.write(reg);
    if (Wire.endTransmission() != 0) { return false; }
    if (Wire.requestFrom(static_cast<int>(address_), 1) != 1) { return false; }
    value = Wire.read();
    return true;
  }
  void writeOutputs() {
    writeRegister(0x12, static_cast<uint8_t>(outputs_ & 0xFF));
    writeRegister(0x13, static_cast<uint8_t>((outputs_ >> 8) & 0xFF));
  }
  uint8_t address_;
  uint16_t direction_;
  uint16_t invert_;
  uint32_t pollMs_;
  uint32_t lastMs_ = 0;
  uint16_t outputs_ = 0;
  uint16_t sent_ = 0xFFFF;
  uint16_t inputs_ = 0;
  bool valid_ = false;
};
