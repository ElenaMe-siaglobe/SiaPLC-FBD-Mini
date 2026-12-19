/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// MAX7219: цепочка из восьми матриц 8×8, общий экран 64×8.
#include <string.h>
// Текст приходит по проводу из схемы; панель HMI рисует ту же строку круглыми пикселями.
// Фрагмент в квадратных скобках [45] рисуется мелким шрифтом 3×5 (секунды часов).
static const char* const kMax7219CyrBig[32][7] = {
    {"00000", "00000", "01110", "00001", "01111", "10001", "01111"},  // а
    {"00110", "01000", "10000", "11110", "10001", "10001", "01110"},  // б
    {"00000", "00000", "11110", "10001", "11110", "10001", "11110"},  // в
    {"00000", "00000", "11111", "10000", "10000", "10000", "10000"},  // г
    {"00000", "01110", "01010", "01010", "01010", "11111", "10001"},  // д
    {"00000", "00000", "01110", "10001", "11111", "10000", "01110"},  // е
    {"00000", "00000", "10101", "10101", "11111", "10101", "10101"},  // ж
    {"00000", "00000", "01110", "10001", "00110", "10001", "01110"},  // з
    {"00000", "00000", "10001", "10011", "10101", "11001", "10001"},  // и
    {"01110", "00000", "10001", "10011", "10101", "11001", "10001"},  // й
    {"00000", "00000", "10001", "10010", "11100", "10010", "10001"},  // к
    {"00000", "00000", "00111", "01001", "01001", "01001", "10001"},  // л
    {"00000", "00000", "10001", "11011", "10101", "10001", "10001"},  // м
    {"00000", "00000", "10001", "10001", "11111", "10001", "10001"},  // н
    {"00000", "00000", "01110", "10001", "10001", "10001", "01110"},  // о
    {"00000", "00000", "11111", "10001", "10001", "10001", "10001"},  // п
    {"00000", "00000", "11110", "10001", "11110", "10000", "10000"},  // р
    {"00000", "00000", "01110", "10001", "10000", "10001", "01110"},  // с
    {"00000", "00000", "11111", "00100", "00100", "00100", "00100"},  // т
    {"00000", "00000", "10001", "10001", "01111", "00001", "01110"},  // у
    {"00000", "00100", "01110", "10101", "01110", "00100", "00100"},  // ф
    {"00000", "00000", "10001", "01010", "00100", "01010", "10001"},  // х
    {"00000", "10010", "10010", "10010", "10010", "11111", "00001"},  // ц
    {"00000", "00000", "10001", "10001", "01111", "00001", "00001"},  // ч
    {"00000", "00000", "10101", "10101", "10101", "10101", "11111"},  // ш
    {"00000", "10101", "10101", "10101", "10101", "11111", "00001"},  // щ
    {"00000", "11000", "01000", "01110", "01001", "01001", "01110"},  // ъ
    {"00000", "10001", "10001", "10001", "11001", "10101", "11001"},  // ы
    {"00000", "00000", "10000", "10000", "11110", "10001", "11110"},  // ь
    {"00000", "00000", "01110", "10001", "01111", "10001", "01110"},  // э
    {"00000", "00000", "10010", "10101", "10101", "10101", "10010"},  // ю
    {"00000", "00000", "01111", "10001", "01111", "00101", "01001"},  // я
};
static const char* const kMax7219CyrYo[7] = {
    "01010", "00000", "01110", "10001", "11111", "10000", "01110"};

class Max7219Matrix64x8Probe {
 public:
  Max7219Matrix64x8Probe(uint8_t din, uint8_t clk, uint8_t cs, uint8_t brightness,
                    bool reverseModules, bool reverseColumns, bool reverseRows,
                    const char* moduleType)
      : din_(din), clk_(clk), cs_(cs),
        brightness_(clamp_(brightness)),
        defaultBrightness_(clamp_(brightness)),
        reverseModules_(reverseModules), reverseColumns_(reverseColumns),
        reverseRows_(reverseRows),
        mapRow_(moduleType != nullptr && strcmp(moduleType, "fc16") == 0),
        defaultMapRow_(moduleType != nullptr && strcmp(moduleType, "fc16") == 0),
        defaultReverseModules_(reverseModules),
        defaultReverseColumns_(reverseColumns),
        defaultReverseRows_(reverseRows) {
    probeKey_ = nullptr;
    copyName_(pattern_, sizeof(pattern_), "text");
    copyName_(defaultPattern_, sizeof(defaultPattern_), "text");
  }

