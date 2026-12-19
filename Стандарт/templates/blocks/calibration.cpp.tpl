/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Calibration {
 public:
  explicit Calibration(float offsetC) : offset_(offsetC) {}
  void begin() {}
  void setIn(float value) { in_ = value; }
  void update(uint32_t) {
    if (isnan(in_)) { out_ = NAN; return; }
    out_ = in_ + offset_;
  }
  float out() const { return out_; }
 private:
  float offset_;
  float in_ = NAN;
  float out_ = NAN;
};
