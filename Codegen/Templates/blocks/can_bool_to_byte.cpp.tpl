/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// bool → байт 0/1 для CAN-кадра.
class CanBoolToByte {
 public:
  void begin() {}
  void setValue(bool value) { value_ = value; }
  void update(uint32_t) { byte_ = value_ ? 1 : 0; }
  int byte() const { return byte_; }
 private:
  bool value_ = false;
  int byte_ = 0;
};
