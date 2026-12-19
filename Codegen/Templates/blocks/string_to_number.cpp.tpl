/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringToNumberBlock {
 public:
  void begin() {}
  void setIn(const String& value) { in_ = value; }
  void update(uint32_t) {
    String trimmed = in_;
    trimmed.trim();
    if (trimmed.length() == 0) { value_ = 0; valid_ = false; return; }
    char* end = nullptr;
    long parsed = strtol(trimmed.c_str(), &end, 10);
    valid_ = end != nullptr && end != trimmed.c_str();
    value_ = static_cast<int>(parsed);
  }
  int value() const { return value_; }
  bool valid() const { return valid_; }
 private:
  String in_;
  int value_ = 0;
  bool valid_ = false;
};
