/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringCaseBlock {
 public:
  explicit StringCaseBlock(bool upper) : upper_(upper) {}
  void begin() {}
  void setText(const String& value) { text_ = value; }
  void update(uint32_t) { result_ = upper_ ? toUpper(text_) : toLower(text_); }
  const String& result() const { return result_; }
 private:
  static String toUpper(const String& value) {
    String out = value;
    for (unsigned int index = 0; index < out.length(); ++index) { out[index] = static_cast<char>(toupper(out[index])); }
    return out;
  }
  static String toLower(const String& value) {
    String out = value;
    for (unsigned int index = 0; index < out.length(); ++index) { out[index] = static_cast<char>(tolower(out[index])); }
    return out;
  }
  bool upper_;
  String text_, result_;
};
