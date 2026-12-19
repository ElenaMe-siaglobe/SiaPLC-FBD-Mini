/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Relay {
 public:
  Relay(int pin, bool activeLow) : pin_(pin), activeLow_(activeLow), on_(false) {}

  void begin() {
    pinMode(pin_, OUTPUT);
    set(false);
  }

  void update(uint32_t) {}
  void set(bool value) {
    on_ = value;
    digitalWrite(pin_, activeLow_ ? (value ? LOW : HIGH) : (value ? HIGH : LOW));
  }
  void toggle() { set(!on_); }
  bool isOn() const { return on_; }

 private:
  int pin_;
  bool activeLow_;
  bool on_;
};
