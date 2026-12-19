/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringLengthBlock {
 public:
  void begin() {}
  void setIn(const String& value) { in_ = value; }
  void update(uint32_t) { length_ = static_cast<int>(in_.length()); }
  int length() const { return length_; }
 private:
  String in_;
  int length_ = 0;
};
