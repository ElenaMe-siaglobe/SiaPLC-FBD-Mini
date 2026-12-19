/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <Adafruit_NeoPixel.h>

class Ws2812bStrip {
 public:
  Ws2812bStrip(int pin, int count) : strip_(count, pin, NEO_GRB + NEO_KHZ800), count_(count),
      on_(true), brightness_(50), color_("red") {}

  void begin() {
    strip_.begin();
    strip_.show();
  }

  void update(uint32_t) {
    strip_.setBrightness(on_ ? (brightness_ * 255) / 100 : 0);
    uint32_t rgb = on_ ? colorFor(color_) : 0;
    for (int i = 0; i < count_; i++) {
      strip_.setPixelColor(i, rgb);
    }
    strip_.show();
  }

  void setPower(bool value) { on_ = value; }
  void toggle() { on_ = !on_; }
  void setBrightness(int value) { brightness_ = constrain(value, 0, 100); }
  void setColor(const String& value) { color_ = value; }

  bool isOn() const { return on_; }
  int brightness() const { return brightness_; }
  const String& color() const { return color_; }

 private:
  Adafruit_NeoPixel strip_;
  int count_;
  bool on_;
  int brightness_;
  String color_;

  static uint32_t colorFor(const String& name) {
    if (name == "red") return Adafruit_NeoPixel::Color(255, 0, 0);
    if (name == "green") return Adafruit_NeoPixel::Color(0, 255, 0);
    if (name == "blue") return Adafruit_NeoPixel::Color(0, 0, 255);
    if (name == "white") return Adafruit_NeoPixel::Color(255, 255, 255);
    if (name == "yellow") return Adafruit_NeoPixel::Color(255, 255, 0);
    return Adafruit_NeoPixel::Color(255, 0, 0);
  }
};
