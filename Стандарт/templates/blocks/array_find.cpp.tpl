/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ArrayFindBlock {
 public:
  void begin() {}
  void setItems(const IntArray& value) { items_ = value; }
  void setValue(int value) { value_ = value; }
  void update(uint32_t) {
    index_ = -1;
    for (uint8_t position = 0; position < items_.count && position < 16; ++position) {
      if (items_.values[position] == value_) { index_ = position; break; }
    }
    found_ = index_ >= 0;
  }
  int index() const { return index_; }
  bool found() const { return found_; }
 private:
  IntArray items_;
  int value_ = 0;
  int index_ = -1;
  bool found_ = false;
};
