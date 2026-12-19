/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class DemuxBlock {
 public:
  void begin() {}
  void setIn(float value) { in_ = value; }
  void setSel(int value) { sel_ = value; }
  void update(uint32_t) {
    out0_ = 0; out1_ = 0; out2_ = 0; out3_ = 0;
    switch (sel_) {
      case 0: out0_ = in_; break;
      case 1: out1_ = in_; break;
      case 2: out2_ = in_; break;
      case 3: out3_ = in_; break;
      default: break;
    }
  }
  float out0() const { return out0_; }
  float out1() const { return out1_; }
  float out2() const { return out2_; }
  float out3() const { return out3_; }
 private:
  float in_ = 0;
  int sel_ = 0;
  float out0_ = 0;
  float out1_ = 0;
  float out2_ = 0;
  float out3_ = 0;
};