  // Диагностический вариант: раскладка и узор управляются с веб-панели.
  Max7219Matrix64x8Probe(uint8_t din, uint8_t clk, uint8_t cs, uint8_t brightness,
                    bool reverseModules, bool reverseColumns, bool reverseRows,
                    const char* map, const char* pattern, const char* probeKey)
      : din_(din), clk_(clk), cs_(cs),
        brightness_(clamp_(brightness)),
        defaultBrightness_(clamp_(brightness)),
        reverseModules_(reverseModules), reverseColumns_(reverseColumns),
        reverseRows_(reverseRows),
        mapRow_(map == nullptr || strcmp(map, "column") != 0),
        defaultMapRow_(map == nullptr || strcmp(map, "column") != 0),
        defaultReverseModules_(reverseModules),
        defaultReverseColumns_(reverseColumns),
        defaultReverseRows_(reverseRows) {
    probeKey_ = probeKey;
    const char* safePattern = validPattern_(pattern) ? pattern : "text";
    copyName_(pattern_, sizeof(pattern_), safePattern);
    copyName_(defaultPattern_, sizeof(defaultPattern_), safePattern);
  }

  void begin() {
    g_hal->pinModeOutput(din_);
    g_hal->pinModeOutput(clk_);
    g_hal->pinModeOutput(cs_);
    g_hal->digitalWrite(clk_, false);
    g_hal->digitalWrite(cs_, true);

    writeAll_(0x0F, 0x00);  // display test off
    writeAll_(0x0B, 0x07);  // scan all eight rows
    writeAll_(0x09, 0x00);  // no BCD decode: raw LED matrix
    writeAll_(0x0A, brightness_);
    writeAll_(0x0C, 0x01);  // normal operation
    for (uint8_t row = 0; row < 8; ++row) {
      writeAll_(static_cast<uint8_t>(row + 1), 0x00);
    }
    nextCycleMs_ = g_hal->millis() + 1500;
    nextWalkMs_ = g_hal->millis() + 250;
    dirty_ = true;
  }

  void setText(const String& value) {
    if (text_ == value) return;
    text_ = value;
    if (strcmp(pattern_, "text") == 0) dirty_ = true;
  }

  void setBrightness(int value) {
    if (webBrightness_) return;
    applyBrightness_(clamp_(value));
  }

  void update(uint32_t now) {
    if (probeKey_ != nullptr) {
      if (autoCycle_ && static_cast<int32_t>(now - nextCycleMs_) >= 0) {
        nextVariant_();
        nextCycleMs_ = now + 2200;
        dirty_ = true;
      }
      if (strcmp(pattern_, "walk") == 0 && static_cast<int32_t>(now - nextWalkMs_) >= 0) {
        nextWalkMs_ = now + 220;
        ++walkX_;
        if (walkX_ >= 64) { walkX_ = 0; ++walkY_; if (walkY_ >= 8) walkY_ = 0; }
        dirty_ = true;
      }
    }
    if (!dirty_) return;
    render_();
    flush_();
    dirty_ = false;
  }

  String settingsJson() const {
    String s = "{\"pattern\":\"";
    s += pattern_;
    s += "\",\"map\":\"";
    s += mapRow_ ? "row" : "column";
    s += "\",\"flipColumns\":";
    s += reverseColumns_ ? "true" : "false";
    s += ",\"flipRows\":";
    s += reverseRows_ ? "true" : "false";
    s += ",\"reverseModules\":";
    s += reverseModules_ ? "true" : "false";
    s += ",\"brightness\":";
    s += String(brightness_);
    s += ",\"auto\":";
    s += autoCycle_ ? "true" : "false";
    s += "}";
    return s;
  }

