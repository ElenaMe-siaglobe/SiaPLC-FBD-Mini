/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Системная шапка страницы: публикует под своим ключом заголовок, статус и тревогу.
// Вёрстку рисует штатный виджет «Веб-шапка»; в прошивке только данные.
class WebHeader {
 public:
  explicit WebHeader(const char* key) : key_(key) {}

  void begin() { dirty_ = true; }
  void setTitle(const String& value) { title_ = value; dirty_ = true; }
  void setStatus(const String& value) { status_ = value; dirty_ = true; }
  void setAlarm(bool value) { alarm_ = value; dirty_ = true; }

  void update(uint32_t) {
    if (!dirty_) return;
    String json = "{\"title\":" + quote(title_) +
                  ",\"status\":" + quote(status_) +
                  ",\"alarm\":" + (alarm_ ? "true" : "false") + "}";
    // Общий список значений страницы: ключ шапки и её поля.
    WebPage::publishRaw(key_, json);
    dirty_ = false;
  }

 private:
  static String quote(const String& value) {
    String out = "\"";
    for (size_t i = 0; i < value.length(); i++) {
      char c = value[i];
      if (c == '"' || c == '\\') out += '\\';
      out += c;
    }
    out += "\"";
    return out;
  }

  String key_;
  String title_;
  String status_;
  bool alarm_ = false;
  bool dirty_ = true;
};

