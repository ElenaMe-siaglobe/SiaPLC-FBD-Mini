/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <OneWire.h>
#include <DallasTemperature.h>

class Ds18b20 {
 public:
  Ds18b20(int pin, int index) : pin_(pin), index_(index) {}
  void begin() {
    g_hal->oneWireBegin(pin_);
    ensure();
    if (bus_) { bus_->setWaitForConversion(false); bus_->begin(); }
  }
  void update(uint32_t now) {
    ensure();
    if (!bus_) { temperature_ = NAN; return; }
    // Интервальное сравнение переживает переход uint32 через ноль.
    if (waiting_ && static_cast<int32_t>(now - readAtMs_) >= 0) {
      float value = bus_->getTempCByIndex(index_);
      if (value != DEVICE_DISCONNECTED_C) temperature_ = value;
      waiting_ = false;
    }
    if (!waiting_ && now - requestMs_ >= 1000) {
      bus_->requestTemperatures();
      requestMs_ = now;
      readAtMs_ = now + 750;
      waiting_ = true;
    }
  }
  float temperature() const { return temperature_; }
 private:
  static OneWire* wireFor(int pin) {
    for (int i = 0; i < 4; i++) if (pins_[i] == pin) return wires_[i];
    for (int i = 0; i < 4; i++) {
      if (pins_[i] == -1) {
        pins_[i] = pin;
        wires_[i] = new OneWire(pin);
        buses_[i] = new DallasTemperature(wires_[i]);
        return wires_[i];
      }
    }
    return nullptr;
  }
  void ensure() {
    if (pin_ < 0) { bus_ = nullptr; return; }
    OneWire* wire = wireFor(pin_);
    for (int i = 0; i < 4; i++) if (wires_[i] == wire) { bus_ = buses_[i]; return; }
    bus_ = nullptr;
  }
  int pin_; int index_;
  DallasTemperature* bus_ = nullptr;
  float temperature_ = NAN;
  uint32_t requestMs_ = 0;
  uint32_t readAtMs_ = 0;
  bool waiting_ = false;
  static OneWire* wires_[4];
  static DallasTemperature* buses_[4];
  static int pins_[4];
};
OneWire* Ds18b20::wires_[4] = {nullptr, nullptr, nullptr, nullptr};
DallasTemperature* Ds18b20::buses_[4] = {nullptr, nullptr, nullptr, nullptr};
int Ds18b20::pins_[4] = {-1, -1, -1, -1};
