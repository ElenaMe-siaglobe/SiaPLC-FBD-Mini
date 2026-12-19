/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <Wire.h>
#include <Adafruit_GFX.h>
#include <Adafruit_SSD1306.h>
class OledSsd1306 {
 public:
  OledSsd1306(uint8_t address, uint16_t width, uint16_t height)
      : address_(address), width_(width == 0 ? 128 : width), height_(height == 0 ? 64 : height), display_(width_, height_, &Wire, -1) {}
  void begin() {
    g_hal->i2cBegin();
    valid_ = display_.begin(SSD1306_SWITCHCAPVCC, address_);
    if (!valid_) { return; }
    display_.clearDisplay();
    display_.setTextSize(1);
    display_.setTextColor(SSD1306_WHITE);
    display_.display();
  }
  void setLine1(const String& value) { line1_ = value; }
  void setLine2(const String& value) { line2_ = value; }
  void setLine3(const String& value) { line3_ = value; }
  void setLine4(const String& value) { line4_ = value; }
  void update(uint32_t) {
    if (!valid_) { return; }
    if (line1_ == shown1_ && line2_ == shown2_ && line3_ == shown3_ && line4_ == shown4_) { return; }
    shown1_ = line1_; shown2_ = line2_; shown3_ = line3_; shown4_ = line4_;
    display_.clearDisplay();
    display_.setCursor(0, 0);
    display_.println(line1_);
    display_.println(line2_);
    display_.println(line3_);
    display_.println(line4_);
    display_.display();
  }
  const String& line1() const { return line1_; }
  const String& line2() const { return line2_; }
  const String& line3() const { return line3_; }
  const String& line4() const { return line4_; }
 private:
  uint8_t address_;
  uint16_t width_;
  uint16_t height_;
  Adafruit_SSD1306 display_;
  bool valid_ = false;
  String line1_, line2_, line3_, line4_;
  String shown1_, shown2_, shown3_, shown4_;
};
