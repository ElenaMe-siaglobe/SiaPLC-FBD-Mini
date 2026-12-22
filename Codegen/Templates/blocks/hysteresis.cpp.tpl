/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Hysteresis {
 public:
  // minC/maxC — границы правдоподобия датчика, а не рабочего диапазона:
  // вне них блок не греет (обрыв NTC даёт −40 °C, плата не должна включать ТЭН).
  // Раньше границы были зашиты как −5/130, из-за чего программа 134 °C
  // не могла выйти на режим: выше 130 °C нагрев гасился.
  Hysteresis(float target, float lowerOffset, float upperOffset, float minC, float maxC)
      : target_(target), lower_(lowerOffset), upper_(upperOffset), min_(minC), max_(maxC), temperature_(NAN), heat_(false) {}
  void begin() {}
  void setTemperature(float value) { temperature_ = value; }
  void setTarget(float value) { target_ = value; }
  // Полосы задаёт человек: нижний порог = цель − band, верхний = цель + band.
  float lowerBand() const { return -lower_; }
  float upperBand() const { return upper_; }
  void setLowerBand(float value) {
    if (!isfinite(value)) return;
    lower_ = -(value < 0.0f ? 0.0f : value);
  }
  void setUpperBand(float value) {
    if (!isfinite(value)) return;
    upper_ = value < 0.0f ? 0.0f : value;
  }
  void update(uint32_t) {
    if (isnan(temperature_) || temperature_ < min_ || temperature_ > max_) { heat_ = false; return; }
    if (temperature_ <= target_ + lower_) { heat_ = true; }
    else if (temperature_ >= target_ + upper_) { heat_ = false; }
  }
  bool heat() const { return heat_; }
 private:
  float target_; float lower_; float upper_; float min_; float max_; float temperature_; bool heat_;
};