  bool setSetting(const String& field, const String& value) {
    if (field == "pattern") {
      if (!validPattern_(value.c_str())) return false;
      copyName_(pattern_, sizeof(pattern_), value.c_str());
      if (strcmp(pattern_, "walk") == 0) {
        walkX_ = 0; walkY_ = 0; nextWalkMs_ = g_hal->millis() + 250;
      }
      dirty_ = true;
      return true;
    }
    if (field == "map") {
      if (value != "row" && value != "column") return false;
      mapRow_ = value == "row";
      autoCycle_ = false;
      dirty_ = true;
      return true;
    }
    if (field == "flipColumns") {
      reverseColumns_ = readBool_(value, reverseColumns_);
      autoCycle_ = false;
      dirty_ = true;
      return true;
    }
    if (field == "flipRows") {
      reverseRows_ = readBool_(value, reverseRows_);
      autoCycle_ = false;
      dirty_ = true;
      return true;
    }
    if (field == "reverseModules") {
      reverseModules_ = readBool_(value, reverseModules_);
      autoCycle_ = false;
      dirty_ = true;
      return true;
    }
    if (field == "brightness") {
      if (value.length() == 0) return false;
      webBrightness_ = true;
      applyBrightness_(clamp_(value.toInt()));
      return true;
    }
    if (field == "auto") {
      autoCycle_ = readBool_(value, autoCycle_);
      if (autoCycle_) {
        nextCycleMs_ = g_hal->millis() + 1500;
      }
      return true;
    }
    if (field == "next") {
      nextVariant_();
      nextCycleMs_ = g_hal->millis() + 2200;
      dirty_ = true;
      return true;
    }
    return false;
  }

  bool resetSettings() {
    copyName_(pattern_, sizeof(pattern_), defaultPattern_);
    mapRow_ = defaultMapRow_;
    reverseModules_ = defaultReverseModules_;
    reverseColumns_ = defaultReverseColumns_;
    reverseRows_ = defaultReverseRows_;
    autoCycle_ = false;
    webBrightness_ = false;
    walkX_ = 0; walkY_ = 0;
    applyBrightness_(defaultBrightness_);
    dirty_ = true;
    return true;
  }

 private:
  // Крупные цифры часов и минут в стиле WiseLord/matrixclock (extra font):
  // 6×8 пикселей, все 8 строк высоты, толщина штриха 2 пикселя, скруглённые формы.
  static const char* clockDigitRow_(uint8_t digit, uint8_t row) {
    static const char* const glyphs[10][8] = {
        {"011110", "110011", "110011", "110011", "110011", "110011", "110011", "011110"},
        {"001100", "011100", "001100", "001100", "001100", "001100", "001100", "011110"},
        {"011110", "110011", "000011", "000110", "001100", "011000", "110000", "111111"},
        {"011110", "110011", "000011", "000110", "000011", "000011", "110011", "011110"},
        {"000111", "001011", "010011", "100011", "100011", "111111", "000011", "000011"},
        {"111111", "110000", "110000", "111110", "110011", "000011", "110011", "011110"},
        {"011110", "110011", "110000", "111110", "110011", "110011", "110011", "011110"},
        {"111111", "110011", "000011", "000110", "001100", "001100", "001100", "001100"},
        {"011110", "110011", "110011", "011110", "110011", "110011", "110011", "011110"},
        {"011110", "110011", "110011", "110011", "011111", "000011", "110011", "011110"}
    };
    if (digit > 9) return "000000";
    return glyphs[digit][row & 7];
  }

  static const char* clockColonRow_(uint8_t row) {
    static const char* const rows[8] = {"00", "11", "11", "00", "00", "11", "11", "00"};
    return rows[row & 7];
  }

  static const char* clockDashRow_(uint8_t row) {
    static const char* const rows[8] = {
        "000000", "000000", "000000", "111111", "111111", "000000", "000000", "000000"};
    return rows[row & 7];
  }

