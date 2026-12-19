/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <Wire.h>
#include <BH1750.h>

class Bh1750 {
 public:
  explicit Bh1750(const char* address) : address_((uint8_t)strtoul(address, nullptr, 0)) {}
  void begin() { g_hal->i2cBegin(); ready_ = light_.begin(BH1750::CONTINUOUS_HIGH_RES_MODE, address_); }
  void update(uint32_t) { if (ready_) { float value = light_.readLightLevel(); if (!isnan(value)) lux_ = value; } }
  float lux() const { return lux_; }
 private:
  uint8_t address_;
  BH1750 light_;
  bool ready_ = false;
  float lux_ = 0;
};
