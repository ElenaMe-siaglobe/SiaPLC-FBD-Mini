/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <Preferences.h>

// Цифры часов для MAX7219: собирает строку времени/даты по настройкам из settings.json.
// Настройки можно менять с веб-панели: значения хранятся в NVS и применяются сразу.
// Мелкие секунды передаются в матрицу в квадратных скобках: 18:23 [45].
class ClockFace {
 public:
  explicit ClockFace(const char* key) : key_(key ? key : "") {}

  const char* key() const { return key_.c_str(); }

  void begin() {
    defaults_();
    load_();
    update(0);
  }

  void setHour(int value) { hour_ = value; }
  void setMinute(int value) { minute_ = value; }
  void setSecond(int value) { second_ = value; }
  void setDay(int value) { day_ = value; }
  void setMonth(int value) { month_ = value; }
  void setYear(int value) { year_ = value; }
  void setWeekday(int value) { weekday_ = value; }
  void setSynced(bool value) { synced_ = value; }

  int brightness() const { return brightness_; }
  String text() const { return text_; }

  String settingsJson() const {
    String s = "{";
    s += "\"brightness\":" + String(brightness_) + ",";
    s += "\"showSeconds\":" + String(showSeconds_ ? "true" : "false") + ",";
    s += "\"secondsSmall\":" + String(secondsSmall_ ? "true" : "false") + ",";
    s += "\"blinkColon\":" + String(blinkColon_ ? "true" : "false") + ",";
    s += "\"secondsColon\":" + String(secondsColon_ ? "true" : "false") + ",";
    s += "\"alternate\":" + String(alternate_ ? "true" : "false") + ",";
    s += "\"timeSeconds\":" + String(timeSeconds_) + ",";
    s += "\"dateSeconds\":" + String(dateSeconds_) + ",";
    s += "\"dateFormat\":\"" + dateFormat_ + "\",";
    s += "\"showYear\":" + String(showYear_ ? "true" : "false") + ",";
    s += "\"padHour\":" + String(padHour_ ? "true" : "false");
    s += "}";
    return s;
  }

  bool setSetting(const String& field, const String& raw) {
    if (field == "brightness") {
      bool ok = false;
      long value = parseLong_(raw, &ok);
      if (!ok) return false;
      int next = static_cast<int>(value);
      if (next < 0) next = 0;
      if (next > 15) next = 15;
      if (brightness_ != next) {
        brightness_ = next;
        saveInt_("bright", brightness_);
      }
      return true;
    }

    if (field == "timeSeconds" || field == "dateSeconds") {
      bool ok = false;
      long value = parseLong_(raw, &ok);
      if (!ok) return false;
      int next = static_cast<int>(value);
      if (next < 1) next = 1;
      if (next > 3600) next = 3600;
      if (field == "timeSeconds") {
        if (timeSeconds_ != next) {
          timeSeconds_ = next;
          saveInt_("timeSec", timeSeconds_);
        }
      } else {
        if (dateSeconds_ != next) {
          dateSeconds_ = next;
          saveInt_("dateSec", dateSeconds_);
        }
      }
      return true;
    }

    if (field == "dateFormat") {
      String value = raw;
      value.trim();
      if (!isDateFormat_(value)) return false;
      if (dateFormat_ != value) {
        dateFormat_ = value;
        saveString_("dateFmt", dateFormat_);
      }
      return true;
    }

    bool parsed = false;
    if (!parseBool_(raw, &parsed)) return false;

    if (field == "showSeconds") {
      if (showSeconds_ != parsed) { showSeconds_ = parsed; saveBool_("secShow", showSeconds_); }
      return true;
    }
    if (field == "secondsSmall") {
      if (secondsSmall_ != parsed) { secondsSmall_ = parsed; saveBool_("secSmall", secondsSmall_); }
      return true;
    }
    if (field == "blinkColon") {
      if (blinkColon_ != parsed) { blinkColon_ = parsed; saveBool_("blinkCol", blinkColon_); }
      return true;
    }
    if (field == "secondsColon") {
      if (secondsColon_ != parsed) { secondsColon_ = parsed; saveBool_("secCol", secondsColon_); }
      return true;
    }
    if (field == "alternate") {
      if (alternate_ != parsed) { alternate_ = parsed; saveBool_("altDate", alternate_); }
      return true;
    }
    if (field == "showYear") {
      if (showYear_ != parsed) { showYear_ = parsed; saveBool_("showYear", showYear_); }
      return true;
    }
    if (field == "padHour") {
      if (padHour_ != parsed) { padHour_ = parsed; saveBool_("padHour", padHour_); }
      return true;
    }
    return false;
  }

