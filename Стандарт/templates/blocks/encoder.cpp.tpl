/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class EncoderInput {
 public:
  EncoderInput(uint8_t pinA, uint8_t pinB, int8_t buttonPin, bool invert, uint32_t debounceMs)
      : pinA_(pinA), pinB_(pinB), buttonPin_(buttonPin), invert_(invert),
        debounceMs_(debounceMs == 0 ? 30 : debounceMs) {}
  void begin() {
    g_hal->pinModeInput(pinA_, true);
    g_hal->pinModeInput(pinB_, true);
    if (buttonPin_ >= 0) { g_hal->pinModeInput(buttonPin_, true); }
    lastA_ = g_hal->digitalRead(pinA_);
    lastB_ = g_hal->digitalRead(pinB_);
    lastButtonMs_ = g_hal->millis();
    buttonRaw_ = buttonPin_ >= 0 ? g_hal->digitalRead(buttonPin_) == 0 : false;
    button_ = buttonRaw_;
  }
  void update(uint32_t now) {
    int a = g_hal->digitalRead(pinA_);
    int b = g_hal->digitalRead(pinB_);
    delta_ = 0;
    if (a != lastA_ || b != lastB_) {
      static const int8_t table[4][4] = {
        {0, -1, 1, 0},
        {1, 0, 0, -1},
        {-1, 0, 0, 1},
        {0, 1, -1, 0}
      };
      int previous = (lastA_ << 1) | lastB_;
      int current = (a << 1) | b;
      int direction = table[previous & 0x03][current & 0x03];
      if (invert_) { direction = -direction; }
      position_ += direction;
      delta_ = direction;
      lastA_ = a;
      lastB_ = b;
    }
    if (buttonPin_ >= 0) {
      bool pressed = g_hal->digitalRead(buttonPin_) == 0;
      if (pressed != buttonRaw_) { buttonRaw_ = pressed; lastButtonMs_ = now; }
      if ((uint32_t)(now - lastButtonMs_) >= debounceMs_ && buttonRaw_ != button_) {
        button_ = buttonRaw_;
      }
    }
  }
  int position() const { return position_; }
  int delta() const { return delta_; }
  bool button() const { return button_; }
 private:
  uint8_t pinA_, pinB_;
  int8_t buttonPin_;
  bool invert_;
  uint32_t debounceMs_;
  int lastA_ = 0, lastB_ = 0;
  int position_ = 0;
  int delta_ = 0;
  bool buttonRaw_ = false;
  bool button_ = false;
  uint32_t lastButtonMs_ = 0;
};
