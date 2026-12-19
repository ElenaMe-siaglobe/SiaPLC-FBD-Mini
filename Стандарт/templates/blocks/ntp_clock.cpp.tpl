/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <time.h>

class NtpClock {
 public:
  explicit NtpClock(int32_t gmtOffset) : gmtOffset_(gmtOffset) {}

  void begin() {
    configTime(gmtOffset_, 0, "pool.ntp.org", "time.nist.gov");
  }

  void update(uint32_t now) {
    if (now - last_ < 1000) return;
    last_ = now;
    struct tm value;
    if (getLocalTime(&value, 0)) {
      char buffer[9];
      strftime(buffer, sizeof(buffer), "%H:%M:%S", &value);
      time_ = String(buffer);
      synced_ = true;
    }
  }

  String time() const { return time_; }
  bool synced() const { return synced_; }

  // Эпоха для журнала: 0, пока часы не синхронизированы (после 2020 года — время есть).
  int32_t epoch() const {
    time_t value = ::time(nullptr);
    return value > 1600000000 ? static_cast<int32_t>(value) : 0;
  }

 private:
  int32_t gmtOffset_;
  String time_ = "--:--:--";
  bool synced_ = false;
  uint32_t last_ = 0;
};
