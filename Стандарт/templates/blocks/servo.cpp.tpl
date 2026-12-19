/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <ESP32Servo.h>

class ServoAxis {
 public:
  ServoAxis(int pin, int minUs, int maxUs) : pin_(pin), minUs_(minUs), maxUs_(maxUs) {}
  void begin() { g_hal->servoAttach(pin_, minUs_, maxUs_); setAngle(0); }
  void update(uint32_t) { g_hal->servoWrite(pin_, (int)angle_); }
  void setAngle(float value) { angle_ = value < 0 ? 0 : (value > 180 ? 180 : value); }
  void set(float value) { setAngle(value); }
  float angle() const { return angle_; }
 private:
  int pin_; int minUs_; int maxUs_; float angle_ = 0;
};
