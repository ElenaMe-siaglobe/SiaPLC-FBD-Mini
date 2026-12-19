/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <time.h>

// Сетевой источник точного времени. Часовой пояс и календарь не его забота:
// блок отдаёт честный UTC epoch, флаг синхронизации и активный адрес сервера.
class NtpClock {
 public:
  explicit NtpClock(const char* server) {
    configured_ = normalize_(server);
    active_ = configured_;
    requested_ = configured_;
  }

  void begin() {
    configTime(0, 0, active_.c_str(), "time.nist.gov");
  }

  // Вход server можно менять из HMI или settings.json. Пустая строка возвращает
  // адрес из параметра. configTime зовём только при реальной смене адреса.
  void setServer(const String& value) {
    String next = value;
    next.trim();
    if (next.length() == 0) next = configured_;
    if (next == requested_) return;
    requested_ = next;
    serverPending_ = true;
  }

  void update(uint32_t now) {
    if (serverPending_) {
      serverPending_ = false;
      if (requested_ != active_) {
        active_ = requested_;
        configTime(0, 0, active_.c_str(), "time.nist.gov");
      }
    }
    if (now - last_ < 1000) return;
    last_ = now;
    time_t current = ::time(nullptr);
    if (current > 1600000000) {
      epoch_ = static_cast<int32_t>(current);
      synced_ = true;
    } else {
      epoch_ = 0;
      synced_ = false;
    }
  }

  bool synced() const { return synced_; }
  int32_t epoch() const { return epoch_; }
  String server() const { return active_; }

 private:
  static String normalize_(const char* value) {
    String text = value ? String(value) : String("");
    text.trim();
    return text.length() > 0 ? text : String("pool.ntp.org");
  }

  String configured_;
  String active_;
  String requested_;
  bool serverPending_ = false;
  bool synced_ = false;
  int32_t epoch_ = 0;
  uint32_t last_ = 0;
};
