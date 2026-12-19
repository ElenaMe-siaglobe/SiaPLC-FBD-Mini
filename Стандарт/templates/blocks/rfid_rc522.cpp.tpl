/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <SPI.h>
#include <MFRC522.h>
class RfidRc522 {
 public:
  RfidRc522(uint8_t csPin, uint8_t rstPin, uint32_t pollMs)
      : reader_(csPin, rstPin), pollMs_(pollMs == 0 ? 100 : pollMs) {}
  void begin() {
    SPI.begin();
    reader_.PCD_Init();
    lastMs_ = g_hal->millis();
  }
  void update(uint32_t now) {
    if ((uint32_t)(now - lastMs_) < pollMs_) { return; }
    lastMs_ = now;
    uint32_t uid = 0;
    bool found = false;
    if (reader_.PICC_IsNewCardPresent() && reader_.PICC_ReadCardSerial()) {
      found = true;
      uint8_t count = reader_.uid.size < 4 ? reader_.uid.size : 4;
      for (uint8_t index = 0; index < count; ++index) {
        uid = (uid << 8) | reader_.uid.uidByte[index];
      }
      reader_.PICC_HaltA();
      reader_.PCD_StopCrypto1();
    }
    present_ = found;
    if (found) { uid_ = static_cast<int>(uid); }
  }
  int uid() const { return uid_; }
  bool present() const { return present_; }
 private:
  MFRC522 reader_;
  uint32_t pollMs_;
  uint32_t lastMs_ = 0;
  int uid_ = 0;
  bool present_ = false;
};
