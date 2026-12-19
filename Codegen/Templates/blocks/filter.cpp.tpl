/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class LowPassFilter {
 public:
  explicit LowPassFilter(float alpha) : alpha_(alpha), in_(NAN), out_(NAN) {}
  void begin() {}
  void setIn(float value) { in_ = value; }
  void update(uint32_t) {
    if (isnan(in_)) return;
    if (isnan(out_)) { out_ = in_; return; }
    out_ += alpha_ * (in_ - out_);
  }
  float out() const { return out_; }
 private:
  float alpha_; float in_; float out_;
};
