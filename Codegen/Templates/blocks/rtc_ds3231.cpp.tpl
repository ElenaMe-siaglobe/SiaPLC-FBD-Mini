/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class RtcDs3231 {
 public:
  RtcDs3231(uint8_t address, uint32_t pollMs) : address_(address), pollMs_(pollMs == 0 ? 1000 : pollMs) {}
  void begin() { g_hal->i2cBegin(); lastMs_ = g_hal->millis(); readTime(); }
  void update(uint32_t now) {
    if ((uint32_t)(now - lastMs_) < pollMs_) { return; }
    lastMs_ = now;
    readTime();
  }
  int year() const { return year_; }
  int month() const { return month_; }
  int day() const { return day_; }
  int hour() const { return hour_; }
  int minute() const { return minute_; }
  int second() const { return second_; }
  int epoch() const { return static_cast<int>(epoch_); }
  bool valid() const { return valid_; }
 private:
  static uint8_t bcd(uint8_t value) { return static_cast<uint8_t>((value >> 4) * 10 + (value & 0x0F)); }
  static uint32_t daysFromCivil(int y, int m, int d) {
    y -= m <= 2;
    const int era = (y >= 0 ? y : y - 399) / 400;
    const unsigned yoe = static_cast<unsigned>(y - era * 400);
    const unsigned doy = static_cast<unsigned>((153 * (m + (m > 2 ? -3 : 9)) + 2) / 5 + d - 1);
    const unsigned doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
    return static_cast<uint32_t>(static_cast<int64_t>(era) * 146097 + static_cast<int64_t>(doe) - 719468);
  }
  void readTime() {
    Wire.beginTransmission(address_);
    Wire.write(static_cast<uint8_t>(0x00));
    if (Wire.endTransmission() != 0) { valid_ = false; return; }
    if (Wire.requestFrom(static_cast<int>(address_), 7) != 7) { valid_ = false; return; }
    uint8_t second = Wire.read();
    uint8_t minute = Wire.read();
    uint8_t hour = Wire.read();
    (void)Wire.read();
    uint8_t day = Wire.read();
    uint8_t month = Wire.read();
    uint8_t year = Wire.read();
    if (second & 0x80) { valid_ = false; return; }
    second_ = bcd(second & 0x7F);
    minute_ = bcd(minute & 0x7F);
    if (hour & 0x40) {
      bool pm = (hour & 0x20) != 0;
      int h12 = bcd(hour & 0x1F);
      if (h12 > 12) { valid_ = false; return; }
      hour_ = (h12 % 12) + (pm ? 12 : 0);
    } else {
      hour_ = bcd(hour & 0x3F);
    }
    day_ = bcd(day & 0x3F);
    month_ = bcd(month & 0x1F);
    year_ = 2000 + bcd(year);
    epoch_ = daysFromCivil(year_, month_, day_) * 86400UL +
             static_cast<uint32_t>(hour_) * 3600UL +
             static_cast<uint32_t>(minute_) * 60UL + static_cast<uint32_t>(second_);
    valid_ = true;
  }
  uint8_t address_;
  uint32_t pollMs_;
  uint32_t lastMs_ = 0;
  int year_ = 2000; int month_ = 1; int day_ = 1;
  int hour_ = 0; int minute_ = 0; int second_ = 0;
  uint32_t epoch_ = 0;
  bool valid_ = false;
};
