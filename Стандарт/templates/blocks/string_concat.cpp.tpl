/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringConcatBlock {
 public:
  void begin() {}
  void setA(const String& value) { a_ = value; }
  void setB(const String& value) { b_ = value; }
  void update(uint32_t) { out_ = a_ + b_; }
  const String& out() const { return out_; }
 private:
  String a_, b_, out_;
};
