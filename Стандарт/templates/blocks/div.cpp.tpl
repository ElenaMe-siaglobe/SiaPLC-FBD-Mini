/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class DivBlock {
 public:
  void begin() {}
  void setA(float value) { a_ = value; }
  void setB(float value) { b_ = value; }
  void update(uint32_t) { out_ = (b_ == 0 ? 0 : a_ / b_); }
  float out() const { return out_; }
 private:
  float a_ = 0;
  float b_ = 0;
  float out_ = 0;
};
