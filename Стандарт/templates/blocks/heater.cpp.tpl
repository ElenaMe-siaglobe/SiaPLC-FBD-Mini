/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio / SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// ТЭН промышленной печи: мощность 0..1 приходит через SSR.
class Heater {
 public:
  void begin() { power_ = 0; }
  void setPower(float value) { power_ = value < 0 ? 0 : (value > 1 ? 1 : value); }
  void update(uint32_t) {}
 private:
  float power_ = 0;
};
