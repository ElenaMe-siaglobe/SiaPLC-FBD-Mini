/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringSubstringBlock {
 public:
  void begin() {}
  void setText(const String& value) { text_ = value; }
  void setStart(int value) { start_ = value; }
  void setLength(int value) { length_ = value; }
  void update(uint32_t) {
    if (start_ < 0) { start_ = 0; }
    if (length_ < 0) { length_ = 0; }
    int textLength = static_cast<int>(text_.length());
    if (start_ > textLength) { start_ = textLength; }
    int count = textLength - start_ < length_ ? textLength - start_ : length_;
    part_ = text_.substring(start_, count);
  }
  const String& part() const { return part_; }
 private:
  String text_, part_;
  int start_ = 0, length_ = 0;
};
