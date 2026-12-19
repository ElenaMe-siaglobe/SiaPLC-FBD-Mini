/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Safety {
 public:
  explicit Safety(float maxTemperatureC) : maxTemp_(maxTemperatureC) {}
  void begin() {}
  void setTemperature(float value) { temperature_ = value; }
  void setSensorValid(bool value) { sensorValid_ = value; }
  void update(uint32_t) {
    fault_ = !sensorValid_ || isnan(temperature_) || temperature_ > maxTemp_;
    heaterEnable_ = !fault_;
  }
  bool heaterEnable() const { return heaterEnable_; }
  bool fault() const { return fault_; }
 private:
  float maxTemp_;
  float temperature_ = NAN;
  bool sensorValid_ = false;
  bool heaterEnable_ = false;
  bool fault_ = true;
};
