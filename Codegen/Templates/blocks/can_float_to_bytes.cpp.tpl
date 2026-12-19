/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <string.h>
// float32 → 4 байта little-endian (порядок как у Arduino/ESP32 в памяти).
class CanFloatToBytes {
 public:
  static_assert(sizeof(float) == 4, "CAN float32 codec needs a 32-bit float");
  void begin() {}
  void setValue(float value) { value_ = value; }
  void update(uint32_t) {
    uint32_t raw = 0;
    memcpy(&raw, &value_, 4);
    data_[0] = static_cast<int>(raw & 0xFFu);
    data_[1] = static_cast<int>((raw >> 8) & 0xFFu);
    data_[2] = static_cast<int>((raw >> 16) & 0xFFu);
    data_[3] = static_cast<int>((raw >> 24) & 0xFFu);
  }
  int data0() const { return data_[0]; }
  int data1() const { return data_[1]; }
  int data2() const { return data_[2]; }
  int data3() const { return data_[3]; }
 private:
  float value_ = 0.0f;
  int data_[4] = {0, 0, 0, 0};
};
