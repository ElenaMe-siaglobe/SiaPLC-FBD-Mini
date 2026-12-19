/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio / SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Внешняя нагрузка шкафа: вентилятор, лампа или сирена.
class LoadDevice {
 public:
  explicit LoadDevice(const char* label) : label_(label) {}
  void begin() { on_ = false; last_ = false; }
  void setOn(bool value) { on_ = value; }
  void update(uint32_t) {
    if (on_ != last_) {
      Serial.printf("[LOAD] %s: %s\n", label_, on_ ? "ON" : "OFF");
      last_ = on_;
    }
  }
 private:
  const char* label_;
  bool on_ = false;
  bool last_ = false;
};
