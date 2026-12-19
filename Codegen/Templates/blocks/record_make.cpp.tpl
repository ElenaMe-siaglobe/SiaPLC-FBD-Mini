/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class RecordMakeBlock {
 public:
  void begin() {}
  void setValueA(float value) { valueA_ = value; }
  void setValueB(float value) { valueB_ = value; }
  void setCount(int value) { count_ = value; }
  void setFlag(bool value) { flag_ = value; }
  void setLabel(const String& value) { label_ = value; }
  void update(uint32_t) {
    record_.valueA = valueA_;
    record_.valueB = valueB_;
    record_.count = static_cast<int32_t>(count_);
    record_.flag = flag_;
    record_.label = label_;
  }
  const SiaRecord& record() const { return record_; }
  float valueA() const { return record_.valueA; }
  float valueB() const { return record_.valueB; }
  int count() const { return static_cast<int>(record_.count); }
  bool flag() const { return record_.flag; }
  const String& label() const { return record_.label; }
 private:
  float valueA_ = 0, valueB_ = 0;
  int count_ = 0;
  bool flag_ = false;
  String label_;
  SiaRecord record_;
};
