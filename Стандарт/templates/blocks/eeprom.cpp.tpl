/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <EEPROM.h>
class EepromStorage {
 public:
  EepromStorage(int address, uint32_t size) : address_(address), size_(size < 16 ? 16 : size) {}
  void begin() {
    EEPROM.begin(static_cast<size_t>(size_));
    int stored = 0;
    EEPROM.get(address_, stored);
    if (stored == 0xFFFFFFFF || stored == -1) { stored = 0; }
    stored_ = stored;
    valid_ = true;
  }
  void setWrite(bool value) { write_ = value; }
  void setValue(int value) { value_ = value; }
  void update(uint32_t) {
    if (write_ && !prevWrite_) {
      int stored = 0;
      EEPROM.get(address_, stored);
      if (stored != value_) {
        EEPROM.put(address_, value_);
        valid_ = EEPROM.commit();
      }
      stored_ = value_;
    }
    prevWrite_ = write_;
  }
  int stored() const { return stored_; }
  bool valid() const { return valid_; }
 private:
  int address_;
  uint32_t size_;
  bool write_ = false, prevWrite_ = false;
  int value_ = 0, stored_ = 0;
  bool valid_ = false;
};
