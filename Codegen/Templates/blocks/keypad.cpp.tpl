/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class MatrixKeypad {
 public:
  MatrixKeypad(uint8_t row1, uint8_t row2, uint8_t row3, uint8_t row4,
               uint8_t col1, uint8_t col2, uint8_t col3, uint8_t col4, uint32_t scanMs)
      : scanMs_(scanMs == 0 ? 10 : scanMs) {
    rows_[0] = row1; rows_[1] = row2; rows_[2] = row3; rows_[3] = row4;
    cols_[0] = col1; cols_[1] = col2; cols_[2] = col3; cols_[3] = col4;
  }
  void begin() {
    for (int index = 0; index < 4; ++index) {
      g_hal->pinModeOutput(rows_[index]);
      g_hal->digitalWrite(rows_[index], true);
      g_hal->pinModeInput(cols_[index], true);
    }
    lastMs_ = g_hal->millis();
  }
  void update(uint32_t now) {
    if ((uint32_t)(now - lastMs_) < scanMs_) { return; }
    lastMs_ = now;
    int found = -1;
    for (int row = 0; row < 4 && found < 0; ++row) {
      g_hal->digitalWrite(rows_[row], false);
      for (int col = 0; col < 4; ++col) {
        if (g_hal->digitalRead(cols_[col]) == 0) { found = row * 4 + col; break; }
      }
      g_hal->digitalWrite(rows_[row], true);
    }
    key_ = found;
    pressed_ = found >= 0;
  }
  int key() const { return key_; }
  bool pressed() const { return pressed_; }
 private:
  uint8_t rows_[4];
  uint8_t cols_[4];
  uint32_t scanMs_;
  uint32_t lastMs_ = 0;
  int key_ = -1;
  bool pressed_ = false;
};
