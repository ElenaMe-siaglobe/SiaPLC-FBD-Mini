/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class RecordSplitBlock {
 public:
  void begin() {}
  void setRecord(const SiaRecord& value) { record_ = value; }
  void update(uint32_t) {
    valueA_ = record_.valueA;
    valueB_ = record_.valueB;
    count_ = static_cast<int>(record_.count);
    flag_ = record_.flag;
    label_ = record_.label;
  }
  float valueA() const { return valueA_; }
  float valueB() const { return valueB_; }
  int count() const { return count_; }
  bool flag() const { return flag_; }
  const String& label() const { return label_; }
 private:
  SiaRecord record_;
  float valueA_ = 0, valueB_ = 0;
  int count_ = 0;
  bool flag_ = false;
  String label_;
};
