/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringCharAtBlock {
 public:
  void begin() {}
  void setText(const String& value) { text_ = value; }
  void setIndex(int value) { index_ = value; }
  void update(uint32_t) {
    valid_ = index_ >= 0 && index_ < static_cast<int>(text_.length());
    ch_ = valid_ ? String(text_[index_]) : String();
  }
  const String& ch() const { return ch_; }
  bool valid() const { return valid_; }
 private:
  String text_, ch_;
  int index_ = 0;
  bool valid_ = false;
};
