/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringFindBlock {
 public:
  void begin() {}
  void setText(const String& value) { text_ = value; }
  void setNeedle(const String& value) { needle_ = value; }
  void update(uint32_t) {
    position_ = static_cast<int>(text_.indexOf(needle_));
    found_ = position_ >= 0;
  }
  int position() const { return position_; }
  bool found() const { return found_; }
 private:
  String text_, needle_;
  int position_ = -1;
  bool found_ = false;
};
