/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class StringTrimBlock {
 public:
  void begin() {}
  void setText(const String& value) { text_ = value; }
  void update(uint32_t) { result_ = text_; result_.trim(); }
  const String& result() const { return result_; }
 private:
  String text_, result_;
};
