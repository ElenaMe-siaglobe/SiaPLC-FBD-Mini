/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class NumberToStringBlock {
 public:
  explicit NumberToStringBlock(int decimals) : decimals_(decimals < 0 ? 0 : (decimals > 6 ? 6 : decimals)) {}
  void begin() {}
  void setNumber(float value) { number_ = value; }
  void update(uint32_t) { text_ = String(number_, decimals_); }
  const String& text() const { return text_; }
 private:
  int decimals_;
  float number_ = 0;
  String text_;
};
