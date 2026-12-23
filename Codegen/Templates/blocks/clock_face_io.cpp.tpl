/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Цифры часов для MAX7219 с обычными входами настроек.
// В отличие от ClockFace не хранит настройки внутри: каждое значение приходит
// проводом от своего стандартного кубика hmi.web_switch / hmi.web_slider.
// Мелкие секунды передаются в матрицу в квадратных скобках: 18:23 [45].
class ClockFaceIo {
 public:
  void begin() { update(0); }

  void setHour(int value) { hour_ = value; }
  void setMinute(int value) { minute_ = value; }
  void setSecond(int value) { second_ = value; }
  void setDay(int value) { day_ = value; }
  void setMonth(int value) { month_ = value; }
  void setYear(int value) { year_ = value; }
  void setWeekday(int value) { weekday_ = value; }
  void setSynced(bool value) { synced_ = value; }

  void setShowSeconds(bool value) { showSeconds_ = value; }
  void setSecondsSmall(bool value) { secondsSmall_ = value; }
  void setBlinkColon(bool value) { blinkColon_ = value; }
  void setPadHour(bool value) { padHour_ = value; }
  void setAlternate(bool value) { alternate_ = value; }
  void setShowYear(bool value) { showYear_ = value; }
  void setTimeSeconds(int value) {
    if (value < 1) value = 1;
    if (value > 3600) value = 3600;
    timeSeconds_ = value;
  }
  void setDateSeconds(int value) {
    if (value < 1) value = 1;
    if (value > 3600) value = 3600;
    dateSeconds_ = value;
  }
  void setDateFormat(int value) {
    if (value < 0) value = 0;
    if (value > 4) value = 4;
    dateFormat_ = value;
  }

  String text() const { return text_; }

  void update(uint32_t) {
    if (!synced_) {
      text_ = "--:--";
      return;
    }
    int hour = hour_;
    if (hour < 0) hour = 0;
    if (hour > 23) hour = 23;
    int minute = minute_;
    if (minute < 0) minute = 0;
    if (minute > 59) minute = 59;
    int second = second_;
    if (second < 0) second = 0;
    if (second > 59) second = 59;

    const int total = timeSeconds_ + dateSeconds_;
    const int position = total > 0 ? (hour * 3600 + minute * 60 + second) % total : 0;
    const bool showDate = alternate_ && total > 0 && position >= timeSeconds_;
    text_ = showDate ? dateText_() : timeText_(hour, minute, second);
  }

 private:
  static String pad2_(int value) {
    return value < 10 ? "0" + String(value) : String(value);
  }

  static int glyphCount_(const String& value) {
    int count = 0;
    for (size_t i = 0; i < value.length(); ++i) {
      unsigned char c = static_cast<unsigned char>(value[i]);
      if ((c & 0xC0) != 0x80) ++count;
    }
    return count;
  }

  static const char* monthName_(int month) {
    static const char* const names[12] = {
        "января", "февраля", "марта", "апреля", "мая", "июня",
        "июля", "августа", "сентября", "октября", "ноября", "декабря"};
    return (month >= 1 && month <= 12) ? names[month - 1] : "";
  }
  static const char* monthShort_(int month) {
    static const char* const names[12] = {
        "янв", "фев", "мар", "апр", "май", "июн",
        "июл", "авг", "сен", "окт", "ноя", "дек"};
    return (month >= 1 && month <= 12) ? names[month - 1] : "";
  }
  static const char* weekdayName_(int weekday) {
    static const char* const names[7] = {
        "понедельник", "вторник", "среда", "четверг", "пятница", "суббота", "воскресенье"};
    return (weekday >= 1 && weekday <= 7) ? names[weekday - 1] : "";
  }
  static const char* weekdayShort_(int weekday) {
    static const char* const names[7] = {"пн", "вт", "ср", "чт", "пт", "сб", "вс"};
    return (weekday >= 1 && weekday <= 7) ? names[weekday - 1] : "";
  }

  String timeText_(int hour, int minute, int second) const {
    String out = padHour_ ? pad2_(hour) : String(hour);
    out += (blinkColon_ && (second % 2 == 1)) ? " " : ":";
    out += pad2_(minute);
    if (showSeconds_) {
      // Перед секундами всегда пробел: отдельной точки слева от секунд нет.
      out += " ";
      String sec = pad2_(second);
      out += secondsSmall_ ? "[" + sec + "]" : sec;
    }
    return out;
  }

  String dateText_() const {
    int day = day_;
    if (day < 1 || day > 31) day = 0;
    int month = month_;
    if (month < 1 || month > 12) month = 0;
    int weekday = weekday_;
    if (weekday < 1 || weekday > 7) weekday = 1;

    if (dateFormat_ == 4) return String(weekdayShort_(weekday));
    if (dateFormat_ == 3) {
      String full = String(weekdayName_(weekday));
      if (glyphCount_(full) > 10) return String(weekdayShort_(weekday));
      return full;
    }
    if (month == 0) return "--";

    int year = year_ % 100;
    if (year < 0) year += 100;
    if (dateFormat_ == 1) {
      String out = pad2_(day) + "." + pad2_(month);
      if (showYear_) out += "." + pad2_(year);
      return out;
    }
    if (dateFormat_ == 2) {
      String out = pad2_(day) + " " + pad2_(month);
      if (showYear_) out += " " + pad2_(year);
      return out;
    }
    String full = pad2_(day) + " " + String(monthName_(month));
    if (glyphCount_(full) > 10) full = pad2_(day) + " " + String(monthShort_(month));
    return full;
  }

  bool showSeconds_ = true;
  bool secondsSmall_ = true;
  bool blinkColon_ = true;
  bool alternate_ = true;
  int timeSeconds_ = 55;
  int dateSeconds_ = 5;
  int dateFormat_ = 0;
  bool showYear_ = false;
  bool padHour_ = true;

  int hour_ = 0;
  int minute_ = 0;
  int second_ = 0;
  int day_ = 0;
  int month_ = 0;
  int year_ = 0;
  int weekday_ = 1;
  bool synced_ = false;
  String text_ = "--:--";
};
