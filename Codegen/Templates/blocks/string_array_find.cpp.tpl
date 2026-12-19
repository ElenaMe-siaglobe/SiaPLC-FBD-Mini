/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringArrayFindBlock {
 public:
  void begin() {}
  void setItems(const StringArray& value) { items_ = value; }
  void setText(const String& value) { text_ = value; }
  void update(uint32_t) {
    index_ = -1;
    for (uint8_t position = 0; position < items_.count && position < 16; ++position) {
      if (items_.values[position] == text_) { index_ = position; break; }
    }
    found_ = index_ >= 0;
  }
  int index() const { return index_; }
  bool found() const { return found_; }
 private:
  StringArray items_;
  String text_;
  int index_ = -1;
  bool found_ = false;
};
