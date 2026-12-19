/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Байт → bool: ноль — false, любой ненулевой байт — true.
class CanByteToBool {
 public:
  void begin() {}
  void setByte(int value) { byte_ = static_cast<uint8_t>(value); }
  void update(uint32_t) { value_ = byte_ != 0; }
  bool value() const { return value_; }
 private:
  uint8_t byte_ = 0;
  bool value_ = false;
};
