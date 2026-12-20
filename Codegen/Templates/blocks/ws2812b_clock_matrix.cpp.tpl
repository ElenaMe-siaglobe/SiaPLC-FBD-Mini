/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <Adafruit_NeoPixel.h>
#include <Wire.h>

// Часы с прокруткой цифр для 48×8 WS2812B. Исходный FLProg-пример Сергея Коробейникова:
// NTP → DS3231, три пары цифр 6×8 (ЧЧ:ММ:СС ↔ ДД:ММ:ГГ), плавный въезд цифры снизу вверх.
// Отрисовка на Adafruit_NeoPixel (без FastLED): индекс пикселя повторяет раскладку
// NEO_MATRIX_BOTTOM + NEO_MATRIX_RIGHT + NEO_MATRIX_COLUMNS + NEO_MATRIX_PROGRESSIVE.
static const uint8_t kSiaClkDigits[10][6] = {
    {0x7E, 0xFF, 0x81, 0x81, 0xFF, 0x7E}, // 0
    {0x00, 0x82, 0xFF, 0xFF, 0x80, 0x00}, // 1
    {0xC2, 0xE3, 0xB1, 0x99, 0x8F, 0x86}, // 2
    {0x42, 0xC3, 0x89, 0x89, 0xFF, 0x76}, // 3
    {0x38, 0x3C, 0x26, 0x23, 0xFF, 0xFF}, // 4
    {0x4F, 0xCF, 0x89, 0x89, 0xF9, 0x71}, // 5
    {0x7E, 0xFF, 0x89, 0x89, 0xFB, 0x72}, // 6
    {0x01, 0x01, 0xF1, 0xF9, 0x0F, 0x07}, // 7
    {0x76, 0xFF, 0x89, 0x89, 0xFF, 0x76}, // 8
    {0x4E, 0xDF, 0x91, 0x91, 0xFF, 0x7E}  // 9
};

class Ws2812bClockMatrix {
 public:
  Ws2812bClockMatrix(int pin, int width, int height, int brightness, int utcOffsetHours, int switchSeconds)
      : strip_(width * height, pin, NEO_GRB + NEO_KHZ800),
        width_(width), height_(height),
        brightness_(brightness < 0 ? 0 : (brightness > 255 ? 255 : brightness)),
        utcOffsetSeconds_((long)utcOffsetHours * 3600L),
        switchMs_((uint32_t)(switchSeconds < 1 ? 1 : switchSeconds) * 1000UL) {
    for (int i = 0; i < 3; i++) {
      lastValue_[i] = 0;
      shownOnes_[i] = 0;
      shownTens_[i] = 0;
      anim_[i].pending = 0;
      anim_[i].active = 0;
      anim_[i].step = 0;
      anim_[i].nextAt = 0;
    }
  }

  void begin() {
    strip_.begin();
    strip_.setBrightness(brightness_);
    strip_.clear();
    strip_.show();
    Wire.begin();
    uint32_t now = millis();
    lastReadMs_ = now;
    nextModeMs_ = now + switchMs_;
    timeMode_ = true;
    readRtc();
    settleTargets();
    needsRedraw_ = true;
    render(now);
  }

