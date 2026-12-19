/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio / SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Твердотельное реле SSR 25 А: управляющий ШИМ 0..1 с выхода ПЛК.
// Силовой ТЭН подключается через SSR; радиатор обязателен.
class Ssr {
 public:
  void begin() { control_ = 0; }
  void setControl(float value) { control_ = value < 0 ? 0 : (value > 1 ? 1 : value); }
  void update(uint32_t) {}
  float load() const { return control_; }
 private:
  float control_ = 0;
};
