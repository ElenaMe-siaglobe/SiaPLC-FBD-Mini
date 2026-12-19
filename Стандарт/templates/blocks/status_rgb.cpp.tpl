/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <Adafruit_NeoPixel.h>

class StatusRgb {
 public:
  explicit StatusRgb(int pin) : led_(1, pin, NEO_GRB + NEO_KHZ800) {}

  void begin() {
    led_.begin();
    led_.setBrightness(40);
    setConnected(false);
    setAp(false);
  }

  void setConnected(bool value) { connected_ = value; apply(); }
  void setAp(bool value) { ap_ = value; apply(); }

  void update(uint32_t now) {
    if (ap_) {
      apply();
      return;
    }
    if (connected_) {
      apply();
      return;
    }
    if (now - lastBlink_ > 350) {
      lastBlink_ = now;
      blink_ = !blink_;
      apply();
    }
  }

 private:
  Adafruit_NeoPixel led_;
  bool connected_ = false;
  bool ap_ = false;
  bool blink_ = false;
  uint32_t lastBlink_ = 0;

  void apply() {
    if (ap_) {
      led_.setPixelColor(0, led_.Color(180, 0, 0));
    } else if (connected_) {
      led_.setPixelColor(0, led_.Color(0, 180, 60));
    } else {
      led_.setPixelColor(0, led_.Color(blink_ ? 200 : 30, blink_ ? 160 : 20, 0));
    }
    led_.show();
  }
};
