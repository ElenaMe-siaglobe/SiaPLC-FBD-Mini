/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Limit {
 public:
  Limit(float minValue, float maxValue) : min_(minValue), max_(maxValue) {}
  void begin() {}
  void setIn(float value) { in_ = value; }
  void update(uint32_t) { out_ = in_ < min_ ? min_ : (in_ > max_ ? max_ : in_); }
  float out() const { return out_; }
 private:
  float min_, max_;
  float in_ = 0;
  float out_ = 0;
};
