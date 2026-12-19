/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Фрагмент для CAN-строки: первый символ — номер части '1'..'8', далее до 7 байт
// текста. Итого не больше 8 байт, чтобы фрагмент уместился в один кадр.
class CanTextPart {
 public:
  void begin() {}
  void setNumber(int value) { number_ = value; }
  void setText(const String& value) { text_ = value; }
  void update(uint32_t) {
    if (number_ < 1 || number_ > 8) { part_ = ""; return; }
    String result;
    result += static_cast<char>('0' + number_);
    size_t count = text_.length();
    if (count > 7) count = 7;
    for (size_t i = 0; i < count; ++i) result += text_[i];
    part_ = result;
  }
  const String& part() const { return part_; }
 private:
  int number_ = 0;
  String text_, part_;
};
