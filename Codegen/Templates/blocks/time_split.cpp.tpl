/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <time.h>

// Локальный календарь: только арифметика epoch + смещение и gmtime_r.
// Никаких сетевых вызовов и блокировок — результат полностью детерминирован.
class TimeSplit {
 public:
  explicit TimeSplit(int32_t gmtOffset) : gmtOffset_(gmtOffset) {
    reset_();
  }

  void begin() { reset_(); }

  void setEpoch(int32_t value) { epoch_ = value; }
  void setGmtOffset(int32_t value) { gmtOffset_ = value; }

  void update(uint32_t) {
    if (epoch_ <= 0) { reset_(); return; }
    int64_t shifted = static_cast<int64_t>(epoch_) + static_cast<int64_t>(gmtOffset_);
    if (shifted <= 0) { reset_(); return; }
    time_t stamp = static_cast<time_t>(shifted);
    struct tm parts;
    if (gmtime_r(&stamp, &parts) == nullptr) { reset_(); return; }
    hour_ = parts.tm_hour;
    minute_ = parts.tm_min;
    second_ = parts.tm_sec;
    day_ = parts.tm_mday;
    month_ = parts.tm_mon + 1;
    year_ = parts.tm_year + 1900;
    // 1 = понедельник … 7 = воскресенье — та же нумерация, что у старого NtpClock.
    weekday_ = ((parts.tm_wday + 6) % 7) + 1;
    snprintf(buffer_, sizeof(buffer_), "%02d:%02d:%02d", hour_, minute_, second_);
    time_ = buffer_;
  }

  int hour() const { return hour_; }
  int minute() const { return minute_; }
  int second() const { return second_; }
  int day() const { return day_; }
  int month() const { return month_; }
  int year() const { return year_; }
  int weekday() const { return weekday_; }
  String time() const { return time_; }

 private:
  void reset_() {
    hour_ = 0;
    minute_ = 0;
    second_ = 0;
    day_ = 0;
    month_ = 0;
    year_ = 0;
    weekday_ = 0;
    time_ = "00:00:00";
  }

  int32_t gmtOffset_;
  int32_t epoch_ = 0;
  int hour_ = 0;
  int minute_ = 0;
  int second_ = 0;
  int day_ = 0;
  int month_ = 0;
  int year_ = 0;
  int weekday_ = 0;
  char buffer_[9] = "00:00:00";
  String time_ = "00:00:00";
};
