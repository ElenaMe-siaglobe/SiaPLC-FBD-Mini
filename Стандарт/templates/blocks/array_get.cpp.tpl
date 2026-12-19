/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ArrayGetBlock {
 public:
  void begin() {}
  void setItems(const IntArray& value) { items_ = value; }
  void setIndex(int value) { index_ = value; }
  void update(uint32_t) {
    valid_ = index_ >= 0 && index_ < items_.count;
    value_ = valid_ ? items_.values[index_] : 0;
  }
  int value() const { return value_; }
  bool valid() const { return valid_; }
 private:
  IntArray items_;
  int index_ = 0;
  int value_ = 0;
  bool valid_ = false;
};