  bool resetSettings() {
    defaults_();
    Preferences prefs;
    bool ok = true;
    if (prefs.begin("fbd-clock", false)) {
      const char* keys[] = {"bright", "secShow", "secSmall", "blinkCol", "secCol",
                            "altDate", "timeSec", "dateSec", "dateFmt", "showYear", "padHour"};
      for (size_t i = 0; i < sizeof(keys) / sizeof(keys[0]); ++i) {
        if (prefs.isKey(keys[i]) && !prefs.remove(keys[i])) ok = false;
      }
      prefs.end();
    } else {
      ok = false;
    }
    update(0);
    return ok;
  }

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
    const int position = (hour * 3600 + minute * 60 + second) % total;
    const bool showDate = alternate_ && position >= timeSeconds_;
    text_ = showDate ? dateText_() : timeText_(hour, minute, second);
  }

 private:
  void defaults_() {
    brightness_ = @@CLOCK_DEFAULT_BRIGHTNESS@@;
    showSeconds_ = @@CLOCK_DEFAULT_SHOW_SECONDS@@;
    secondsSmall_ = @@CLOCK_DEFAULT_SECONDS_SMALL@@;
    blinkColon_ = @@CLOCK_DEFAULT_BLINK_COLON@@;
    secondsColon_ = @@CLOCK_DEFAULT_SECONDS_COLON@@;
    alternate_ = @@CLOCK_DEFAULT_ALTERNATE@@;
    timeSeconds_ = @@CLOCK_DEFAULT_TIME_SECONDS@@;
    dateSeconds_ = @@CLOCK_DEFAULT_DATE_SECONDS@@;
    dateFormat_ = @@CLOCK_DEFAULT_DATE_FORMAT@@;
    showYear_ = @@CLOCK_DEFAULT_SHOW_YEAR@@;
    padHour_ = @@CLOCK_DEFAULT_PAD_HOUR@@;
  }

  void load_() {
    Preferences prefs;
    if (!prefs.begin("fbd-clock", true)) return;
    if (prefs.isKey("bright")) {
      brightness_ = prefs.getInt("bright", brightness_);
      if (brightness_ < 0) brightness_ = 0;
      if (brightness_ > 15) brightness_ = 15;
    }
    if (prefs.isKey("secShow")) showSeconds_ = prefs.getBool("secShow", showSeconds_);
    if (prefs.isKey("secSmall")) secondsSmall_ = prefs.getBool("secSmall", secondsSmall_);
    if (prefs.isKey("blinkCol")) blinkColon_ = prefs.getBool("blinkCol", blinkColon_);
    if (prefs.isKey("secCol")) secondsColon_ = prefs.getBool("secCol", secondsColon_);
    if (prefs.isKey("altDate")) alternate_ = prefs.getBool("altDate", alternate_);
    if (prefs.isKey("timeSec")) {
      timeSeconds_ = prefs.getInt("timeSec", timeSeconds_);
      if (timeSeconds_ < 1) timeSeconds_ = 1;
      if (timeSeconds_ > 3600) timeSeconds_ = 3600;
    }
    if (prefs.isKey("dateSec")) {
      dateSeconds_ = prefs.getInt("dateSec", dateSeconds_);
      if (dateSeconds_ < 1) dateSeconds_ = 1;
      if (dateSeconds_ > 3600) dateSeconds_ = 3600;
    }
    if (prefs.isKey("dateFmt")) {
      String stored = prefs.getString("dateFmt", dateFormat_);
      stored.trim();
      if (isDateFormat_(stored)) dateFormat_ = stored;
    }
    if (prefs.isKey("showYear")) showYear_ = prefs.getBool("showYear", showYear_);
    if (prefs.isKey("padHour")) padHour_ = prefs.getBool("padHour", padHour_);
    prefs.end();
  }

  static bool isDateFormat_(const String& value) {
    return value == "date_dot" || value == "date_space" || value == "date_word" ||
           value == "weekday" || value == "weekday_short";
  }

  static bool parseBool_(const String& raw, bool* out) {
    String value = raw;
    value.trim();
    value.toLowerCase();
    if (value == "1" || value == "true" || value == "on" || value == "yes" || value == "да") {
      *out = true;
      return true;
    }
    if (value == "0" || value == "false" || value == "off" || value == "no" || value == "нет") {
      *out = false;
      return true;
    }
    return false;
  }

  static long parseLong_(const String& raw, bool* ok) {
    String value = raw;
    value.trim();
    if (value.length() == 0) { *ok = false; return 0; }
    int start = (value[0] == '-' || value[0] == '+') ? 1 : 0;
    if (start >= static_cast<int>(value.length())) { *ok = false; return 0; }
    for (int i = start; i < static_cast<int>(value.length()); ++i) {
      if (value[i] < '0' || value[i] > '9') { *ok = false; return 0; }
    }
    *ok = true;
    return value.toInt();
  }

  static void saveBool_(const char* key, bool value) {
    Preferences prefs;
    if (prefs.begin("fbd-clock", false)) { prefs.putBool(key, value); prefs.end(); }
  }
  static void saveInt_(const char* key, int value) {
    Preferences prefs;
    if (prefs.begin("fbd-clock", false)) { prefs.putInt(key, value); prefs.end(); }
  }
  static void saveString_(const char* key, const String& value) {
    Preferences prefs;
    if (prefs.begin("fbd-clock", false)) { prefs.putString(key, value); prefs.end(); }
  }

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
      out += secondsColon_ ? ":" : " ";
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

    if (dateFormat_ == "weekday_short") return String(weekdayShort_(weekday));
    if (dateFormat_ == "weekday") {
      String full = String(weekdayName_(weekday));
      if (glyphCount_(full) > 10) return String(weekdayShort_(weekday));
      return full;
    }
    if (month == 0) return "--";

    int year = year_ % 100;
    if (year < 0) year += 100;
    if (dateFormat_ == "date_dot") {
      String out = pad2_(day) + "." + pad2_(month);
      if (showYear_) out += "." + pad2_(year);
      return out;
    }
    if (dateFormat_ == "date_space") {
      String out = pad2_(day) + " " + pad2_(month);
      if (showYear_) out += " " + pad2_(year);
      return out;
    }
    String full = pad2_(day) + " " + String(monthName_(month));
    if (glyphCount_(full) > 10) full = pad2_(day) + " " + String(monthShort_(month));
    return full;
  }

  String key_;
  int brightness_ = 8;
  bool showSeconds_ = true;
  bool secondsSmall_ = true;
  bool blinkColon_ = true;
  bool secondsColon_ = true;
  bool alternate_ = true;
  int timeSeconds_ = 55;
  int dateSeconds_ = 5;
  String dateFormat_ = "date_word";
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
