/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <Preferences.h>

class WebControl {
 public:
  explicit WebControl(const char* key) : key_(key) {}
  // Необязательные значения по умолчанию для стандартных экранных органов:
  // ими пользуются hmi.web_switch и hmi.web_slider, пока в NVS ещё нет записи.
  WebControl(const char* key, bool defaultBool, float defaultNumber)
      : key_(key), defaultBool_(defaultBool), defaultNumber_(defaultNumber) {}
  void begin() {
    prefs_.begin("blockcomp", false);
    value_ = prefs_.getBool(key_.c_str(), defaultBool_);
    number_ = prefs_.getFloat((String(key_) + "_n").c_str(), defaultNumber_);
    numberSet_ = prefs_.isKey((String(key_) + "_n").c_str());
  }
  void update(uint32_t now) {
    // Импульс приходит из веб-обработчика уже после снимка now: millis() там больше,
    // и беззнаковая разность даёт огромное число — импульс гас бы в тот же такт.
    // Считаем разность знаковой: пока она мала или отрицательна, импульс жив.
    if (pulse_ && (int32_t)(now - pulseAt_) >= 250) {
      value_ = false;
      pulse_ = false;
      event_ = 0;
      dirty_ = true;
    }
    if (!dirty_) return;
    if (dirtyAt_ == 0) dirtyAt_ = now;
    if (now - dirtyAt_ < 1500) return;
    prefs_.putBool(key_.c_str(), value_);
    prefs_.putFloat((String(key_) + "_n").c_str(), number_);
    dirty_ = false;
    dirtyAt_ = 0;
  }
  void set(bool value) { value_ = value; pulse_ = false; dirty_ = true; }
  void toggle() { value_ = !value_; pulse_ = false; dirty_ = true; }
  // Импульс — только в памяти: после перезагрузки кнопка всегда false,
  // а частые нажатия не изнашивают Flash (Preferences не трогаем).
  void pulse() { value_ = true; pulse_ = true; pulseAt_ = millis(); event_ = kEventOpenByButton; }
  void setNumber(float value) { number_ = value; numberSet_ = true; dirty_ = true; }
  bool value() const { return value_; }
  float number() const { return number_; }
  // Для необязательной ручной команды: до первого ввода это NaN, а не ложный ноль.
  float numberOrNan() const { return numberSet_ ? number_ : NAN; }

  // Код события для журнала: 2 — открыто кнопкой. Живёт, пока идёт импульс
  // (250 мс), поэтому журнал успевает прочитать его в любом порядке блоков.
  int event() const { return event_; }

 private:
  // Общий язык журнала: 2 — открытие кнопкой (остальные коды даёт база ключей).
  static const int kEventOpenByButton = 2;

  String key_;
  bool defaultBool_ = false;
  float defaultNumber_ = 0;
  Preferences prefs_;
  bool value_ = false;
  float number_ = 0;
  bool numberSet_ = false;
  bool dirty_ = false;
  uint32_t dirtyAt_ = 0;
  bool pulse_ = false;
  uint32_t pulseAt_ = 0;
  int event_ = 0;
};