  static const char* clockDotRow_(uint8_t row) {
    static const char* const rows[8] = {"00", "00", "00", "00", "00", "00", "11", "11"};
    return rows[row & 7];
  }

  static int glyphAdvance_(uint32_t cp, bool small) {
    if (small) return 4;
    if (cp >= '0' && cp <= '9') return 7;
    if (cp == ':') return 3;
    if (cp == '-') return 7;
    if (cp == '.') return 3;
    if (cp == ' ') return 5;
    return 6;
  }

  static const char* bigGlyphRow_(char ch, uint8_t row) {
    static const char* const digits[10][7] = {
        {"01110", "10001", "10011", "10101", "11001", "10001", "01110"},
        {"00100", "01100", "00100", "00100", "00100", "00100", "01110"},
        {"01110", "10001", "00001", "00010", "00100", "01000", "11111"},
        {"11110", "00001", "00001", "01110", "00001", "00001", "11110"},
        {"00010", "00110", "01010", "10010", "11111", "00010", "00010"},
        {"11111", "10000", "10000", "11110", "00001", "00001", "11110"},
        {"01110", "10000", "10000", "11110", "10001", "10001", "01110"},
        {"11111", "00001", "00010", "00100", "01000", "01000", "01000"},
        {"01110", "10001", "10001", "01110", "10001", "10001", "01110"},
        {"01110", "10001", "10001", "01111", "00001", "00001", "01110"}
    };
    static const char* const colon[7] = {
        "00000", "00000", "00100", "00000", "00100", "00000", "00000"
    };
    static const char* const dash[7] = {
        "00000", "00000", "00000", "11111", "00000", "00000", "00000"
    };
    static const char* const dot[7] = {
        "00000", "00000", "00000", "00000", "00000", "00000", "00100"
    };
    static const char* const blank[7] = {
        "00000", "00000", "00000", "00000", "00000", "00000", "00000"
    };

    if (row >= 7) return blank[0];
    if (ch >= '0' && ch <= '9') return digits[ch - '0'][row];
    if (ch == ':') return colon[row];
    if (ch == '-') return dash[row];
    if (ch == '.') return dot[row];
    return blank[row];
  }

  static const char* bigCyrRow_(uint32_t cp, uint8_t row) {
    if (row >= 7) return "00000";
    if (cp == 0x0451) return kMax7219CyrYo[row];
    if (cp >= 0x0430 && cp <= 0x044F) return kMax7219CyrBig[cp - 0x0430][row];
    return nullptr;
  }

  static const char* smallRow_(uint32_t cp, uint8_t row) {
    static const char* const digits[10][5] = {
        {"111", "101", "101", "101", "111"},
        {"010", "110", "010", "010", "111"},
        {"111", "001", "111", "100", "111"},
        {"111", "001", "111", "001", "111"},
        {"101", "101", "111", "001", "001"},
        {"111", "100", "111", "001", "111"},
        {"111", "100", "111", "101", "111"},
        {"111", "001", "010", "010", "010"},
        {"111", "101", "111", "101", "111"},
        {"111", "101", "111", "001", "111"}
    };
    static const char* const colon[5] = {"000", "010", "000", "010", "000"};
    static const char* const dash[5] = {"000", "000", "111", "000", "000"};
    static const char* const dot[5] = {"000", "000", "000", "000", "010"};
    static const char* const blank[5] = {"000", "000", "000", "000", "000"};
    if (row >= 5) return blank[0];
    if (cp >= '0' && cp <= '9') return digits[cp - '0'][row];
    if (cp == ':') return colon[row];
    if (cp == '-') return dash[row];
    if (cp == '.') return dot[row];
    return blank[row];
  }

  static uint32_t nextCodepoint_(const String& value, int& index) {
    const int length = static_cast<int>(value.length());
    unsigned char first = static_cast<unsigned char>(value[index]);
    if (first < 0x80) {
      ++index;
      return first;
    }
    if ((first & 0xE0) == 0xC0 && index + 1 < length) {
      unsigned char second = static_cast<unsigned char>(value[index + 1]);
      index += 2;
      return (static_cast<uint32_t>(first & 0x1F) << 6) | static_cast<uint32_t>(second & 0x3F);
    }
    ++index;
    return 0;
  }

