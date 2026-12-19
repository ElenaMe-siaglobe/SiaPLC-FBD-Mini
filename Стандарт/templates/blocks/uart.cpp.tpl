/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class UartBlock {
 public:
  UartBlock(uint8_t port, uint32_t baud, uint8_t rxPin, uint8_t txPin)
      : port_(port), baud_(baud), rxPin_(rxPin), txPin_(txPin) {}
  void begin() { g_hal->uartBegin(port_, rxPin_, txPin_, baud_); }
  void setSend(bool value) { send_ = value; }
  void setValue(int value) { value_ = value; }
  void update(uint32_t) {
    if (send_ && !prevSend_) {
      char buffer[16];
      int length = snprintf(buffer, sizeof(buffer), "%d\n", value_);
      for (int index = 0; index < length; ++index) {
        g_hal->uartWrite(port_, static_cast<uint8_t>(buffer[index]));
      }
    }
    prevSend_ = send_;

    hasData_ = false;
    while (g_hal->uartAvailable(port_) > 0) {
      int byte = g_hal->uartRead(port_);
      if (byte < 0) { break; }
      if (byte == '\n' || byte == '\r') {
        if (rxLength_ > 0) {
          rxBuffer_[rxLength_] = '\0';
          received_ = atoi(rxBuffer_);
          hasData_ = true;
          rxLength_ = 0;
        }
      } else if (rxLength_ < sizeof(rxBuffer_) - 1) {
        rxBuffer_[rxLength_++] = static_cast<char>(byte);
      }
    }
  }
  int received() const { return received_; }
  bool hasData() const { return hasData_; }
 private:
  uint8_t port_;
  uint32_t baud_;
  uint8_t rxPin_, txPin_;
  bool send_ = false;
  bool prevSend_ = false;
  int value_ = 0;
  int received_ = 0;
  bool hasData_ = false;
  char rxBuffer_[32] = {0};
  uint8_t rxLength_ = 0;
};
