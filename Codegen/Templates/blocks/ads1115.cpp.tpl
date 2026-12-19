/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Ads1115 {
 public:
  Ads1115(uint8_t address, uint32_t pollMs) : address_(address), pollMs_(pollMs == 0 ? 100 : pollMs) {}
  void begin() {
    g_hal->i2cBegin();
    lastMs_ = g_hal->millis();
    startConversion(0);
  }
  void update(uint32_t now) {
    if ((uint32_t)(now - lastMs_) < pollMs_) { return; }
    lastMs_ = now;
    int16_t raw = 0;
    if (readConversion(raw)) {
      channels_[channel_] = static_cast<float>(raw) * 4.096f / 32767.0f;
      valid_ = true;
    } else {
      valid_ = false;
    }
    channel_ = static_cast<uint8_t>((channel_ + 1) & 0x03);
    startConversion(channel_);
  }
  float ch0() const { return channels_[0]; }
  float ch1() const { return channels_[1]; }
  float ch2() const { return channels_[2]; }
  float ch3() const { return channels_[3]; }
  bool valid() const { return valid_; }
 private:
  bool writeRegister(uint8_t reg, uint16_t value) {
    Wire.beginTransmission(address_);
    Wire.write(reg);
    Wire.write(static_cast<uint8_t>(value >> 8));
    Wire.write(static_cast<uint8_t>(value & 0xFF));
    return Wire.endTransmission() == 0;
  }
  void startConversion(uint8_t channel) {
    // OS=1 (start), MUX=AINx/GND, PGA=±4.096 В, 128 SPS, continuous off.
    uint16_t config = 0x8000 | (static_cast<uint16_t>(channel) << 12) | 0x0200 | 0x0080 | 0x0003;
    writeRegister(0x01, config);
  }
  bool readConversion(int16_t& raw) {
    Wire.beginTransmission(address_);
    Wire.write(0x00);
    if (Wire.endTransmission() != 0) { return false; }
    if (Wire.requestFrom(static_cast<int>(address_), 2) != 2) { return false; }
    uint8_t high = Wire.read();
    uint8_t low = Wire.read();
    raw = static_cast<int16_t>((static_cast<uint16_t>(high) << 8) | low);
    return true;
  }
  uint8_t address_;
  uint32_t pollMs_;
  uint32_t lastMs_ = 0;
  uint8_t channel_ = 0;
  float channels_[4] = {0, 0, 0, 0};
  bool valid_ = false;
};
