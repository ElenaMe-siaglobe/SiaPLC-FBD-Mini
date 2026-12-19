/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ArraySumBlock {
 public:
  void begin() {}
  void setItems(const IntArray& value) { items_ = value; }
  void update(uint32_t) {
    int total = 0;
    for (uint8_t index = 0; index < items_.count && index < 16; ++index) { total += items_.values[index]; }
    sum_ = total;
    count_ = items_.count;
  }
  int sum() const { return sum_; }
  int count() const { return count_; }
 private:
  IntArray items_;
  int sum_ = 0;
  int count_ = 0;
};
