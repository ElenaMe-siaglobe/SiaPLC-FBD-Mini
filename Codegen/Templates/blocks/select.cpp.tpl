/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class SelectBlock {
 public:
  void begin() {}
  void setCond(bool value) { cond_ = value; }
  void setA(float value) { a_ = value; }
  void setB(float value) { b_ = value; }
  void update(uint32_t) { out_ = cond_ ? a_ : b_; }
  float out() const { return out_; }
 private:
  bool cond_ = false;
  float a_ = 0;
  float b_ = 0;
  float out_ = 0;
};
