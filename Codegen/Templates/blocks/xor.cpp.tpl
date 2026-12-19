/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class XorGate {
 public:
  void begin() {}
  void setIn1(bool value) { in1_ = value; }
  void setIn2(bool value) { in2_ = value; }
  void update(uint32_t) { q_ = in1_ != in2_; }
  bool q() const { return q_; }
 private:
  bool in1_ = false;
  bool in2_ = false;
  bool q_ = false;
};