  void update(uint32_t now) {
    // NTP-время приходит из штатного блока net.ntp. Первую запись делаем сразу,
    // затем раз в 30 минут; пока RTC не ответил — пробуем каждые 30 секунд.
    if (ntpSynced_ && epochValid_ && syncDue_(now)) {
      lastSyncAttemptMs_ = now;
      syncAttempted_ = true;
      if (writeRtcFromEpoch_(epoch_ + (uint32_t)utcOffsetSeconds_)) {
        rtcSynced_ = true;
        lastReadMs_ = now;
        readRtc();
      }
    }

    if ((uint32_t)(now - lastReadMs_) >= 100UL) {
      lastReadMs_ = now;
      readRtc();
    }

    if ((int32_t)(now - nextModeMs_) >= 0) {
      timeMode_ = !timeMode_;
      nextModeMs_ += switchMs_;
      if ((int32_t)(now - nextModeMs_) >= 0) nextModeMs_ = now + switchMs_;
      needsRedraw_ = true;
    }

    refreshTargets_(now);
    for (int i = 0; i < 3; i++) {
      Anim &a = anim_[i];
      if (a.active == 0 || (int32_t)(now - a.nextAt) < 0) continue;
      if (a.step <= 8) {
        needsRedraw_ = true;
        a.step++;
        a.nextAt = now + 12UL;
      } else {
        if (a.active == 1) shownOnes_[i] = a.newOnes;
        else shownTens_[i] = a.newTens;
        a.pending &= (uint8_t)(~a.active);
        if (a.pending != 0) {
          a.active = (a.pending & 1) ? 1 : 2;
          a.step = 0;
          a.nextAt = now;
        } else {
          a.active = 0;
        }
        needsRedraw_ = true;
      }
    }
    if (needsRedraw_) render(now);
  }

  // ── Входы из FBD-схемы ────────────────────────────────────────────────
  void setEpoch(int value) {
    if (value > 1600000000) { epoch_ = (uint32_t)value; epochValid_ = true; }
  }
  void setSynced(bool value) { ntpSynced_ = value; }
  // В FLProg яркость задаётся числом FastLED 0..255 (в исходнике 100).
  // Ноль от ещё не тронутого веб-ползунка не гасит часы; 1..100 — рабочая шкала HMI.
  void setBrightness(int value) {
    if (value <= 0) return;
    if (value > 255) value = 255;
    if (brightness_ != value) { brightness_ = value; strip_.setBrightness(brightness_); needsRedraw_ = true; }
  }

  // ── Выходы для веб-панели и HMI ───────────────────────────────────────
  int hour() const { return hour_; }
  int minute() const { return minute_; }
  int second() const { return second_; }
  int day() const { return day_; }
  int month() const { return month_; }
  int year() const { return year_; }
  const String &timeText() const { return timeText_; }
  const String &dateText() const { return dateText_; }
  String modeText() const { return timeMode_ ? String("ВРЕМЯ") : String("ДАТА"); }
  int brightnessLevel() const { return brightness_; }
  bool rtcValid() const { return rtcValid_; }
  bool synced() const { return rtcSynced_; }

 private:
  struct Anim {
    uint8_t pending, active, step;
    uint32_t nextAt;
    uint8_t oldOnes, oldTens, newOnes, newTens;
  };

  Adafruit_NeoPixel strip_;
  int width_, height_, brightness_;
  long utcOffsetSeconds_;
  uint32_t switchMs_;
  bool timeMode_ = true;
  bool needsRedraw_ = false;
  bool epochValid_ = false;
  bool ntpSynced_ = false;
  bool rtcSynced_ = false;
  bool rtcValid_ = false;
  uint32_t epoch_ = 0;
  uint32_t lastReadMs_ = 0;
  uint32_t lastSyncAttemptMs_ = 0;
  bool syncAttempted_ = false;
  uint32_t nextModeMs_ = 0;
  int hour_ = 0, minute_ = 0, second_ = 0, day_ = 0, month_ = 0, year_ = 0;
  String timeText_ = "00:00:00";
  String dateText_ = "00.00.0000";
  uint8_t lastValue_[3];
  uint8_t shownOnes_[3];
  uint8_t shownTens_[3];
  Anim anim_[3];

  static uint8_t bcdToDec_(uint8_t value) { return (uint8_t)((value >> 4) * 10 + (value & 0x0F)); }
  static uint8_t decToBcd_(int value) { return (uint8_t)(((value / 10) << 4) | (value % 10)); }