  static int measureWidth_(const String& value) {
    int width = 0;
    bool small = false;
    for (int index = 0; index < static_cast<int>(value.length());) {
      unsigned char first = static_cast<unsigned char>(value[index]);
      if (first == '[') { small = true; ++index; continue; }
      if (first == ']') { small = false; ++index; continue; }
      const uint32_t cp = nextCodepoint_(value, index);
      width += glyphAdvance_(cp, small);
    }
    return width > 0 ? width - 1 : 0;
  }

  void setPixel_(int x, int y) {
    if (x < 0 || x >= 64 || y < 0 || y >= 8) return;
    bitmap_[y][x] = 1;
  }

  void render_() {
    for (uint8_t y = 0; y < 8; ++y) {
      for (uint8_t x = 0; x < 64; ++x) bitmap_[y][x] = 0;
    }
    if (strcmp(pattern_, "text") == 0) { renderText_(); return; }
    if (strcmp(pattern_, "walk") == 0) { setPixel_(walkX_, walkY_); return; }
    if (strcmp(pattern_, "dot") == 0) { setPixel_(0, 0); return; }
    if (strcmp(pattern_, "outline") == 0) {
      for (uint8_t x = 0; x < 64; ++x) { setPixel_(x, 0); setPixel_(x, 7); }
      for (uint8_t y = 0; y < 8; ++y) { setPixel_(0, y); setPixel_(63, y); }
      return;
    }
    if (strcmp(pattern_, "rows") == 0) {
      for (uint8_t y = 0; y < 8; y += 2) {
        for (uint8_t x = 0; x < 64; ++x) setPixel_(x, y);
      }
      return;
    }
    if (strcmp(pattern_, "columns") == 0) {
      for (uint8_t x = 0; x < 64; x += 4) {
        for (uint8_t y = 0; y < 8; ++y) setPixel_(x, y);
      }
      return;
    }
    if (strcmp(pattern_, "diagonal") == 0) {
      for (uint8_t x = 0; x < 64; ++x) setPixel_(x, x / 8);
      return;
    }
    if (strcmp(pattern_, "modules") == 0) {
      for (uint8_t m = 0; m < 8; ++m) {
        for (uint8_t i = 0; i < 8; ++i) {
          setPixel_(m * 8 + i, m);
          setPixel_(m * 8 + m, i);
        }
      }
      return;
    }
    if (strcmp(pattern_, "checker") == 0) {
      for (uint8_t y = 0; y < 8; ++y) {
        for (uint8_t x = 0; x < 64; ++x) {
          if (((x + y) & 1) == 0) setPixel_(x, y);
        }
      }
      return;
    }
  }

  static bool parseClockText_(const String& raw, int& hour, int& minute, int& hourDigits,
                              int& second, bool& hasSecond, bool& secondSmall, bool& colonOn) {
    const int n = static_cast<int>(raw.length());
    int i = 0;
    int h = 0; int hd = 0;
    while (i < n && raw[i] >= '0' && raw[i] <= '9' && hd < 2) {
      h = h * 10 + (raw[i] - '0'); ++i; ++hd;
    }
    if (hd == 0 || i >= n) return false;
    const char sep1 = raw[i];
    if (sep1 != ':' && sep1 != ' ') return false;
    ++i;
    if (i + 1 >= n) return false;
    if (raw[i] < '0' || raw[i] > '9' || raw[i + 1] < '0' || raw[i + 1] > '9') return false;
    int m = (raw[i] - '0') * 10 + (raw[i + 1] - '0');
    i += 2;
    int s = 0; bool hasSec = false; bool secSmall = false;
    if (i < n) {
      const char sep2 = raw[i];
      if (sep2 != ':' && sep2 != ' ') return false;
      ++i;
      if (i >= n) return false;
      if (raw[i] == '[') {
        if (i + 3 >= n || raw[i + 3] != ']') return false;
        if (raw[i + 1] < '0' || raw[i + 1] > '9' || raw[i + 2] < '0' || raw[i + 2] > '9') return false;
        s = (raw[i + 1] - '0') * 10 + (raw[i + 2] - '0');
        hasSec = true; secSmall = true; i += 4;
      } else {
        if (i + 1 >= n) return false;
        if (raw[i] < '0' || raw[i] > '9' || raw[i + 1] < '0' || raw[i + 1] > '9') return false;
        s = (raw[i] - '0') * 10 + (raw[i + 1] - '0');
        hasSec = true; secSmall = false; i += 2;
      }
      if (i != n) return false;
    }
    hour = h; minute = m; hourDigits = hd; second = s;
    hasSecond = hasSec; secondSmall = secSmall; colonOn = (sep1 == ':');
    return true;
  }

