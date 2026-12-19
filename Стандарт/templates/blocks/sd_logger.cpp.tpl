/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <SPI.h>
#include <SD.h>
class SdLogger {
 public:
  SdLogger(uint8_t csPin, const char* filename) : csPin_(csPin), filename_(filename) {}
  void begin() {
    pinMode(csPin_, OUTPUT);
    digitalWrite(csPin_, HIGH);
    valid_ = SD.begin(csPin_);
    if (valid_ && !SD.exists(filename_)) {
      File file = SD.open(filename_, FILE_WRITE);
      if (file) { file.println("ms;value"); file.close(); }
    }
  }
  void setLog(bool value) { log_ = value; }
  void setValue(float value) { value_ = value; }
  void update(uint32_t now) {
    if (!valid_ || !log_ || prevLog_) { prevLog_ = log_; return; }
    prevLog_ = true;
    File file = SD.open(filename_, FILE_APPEND);
    if (!file) { valid_ = false; return; }
    file.print(now);
    file.print(';');
    file.println(value_, 3);
    file.close();
    count_++;
  }
  int count() const { return count_; }
  bool valid() const { return valid_; }
 private:
  uint8_t csPin_;
  const char* filename_;
  bool log_ = false, prevLog_ = false;
  float value_ = 0;
  int count_ = 0;
  bool valid_ = false;
};