  // Та же раскладка, что у FastLED_NeoMatrix с флагами исходника: на базе Adafruit_NeoPixel.
  uint16_t pixelIndex_(int x, int y) const {
    return (uint16_t)((width_ - 1 - x) * height_ + (height_ - 1 - y));
  }
  void pixel_(int x, int y, uint8_t r, uint8_t g, uint8_t b) {
    if (x < 0 || y < 0 || x >= width_ || y >= height_) return;
    strip_.setPixelColor(pixelIndex_(x, y), r, g, b);
  }
  void drawDigit_(int digit, int x, int y, uint8_t r, uint8_t g, uint8_t b) {
    if (digit < 0 || digit > 9) return;
    for (int col = 0; col < 6; col++) {
      uint8_t data = kSiaClkDigits[digit][col];
      for (int row = 0; row < 8; row++) {
        if (data & (1 << (7 - row))) pixel_(x + col, y + row, r, g, b);
      }
    }
  }
  void dotBlock_(int x, int y, uint8_t r, uint8_t g, uint8_t b) {
    pixel_(x, y, r, g, b);
    pixel_(x + 1, y, r, g, b);
    pixel_(x, y + 1, r, g, b);
    pixel_(x + 1, y + 1, r, g, b);
  }

  bool readRtc() {
    Wire.beginTransmission(0x68);
    Wire.write((uint8_t)0x00);
    if (Wire.endTransmission() != 0) { rtcValid_ = false; return false; }
    if (Wire.requestFrom(0x68, 7) != 7) { rtcValid_ = false; return false; }
    uint8_t rawSecond = Wire.read();
    uint8_t rawMinute = Wire.read();
    uint8_t rawHour = Wire.read();
    (void)Wire.read();
    uint8_t rawDay = Wire.read();
    uint8_t rawMonth = Wire.read();
    uint8_t rawYear = Wire.read();
    if (rawSecond & 0x80) { rtcValid_ = false; return false; }
    int sec = bcdToDec_(rawSecond & 0x7F);
    int min = bcdToDec_(rawMinute & 0x7F);
    int hr;
    if (rawHour & 0x40) {
      bool pm = (rawHour & 0x20) != 0;
      int h12 = bcdToDec_(rawHour & 0x1F);
      if (h12 > 12) { rtcValid_ = false; return false; }
      hr = (h12 % 12) + (pm ? 12 : 0);
    } else {
      hr = bcdToDec_(rawHour & 0x3F);
    }
    int d = bcdToDec_(rawDay & 0x3F);
    int m = bcdToDec_(rawMonth & 0x1F);
    int y = 2000 + bcdToDec_(rawYear);
    if (hr > 23 || min > 59 || sec > 59 || d < 1 || d > 31 || m < 1 || m > 12) {
      rtcValid_ = false;
      return false;
    }
    hour_ = hr; minute_ = min; second_ = sec; day_ = d; month_ = m; year_ = y;
    char buffer[24];
    snprintf(buffer, sizeof(buffer), "%02d:%02d:%02d", hour_, minute_, second_);
    timeText_ = String(buffer);
    snprintf(buffer, sizeof(buffer), "%02d.%02d.%04d", day_, month_, year_);
    dateText_ = String(buffer);
    rtcValid_ = true;
    return true;
  }

  bool writeRtcFromEpoch_(uint32_t localEpoch) {
    time_t stamp = (time_t)localEpoch;
    struct tm parts;
    if (gmtime_r(&stamp, &parts) == nullptr) return false;
    int yr = parts.tm_year + 1900;
    if (yr < 2024 || yr > 2030) return false;
    Wire.beginTransmission(0x68);
    Wire.write((uint8_t)0x00);
    Wire.write(decToBcd_(parts.tm_sec));
    Wire.write(decToBcd_(parts.tm_min));
    Wire.write(decToBcd_(parts.tm_hour));
    Wire.write((uint8_t)(parts.tm_wday + 1));
    Wire.write(decToBcd_(parts.tm_mday));
    Wire.write(decToBcd_(parts.tm_mon + 1));
    Wire.write(decToBcd_(yr - 2000));
    return Wire.endTransmission() == 0;
  }

  bool syncDue_(uint32_t now) const {
    if (!syncAttempted_) return true;
    uint32_t period = rtcSynced_ ? 1800000UL : 30000UL;
    return (uint32_t)(now - lastSyncAttemptMs_) >= period;
  }