  void drawClockDigit_(int digit, int x) {
    for (uint8_t row = 0; row < 8; ++row) {
      const char* pixels = clockDigitRow_(static_cast<uint8_t>(digit < 0 ? 0 : (digit > 9 ? 9 : digit)), row);
      for (uint8_t col = 0; col < 6; ++col) {
        if (pixels[col] == '1') setPixel_(x + col, row);
      }
    }
  }

  void drawSmallDigit_(int digit, int x) {
    if (digit < 0) digit = 0;
    if (digit > 9) digit = 9;
    const uint32_t cp = static_cast<uint32_t>('0' + digit);
    for (uint8_t row = 0; row < 5; ++row) {
      const char* pixels = smallRow_(cp, row);
      for (uint8_t col = 0; col < 3; ++col) {
        if (pixels[col] == '1') setPixel_(x + col, row + 2);
      }
    }
  }

  void renderClockLayout_(int hour, int minute, int hourDigits, int second,
                          bool hasSecond, bool secondSmall, bool colonOn) {
    // Экран 64 px: центр между столбцами 31 и 32. Двоеточие — столбцы 31..32
    // (две точки 2×2, как было). Часы заканчиваются на столбце 29 (зазор 1 px
    // до точек), минуты начинаются со столбца 34 (зазор 1 px после точек).
    // Секунды — правее минут с зазором 2 px.
    if (colonOn) {
      for (uint8_t row = 0; row < 8; ++row) {
        const char* pixels = clockColonRow_(row);
        for (uint8_t col = 0; col < 2; ++col) {
          if (pixels[col] == '1') setPixel_(31 + col, row);
        }
      }
    }
    const int hourWidth = hourDigits * 6 + (hourDigits - 1);
    const int hourX = 29 - hourWidth + 1;
    if (hourDigits >= 2) {
      drawClockDigit_(hour / 10, hourX);
      drawClockDigit_(hour % 10, hourX + 7);
    } else {
      drawClockDigit_(hour % 10, hourX);
    }
    drawClockDigit_(minute / 10, 34);
    drawClockDigit_(minute % 10, 41);
    if (hasSecond) {
      if (secondSmall) {
        drawSmallDigit_(second / 10, 49);
        drawSmallDigit_(second % 10, 53);
      } else {
        drawClockDigit_(second / 10, 49);
        drawClockDigit_(second % 10, 56);
      }
    }
  }

