/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class SwitchCaseBlock {
 public:
  void begin() {}
  void setSel(int value) { sel_ = value; }
  void setIn0(float value) { in0_ = value; }
  void setIn1(float value) { in1_ = value; }
  void setIn2(float value) { in2_ = value; }
  void setIn3(float value) { in3_ = value; }
  void update(uint32_t) {
    switch (sel_) {
      case 0: out_ = in0_; break;
      case 1: out_ = in1_; break;
      case 2: out_ = in2_; break;
      case 3: out_ = in3_; break;
      default: out_ = 0; break;
    }
  }
  float out() const { return out_; }
 private:
  int sel_ = 0;
  float in0_ = 0, in1_ = 0, in2_ = 0, in3_ = 0;
  float out_ = 0;
};