  void settleTargets() {
    int values[3];
    if (timeMode_) { values[0] = hour_; values[1] = minute_; values[2] = second_; }
    else { values[0] = day_; values[1] = month_; values[2] = year_ % 100; }
    for (int i = 0; i < 3; i++) {
      int v = values[i] < 0 ? 0 : (values[i] > 99 ? 99 : values[i]);
      lastValue_[i] = (uint8_t)v;
      shownTens_[i] = (uint8_t)(v / 10);
      shownOnes_[i] = (uint8_t)(v % 10);
      anim_[i].pending = 0;
      anim_[i].active = 0;
    }
  }

  void refreshTargets_(uint32_t now) {
    int values[3];
    if (timeMode_) { values[0] = hour_; values[1] = minute_; values[2] = second_; }
    else { values[0] = day_; values[1] = month_; values[2] = year_ % 100; }
    for (int i = 0; i < 3; i++) {
      int v = values[i] < 0 ? 0 : (values[i] > 99 ? 99 : values[i]);
      if ((uint8_t)v == lastValue_[i]) continue;
      uint8_t oldValue = lastValue_[i];
      if (anim_[i].active != 0) {
        shownTens_[i] = (uint8_t)(oldValue / 10);
        shownOnes_[i] = (uint8_t)(oldValue % 10);
        anim_[i].pending = 0;
        anim_[i].active = 0;
      }
      Anim &a = anim_[i];
      a.oldOnes = (uint8_t)(oldValue % 10);
      a.oldTens = (uint8_t)((oldValue / 10) % 10);
      a.newOnes = (uint8_t)(v % 10);
      a.newTens = (uint8_t)(v / 10);
      uint8_t bits = 0;
      if (a.oldOnes != a.newOnes) bits |= 1;
      if (a.oldTens != a.newTens) bits |= 2;
      lastValue_[i] = (uint8_t)v;
      if (bits != 0) {
        a.pending = bits;
        a.active = (bits & 1) ? 1 : 2;
        a.step = 0;
        a.nextAt = now;
      } else {
        shownTens_[i] = a.newTens;
        shownOnes_[i] = a.newOnes;
      }
      needsRedraw_ = true;
    }
  }

  void drawPair_(int i, uint8_t r, uint8_t g, uint8_t b) {
    int x = 1 + i * 17;
    const Anim &a = anim_[i];
    if (a.active == 1) {
      drawDigit_(shownTens_[i], x, 0, r, g, b);
      drawDigit_(a.oldOnes, x + 7, -(int)a.step, r, g, b);
      drawDigit_(a.newOnes, x + 7, 8 - (int)a.step, r, g, b);
    } else if (a.active == 2) {
      drawDigit_(a.oldTens, x, -(int)a.step, r, g, b);
      drawDigit_(a.newTens, x, 8 - (int)a.step, r, g, b);
      drawDigit_(shownOnes_[i], x + 7, 0, r, g, b);
    } else {
      drawDigit_(shownTens_[i], x, 0, r, g, b);
      drawDigit_(shownOnes_[i], x + 7, 0, r, g, b);
    }
  }

  void render(uint32_t) {
    strip_.clear();
    if (timeMode_) {
      // Время: HH:MM:SS, салатовый; две пары оранжевых точек как в исходнике.
      for (int i = 0; i < 3; i++) drawPair_(i, 160, 255, 0);
      dotBlock_(15, 1, 255, 100, 0); dotBlock_(15, 5, 255, 100, 0);
      dotBlock_(32, 1, 255, 100, 0); dotBlock_(32, 5, 255, 100, 0);
    } else {
      // Дата: ДД:ММ:ГГ, бирюзовый; нижние бирюзово-розовые точки.
      for (int i = 0; i < 3; i++) drawPair_(i, 160, 255, 255);
      dotBlock_(15, 0, 255, 100, 233); dotBlock_(32, 0, 255, 100, 233);
    }
    strip_.show();
    needsRedraw_ = false;
  }
};
