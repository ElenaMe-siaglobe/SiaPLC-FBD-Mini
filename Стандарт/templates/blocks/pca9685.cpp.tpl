/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Pca9685 {
 public:
  Pca9685(uint8_t address, uint16_t frequency) : address_(address), frequency_(frequency == 0 ? 50 : frequency) {}
  void begin() {
    g_hal->i2cBegin();
    writeRegister(0x00, 0x00);
    uint32_t prescaleValue = 25000000UL / (4096UL * static_cast<uint32_t>(frequency_));
    uint8_t prescale = prescaleValue > 0 ? static_cast<uint8_t>(prescaleValue - 1) : 0;
    writeRegister(0x00, 0x10);
    writeRegister(0xFE, prescale);
    writeRegister(0x00, 0x20);
    g_hal->delayMicroseconds(500);
    writeRegister(0x01, 0x04);
  }
  void setCh0(float value) { ch_[0] = value; }
  void setCh1(float value) { ch_[1] = value; }
  void setCh2(float value) { ch_[2] = value; }
  void setCh3(float value) { ch_[3] = value; }
  void update(uint32_t) {
    for (uint8_t channel = 0; channel < 4; ++channel) {
      if (ch_[channel] == sent_[channel]) { continue; }
      writeChannel(channel, ch_[channel]);
      sent_[channel] = ch_[channel];
    }
  }
  float ch0() const { return ch_[0]; }
  float ch1() const { return ch_[1]; }
  float ch2() const { return ch_[2]; }
  float ch3() const { return ch_[3]; }
 private:
  bool writeRegister(uint8_t reg, uint8_t value) {
    Wire.beginTransmission(address_);
    Wire.write(reg);
    Wire.write(value);
    return Wire.endTransmission() == 0;
  }
  void writeChannel(uint8_t channel, float value) {
    float clamped = value < 0 ? 0 : (value > 1 ? 1 : value);
    uint16_t off = static_cast<uint16_t>(clamped * 4095.0f);
    uint8_t base = static_cast<uint8_t>(0x06 + 4 * channel);
    Wire.beginTransmission(address_);
    Wire.write(base);
    Wire.write(0x00);
    Wire.write(0x00);
    Wire.write(static_cast<uint8_t>(off & 0xFF));
    Wire.write(static_cast<uint8_t>(off >> 8));
    Wire.endTransmission();
  }
  uint8_t address_;
  uint16_t frequency_;
  float ch_[4] = {0, 0, 0, 0};
  float sent_[4] = {-1, -1, -1, -1};
};