  void renderText_() {
    int hour = 0, minute = 0, hourDigits = 0, second = 0;
    bool hasSecond = false, secondSmall = false, colonOn = false;
    if (parseClockText_(text_, hour, minute, hourDigits, second, hasSecond, secondSmall, colonOn)) {
      renderClockLayout_(hour, minute, hourDigits, second, hasSecond, secondSmall, colonOn);
      return;
    }
    const int totalWidth = measureWidth_(text_);
    int x = totalWidth < 64 ? (64 - totalWidth) / 2 : 0;
    bool small = false;
    for (int index = 0; index < static_cast<int>(text_.length()) && x < 64;) {
      unsigned char first = static_cast<unsigned char>(text_[index]);
      if (first == '[') { small = true; ++index; continue; }
      if (first == ']') { small = false; ++index; continue; }
      const uint32_t cp = nextCodepoint_(text_, index);
      if (small) {
        for (uint8_t row = 0; row < 5; ++row) {
          const char* pixels = smallRow_(cp, row);
          for (uint8_t col = 0; col < 3; ++col) {
            if (pixels[col] == '1') setPixel_(x + col, row + 2);
          }
        }
        x += 4;
      } else if (cp >= '0' && cp <= '9') {
        for (uint8_t row = 0; row < 8; ++row) {
          const char* pixels = clockDigitRow_(static_cast<uint8_t>(cp - '0'), row);
          for (uint8_t col = 0; col < 6; ++col) {
            if (pixels[col] == '1') setPixel_(x + col, row);
          }
        }
        x += 7;
      } else if (cp == ':') {
        for (uint8_t row = 0; row < 8; ++row) {
          const char* pixels = clockColonRow_(row);
          for (uint8_t col = 0; col < 2; ++col) {
            if (pixels[col] == '1') setPixel_(x + col, row);
          }
        }
        x += 3;
      } else if (cp == '-') {
        for (uint8_t row = 0; row < 8; ++row) {
          const char* pixels = clockDashRow_(row);
          for (uint8_t col = 0; col < 6; ++col) {
            if (pixels[col] == '1') setPixel_(x + col, row);
          }
        }
        x += 7;
      } else if (cp == '.') {
        for (uint8_t row = 0; row < 8; ++row) {
          const char* pixels = clockDotRow_(row);
          for (uint8_t col = 0; col < 2; ++col) {
            if (pixels[col] == '1') setPixel_(x + col, row);
          }
        }
        x += 3;
      } else if (cp == ' ') {
        x += 5;
      } else {
        const char* ptr[7];
        for (uint8_t row = 0; row < 7; ++row) {
          const char* cyr = cp < 0x80 ? nullptr : bigCyrRow_(cp, row);
          ptr[row] = cyr != nullptr ? cyr : bigGlyphRow_(cp < 0x80 ? static_cast<char>(cp) : '\0', row);
        }
        for (uint8_t row = 0; row < 7; ++row) {
          for (uint8_t col = 0; col < 5; ++col) {
            if (ptr[row][col] == '1') setPixel_(x + col, row);
          }
        }
        x += 6;
      }
    }
  }

  void flush_() {
    if (mapRow_) {
      // Строки — цифровые регистры MAX7219, биты байта — столбцы модуля.
      for (uint8_t r = 0; r < 8; ++r) {
        const uint8_t srcY = reverseRows_ ? static_cast<uint8_t>(7 - r) : r;
        uint8_t values[8];
        for (uint8_t m = 0; m < 8; ++m) {
          uint8_t data = 0;
          for (uint8_t c = 0; c < 8; ++c) {
            if (!bitmap_[srcY][m * 8 + c]) continue;
            const uint8_t bit = reverseColumns_ ? static_cast<uint8_t>(7 - c) : c;
            data |= static_cast<uint8_t>(1U << bit);
          }
          values[m] = data;
        }
        writeChain_(static_cast<uint8_t>(8 - r), values);
      }
      return;
    }

    // Столбцы — цифровые регистры (Generic 8×8), биты байта — строки.
    for (uint8_t r = 0; r < 8; ++r) {
      const uint8_t srcCol = reverseColumns_ ? static_cast<uint8_t>(7 - r) : r;
      uint8_t values[8];
      for (uint8_t m = 0; m < 8; ++m) {
        uint8_t data = 0;
        for (uint8_t y = 0; y < 8; ++y) {
          if (!bitmap_[y][m * 8 + srcCol]) continue;
          const uint8_t bit = reverseRows_ ? y : static_cast<uint8_t>(7 - y);
          data |= static_cast<uint8_t>(1U << bit);
        }
        values[m] = data;
      }
      writeChain_(static_cast<uint8_t>(r + 1), values);
    }
  }

  static uint8_t clamp_(int value) {
    return static_cast<uint8_t>(value < 0 ? 0 : (value > 15 ? 15 : value));
  }

