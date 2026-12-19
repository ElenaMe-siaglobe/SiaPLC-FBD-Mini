/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <Wire.h>
#include <Adafruit_BME280.h>

class Bme280 {
 public:
  explicit Bme280(const char* address) : address_((uint8_t)strtoul(address, nullptr, 0)) {}
  void begin() { g_hal->i2cBegin(); ready_ = bme_.begin(address_); }
  void update(uint32_t) {
    if (!ready_) return;
    temperature_ = bme_.readTemperature();
    humidity_ = bme_.readHumidity();
    pressure_ = bme_.readPressure() / 100.0f;
  }
  float temperature() const { return temperature_; }
  float humidity() const { return humidity_; }
  float pressure() const { return pressure_; }
 private:
  uint8_t address_;
  Adafruit_BME280 bme_;
  bool ready_ = false;
  float temperature_ = NAN, humidity_ = NAN, pressure_ = NAN;
};
