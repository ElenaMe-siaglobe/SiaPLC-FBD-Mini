/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class EqBlock {
 public:
  void begin() {}
  void setA(float value) { a_ = value; }
  void setB(float value) { b_ = value; }
  void update(uint32_t) { q_ = a_  ==  b_; }
  bool q() const { return q_; }
 private:
  float a_ = 0;
  float b_ = 0;
  bool q_ = false;
};
