/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <Wire.h>
#include <LiquidCrystal_I2C.h>

class Lcd1602 {
 public:
  Lcd1602(const char* address, int columns, int rows)
      : lcd_((uint8_t)strtoul(address, nullptr, 0), columns, rows) {}
  void begin() { g_hal->i2cBegin(); lcd_.init(); lcd_.backlight(); }
  void update(uint32_t) {
    if (line1_ != shown1_) { lcd_.setCursor(0, 0); lcd_.print(line1_); shown1_ = line1_; }
    if (line2_ != shown2_) { lcd_.setCursor(0, 1); lcd_.print(line2_); shown2_ = line2_; }
  }
  void setLine1(const String& value) { line1_ = value; }
  void setLine2(const String& value) { line2_ = value; }
  const String& line1() const { return line1_; }
  const String& line2() const { return line2_; }
 private:
  LiquidCrystal_I2C lcd_; String line1_, line2_, shown1_, shown2_;
};
