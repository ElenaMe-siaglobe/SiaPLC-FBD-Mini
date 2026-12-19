/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringAtIndexBlock {
 public:
  void begin() {}
  void setItems(const StringArray& value) { items_ = value; }
  void setIndex(int value) { index_ = value; }
  void update(uint32_t) {
    valid_ = index_ >= 0 && index_ < items_.count;
    text_ = valid_ ? items_.values[index_] : String();
  }
  const String& text() const { return text_; }
  bool valid() const { return valid_; }
 private:
  StringArray items_;
  int index_ = 0;
  String text_;
  bool valid_ = false;
};
