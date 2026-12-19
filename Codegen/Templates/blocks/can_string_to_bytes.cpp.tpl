/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Строка → до 8 байт (UTF-8 как есть) и длина в байтах. Хвост кадра — нули.
class CanStringToBytes {
 public:
  void begin() {}
  void setText(const String& value) { text_ = value; }
  void update(uint32_t) {
    size_t count = text_.length();
    if (count > 8) count = 8;
    length_ = static_cast<int>(count);
    for (int i = 0; i < 8; ++i) {
      data_[i] = i < length_ ? static_cast<int>(static_cast<uint8_t>(text_[i])) : 0;
    }
  }
  int length() const { return length_; }
  int data0() const { return data_[0]; }
  int data1() const { return data_[1]; }
  int data2() const { return data_[2]; }
  int data3() const { return data_[3]; }
  int data4() const { return data_[4]; }
  int data5() const { return data_[5]; }
  int data6() const { return data_[6]; }
  int data7() const { return data_[7]; }
 private:
  String text_;
  int length_ = 0;
  int data_[8] = {0, 0, 0, 0, 0, 0, 0, 0};
};
