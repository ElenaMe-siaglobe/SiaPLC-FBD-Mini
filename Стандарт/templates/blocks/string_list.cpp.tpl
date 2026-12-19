/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringListBlock {
 public:
  StringListBlock(int count, const char* item0, const char* item1, const char* item2, const char* item3)
      : count_(count < 0 ? 0 : (count > 4 ? 4 : count)) {
    source_[0] = item0; source_[1] = item1; source_[2] = item2; source_[3] = item3;
  }
  void begin() { fill(); }
  void update(uint32_t) { fill(); }
  const StringArray& items() const { return array_; }
  int count() const { return array_.count; }
 private:
  void fill() {
    array_.count = static_cast<uint8_t>(count_);
    for (int index = 0; index < count_; ++index) { array_.values[index] = source_[index]; }
  }
  int count_;
  String source_[4];
  StringArray array_;
};
