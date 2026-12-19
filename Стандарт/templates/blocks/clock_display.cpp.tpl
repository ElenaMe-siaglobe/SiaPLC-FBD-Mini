/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ClockDisplay {
 public:
  void begin() {}
  void setHour(int value) { hour_ = value; }
  void setMinute(int value) { minute_ = value; }
  void setSecond(int value) { second_ = value; }
  void update(uint32_t) {
    int hour = hour_ % 24; if (hour < 0) { hour += 24; }
    int minute = minute_ % 60; if (minute < 0) { minute += 60; }
    int second = second_ % 60; if (second < 0) { second += 60; }
    value_ = hour * 100 + minute;
    colon_ = (second % 2) == 0;
  }
  int value() const { return value_; }
  bool colon() const { return colon_; }
 private:
  int hour_ = 0;
  int minute_ = 0;
  int second_ = 0;
  int value_ = 0;
  bool colon_ = false;
};
