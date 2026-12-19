/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ArrayValuesBlock {
 public:
  ArrayValuesBlock(int count, int v0, int v1, int v2, int v3, int v4, int v5, int v6, int v7)
      : count_(count < 0 ? 0 : (count > 8 ? 8 : count)) {
    source_[0] = v0; source_[1] = v1; source_[2] = v2; source_[3] = v3;
    source_[4] = v4; source_[5] = v5; source_[6] = v6; source_[7] = v7;
  }
  void begin() { fill(); }
  void update(uint32_t) { fill(); }
  const IntArray& items() const { return array_; }
  int count() const { return array_.count; }
 private:
  void fill() {
    array_.count = static_cast<uint8_t>(count_);
    for (int index = 0; index < count_; ++index) { array_.values[index] = source_[index]; }
  }
  int count_;
  int source_[8] = {0, 0, 0, 0, 0, 0, 0, 0};
  IntArray array_;
};
