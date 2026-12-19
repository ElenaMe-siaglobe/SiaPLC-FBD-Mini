/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <DHT.h>

class DhtSensor {
 public:
  explicit DhtSensor(int pin) : dht_(pin, DHT22) {}
  void begin() { dht_.begin(); }
  void update(uint32_t now) {
    if (now - lastMs_ < 2000) return;
    lastMs_ = now;
    float t = dht_.readTemperature();
    float h = dht_.readHumidity();
    if (!isnan(t)) temperature_ = t;
    if (!isnan(h)) humidity_ = h;
  }
  float temperature() const { return temperature_; }
  float humidity() const { return humidity_; }
 private:
  DHT dht_; uint32_t lastMs_ = 0; float temperature_ = NAN; float humidity_ = NAN;
};
