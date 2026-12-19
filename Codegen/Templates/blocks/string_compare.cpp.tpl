/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringCompareBlock {
 public:
  void begin() {}
  void setA(const String& value) { a_ = value; }
  void setB(const String& value) { b_ = value; }
  void update(uint32_t) { eq_ = a_ == b_; }
  bool eq() const { return eq_; }
 private:
  String a_, b_;
  bool eq_ = false;
};