  static void copyName_(char* dest, size_t size, const char* src) {
    if (size == 0) return;
    if (src == nullptr) src = "";
    strncpy(dest, src, size - 1);
    dest[size - 1] = '\0';
  }

  static bool validPattern_(const char* value) {
    if (value == nullptr) return false;
    return strcmp(value, "text") == 0 || strcmp(value, "dot") == 0 ||
           strcmp(value, "outline") == 0 || strcmp(value, "rows") == 0 ||
           strcmp(value, "columns") == 0 || strcmp(value, "diagonal") == 0 ||
           strcmp(value, "modules") == 0 || strcmp(value, "checker") == 0 ||
           strcmp(value, "walk") == 0;
  }

  static bool readBool_(const String& raw, bool fallback) {
    const String value = raw;
    if (value == "1" || value.equalsIgnoreCase("true") || value.equalsIgnoreCase("on") ||
        value.equalsIgnoreCase("yes")) return true;
    if (value == "0" || value.equalsIgnoreCase("false") || value.equalsIgnoreCase("off") ||
        value.equalsIgnoreCase("no")) return false;
    return fallback;
  }

  void applyBrightness_(uint8_t next) {
    if (brightness_ == next) return;
    brightness_ = next;
    writeAll_(0x0A, brightness_);
  }

  void nextVariant_() {
    variant_ = static_cast<uint8_t>((variantFromFlags_() + 1U) & 15U);
    applyVariant_();
  }

  uint8_t variantFromFlags_() const {
    return static_cast<uint8_t>((mapRow_ ? 0U : 8U) | (reverseColumns_ ? 1U : 0U) |
                                (reverseRows_ ? 2U : 0U) | (reverseModules_ ? 4U : 0U));
  }

  void applyVariant_() {
    mapRow_ = (variant_ & 8U) == 0;
    reverseColumns_ = (variant_ & 1U) != 0;
    reverseRows_ = (variant_ & 2U) != 0;
    reverseModules_ = (variant_ & 4U) != 0;
  }

  void sendWord_(uint8_t reg, uint8_t data) {
    const uint16_t word = (static_cast<uint16_t>(reg) << 8) | data;
    for (int bit = 15; bit >= 0; --bit) {
      g_hal->digitalWrite(clk_, false);
      g_hal->digitalWrite(din_, (word >> bit) & 0x01);
      g_hal->delayMicroseconds(1);
      g_hal->digitalWrite(clk_, true);
      g_hal->delayMicroseconds(1);
    }
  }

  void writeChain_(uint8_t reg, const uint8_t* values) {
    g_hal->digitalWrite(cs_, false);
    for (int step = 0; step < 8; ++step) {
      const int module = reverseModules_ ? step : 7 - step;
      sendWord_(reg, values[module]);
    }
    g_hal->digitalWrite(cs_, true);
  }

  void writeAll_(uint8_t reg, uint8_t value) {
    uint8_t values[8];
    for (uint8_t module = 0; module < 8; ++module) values[module] = value;
    writeChain_(reg, values);
  }

  uint8_t din_;
  uint8_t clk_;
  uint8_t cs_;
  uint8_t brightness_;
  uint8_t defaultBrightness_;
  bool reverseModules_;
  bool reverseColumns_;
  bool reverseRows_;
  bool mapRow_;
  bool defaultMapRow_;
  bool defaultReverseModules_;
  bool defaultReverseColumns_;
  bool defaultReverseRows_;
  bool dirty_ = true;
  String text_ = "--:--:--";
  uint8_t bitmap_[8][64] = {};
  char defaultPattern_[12] = "text";
  char pattern_[12] = "text";
  const char* probeKey_ = nullptr;
  bool autoCycle_ = false;
  bool webBrightness_ = false;
  uint32_t nextCycleMs_ = 0;
  uint32_t nextWalkMs_ = 0;
  uint8_t walkX_ = 0;
  uint8_t walkY_ = 0;
  uint8_t variant_ = 0;
};
