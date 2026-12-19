/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Scale {
 public:
  Scale(float inMin, float inMax, float outMin, float outMax)
      : inMin_(inMin), inMax_(inMax), outMin_(outMin), outMax_(outMax) {}
  void begin() {}
  void setIn(float value) { in_ = value; }
  void update(uint32_t) {
    float span = inMax_ - inMin_;
    out_ = (span == 0) ? outMin_ : outMin_ + (in_ - inMin_) * (outMax_ - outMin_) / span;
  }
  float out() const { return out_; }
 private:
  float inMin_, inMax_, outMin_, outMax_;
  float in_ = 0;
  float out_ = 0;
};
