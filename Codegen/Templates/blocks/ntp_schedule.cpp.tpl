/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <time.h>

class NtpSchedule {
 public:
  NtpSchedule(int onHour, int onMinute, int offHour, int offMinute)
      : on_(onHour * 60 + onMinute), off_(offHour * 60 + offMinute) {}
  void begin() { configTime(0, 0, "pool.ntp.org"); }
  void setEnable(bool value) { enable_ = value; }
  void update(uint32_t) {
    if (!enable_) { q_ = false; return; }
    // Системное время Arduino/ESP синхронизирует configTime; до синхронизации epoch мал.
    int64_t epoch = static_cast<int64_t>(::time(nullptr));
    if (epoch < 1600000000) { q_ = false; return; }  // NTP ещё не синхронизирован
    time_t now = static_cast<time_t>(epoch);
    struct tm local;
    localtime_r(&now, &local);
    int minuteOfDay = local.tm_hour * 60 + local.tm_min;
    q_ = on_ <= off_ ? (minuteOfDay >= on_ && minuteOfDay < off_)
                     : (minuteOfDay >= on_ || minuteOfDay < off_);
  }
  bool q() const { return q_; }
 private:
  int on_;
  int off_;
  bool enable_ = true;
  bool q_ = false;
};
