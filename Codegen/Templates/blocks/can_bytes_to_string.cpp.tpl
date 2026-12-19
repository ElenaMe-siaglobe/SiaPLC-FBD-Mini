/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// До 8 байт и длина → строка. length обрезается до 0..8, чтение останавливается
// на первом нулевом байте (он же хвост короткого кадра).
class CanBytesToString {
 public:
  void begin() {}
  void setLength(int value) { length_ = value; }
  void setData0(int value) { data_[0] = static_cast<uint8_t>(value); }
  void setData1(int value) { data_[1] = static_cast<uint8_t>(value); }
  void setData2(int value) { data_[2] = static_cast<uint8_t>(value); }
  void setData3(int value) { data_[3] = static_cast<uint8_t>(value); }
  void setData4(int value) { data_[4] = static_cast<uint8_t>(value); }
  void setData5(int value) { data_[5] = static_cast<uint8_t>(value); }
  void setData6(int value) { data_[6] = static_cast<uint8_t>(value); }
  void setData7(int value) { data_[7] = static_cast<uint8_t>(value); }
  void update(uint32_t) {
    int count = length_ < 0 ? 0 : (length_ > 8 ? 8 : length_);
    String result;
    for (int i = 0; i < count; ++i) {
      char c = static_cast<char>(data_[i]);
      if (c == 0) break;
      result += c;
    }
    text_ = result;
  }
  const String& text() const { return text_; }
 private:
  uint8_t data_[8] = {0, 0, 0, 0, 0, 0, 0, 0};
  int length_ = 0;
  String text_;
};
