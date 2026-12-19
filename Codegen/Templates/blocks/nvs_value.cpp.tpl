/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <Preferences.h>

class NvsValue {
 public:
  explicit NvsValue(const char* key) : key_(key) {}
  void begin() { prefs_.begin("blockcomp", false); value_ = prefs_.getFloat(key_.c_str(), 0); }
  void setValue(float value) { value_ = value; dirty_ = true; }
  void set(float value) { setValue(value); }
  void update(uint32_t now) {
    if (!dirty_) return;
    if (dirtyAt_ == 0) dirtyAt_ = now;
    if (now - dirtyAt_ < 1500) return;
    prefs_.putFloat(key_.c_str(), value_);
    dirty_ = false;
    dirtyAt_ = 0;
  }
  float value() const { return value_; }
 private:
  String key_; Preferences prefs_; float value_ = 0; bool dirty_ = false; uint32_t dirtyAt_ = 0;
};
