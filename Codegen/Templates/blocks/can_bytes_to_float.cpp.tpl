/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <string.h>
// 4 байта little-endian → float32. Старший байт data3 — знак/экспонента.
class CanBytesToFloat {
 public:
  static_assert(sizeof(float) == 4, "CAN float32 codec needs a 32-bit float");
  void begin() {}
  void setData0(int value) { data_[0] = static_cast<uint8_t>(value); }
  void setData1(int value) { data_[1] = static_cast<uint8_t>(value); }
  void setData2(int value) { data_[2] = static_cast<uint8_t>(value); }
  void setData3(int value) { data_[3] = static_cast<uint8_t>(value); }
  void update(uint32_t) {
    uint32_t raw = static_cast<uint32_t>(data_[0]) |
                   (static_cast<uint32_t>(data_[1]) << 8) |
                   (static_cast<uint32_t>(data_[2]) << 16) |
                   (static_cast<uint32_t>(data_[3]) << 24);
    memcpy(&value_, &raw, 4);
  }
  float value() const { return value_; }
 private:
  uint8_t data_[4] = {0, 0, 0, 0};
  float value_ = 0.0f;
};
