/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ModBlock {
 public:
  void begin() {}
  void setA(int value) { a_ = value; }
  void setB(int value) { b_ = value; }
  void update(uint32_t) { out_ = b_ == 0 ? 0 : a_ % b_; }
  int out() const { return out_; }
 private:
  int a_ = 0;
  int b_ = 1;
  int out_ = 0;
};
