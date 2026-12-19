/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ModbusMasterBlock {
 public:
  ModbusMasterBlock(uint8_t port, uint32_t baud, uint8_t rxPin, uint8_t txPin, uint8_t slaveId, uint32_t pollMs)
      : port_(port), baud_(baud), rxPin_(rxPin), txPin_(txPin), slaveId_(slaveId == 0 ? 1 : slaveId),
        pollMs_(pollMs == 0 ? 1000 : pollMs) {}
  void begin() { g_hal->uartBegin(port_, rxPin_, txPin_, baud_); lastPollMs_ = g_hal->millis(); }
  void setWrite(bool value) { write_ = value; }
  void setWriteValue(int value) { writeValue_ = value; }
  void update(uint32_t now) {
    while (g_hal->uartAvailable(port_) > 0 && length_ < sizeof(frame_)) {
      int byte = g_hal->uartRead(port_);
      if (byte < 0) { break; }
      frame_[length_++] = static_cast<uint8_t>(byte);
      lastByteMs_ = now;
    }
    if (length_ > 0 && (uint32_t)(now - lastByteMs_) >= 20) {
      parseResponse();
      length_ = 0;
    }
    if (write_ && !prevWrite_) {
      writeRequest();
    }
    prevWrite_ = write_;
    if ((uint32_t)(now - lastPollMs_) < pollMs_) { return; }
    lastPollMs_ = now;
    readRequest();
  }
  float in0() const { return inputs_[0]; }
  float in1() const { return inputs_[1]; }
  float in2() const { return inputs_[2]; }
  float in3() const { return inputs_[3]; }
  bool valid() const { return valid_; }
  int requests() const { return requests_; }
  int errors() const { return errors_; }
 private:
  static uint16_t crc16(const uint8_t* data, uint8_t length) {
    uint16_t crc = 0xFFFF;
    for (uint8_t index = 0; index < length; ++index) {
      crc ^= data[index];
      for (uint8_t bit = 0; bit < 8; ++bit) {
        crc = (crc & 0x01) ? static_cast<uint16_t>((crc >> 1) ^ 0xA001) : static_cast<uint16_t>(crc >> 1);
      }
    }
    return crc;
  }
  void sendFrame(uint8_t* data, uint8_t length) {
    uint16_t crc = crc16(data, length);
    data[length] = static_cast<uint8_t>(crc & 0xFF);
    data[length + 1] = static_cast<uint8_t>(crc >> 8);
    for (uint8_t index = 0; index < length + 2; ++index) { g_hal->uartWrite(port_, data[index]); }
  }
  void readRequest() {
    uint8_t request[10] = {slaveId_, 0x04, 0x00, 0x00, 0x00, 0x04, 0, 0, 0, 0};
    sendFrame(request, 6);
  }
  void writeRequest() {
    uint8_t request[10] = {slaveId_, 0x06, 0x00, 0x00, 0, 0, 0, 0, 0, 0};
    request[4] = static_cast<uint8_t>((writeValue_ >> 8) & 0xFF);
    request[5] = static_cast<uint8_t>(writeValue_ & 0xFF);
    sendFrame(request, 6);
  }
  void parseResponse() {
    if (length_ < 8) { errors_++; return; }
    uint16_t receivedCrc = static_cast<uint16_t>(frame_[length_ - 2]) |
                           (static_cast<uint16_t>(frame_[length_ - 1]) << 8);
    if (crc16(frame_, static_cast<uint8_t>(length_ - 2)) != receivedCrc) { errors_++; return; }
    if (frame_[0] != slaveId_) { return; }
    uint8_t function = frame_[1];
    if (function == 0x04 && length_ >= 13 && frame_[2] == 8) {
      for (int index = 0; index < 4; ++index) {
        int16_t raw = static_cast<int16_t>((static_cast<uint16_t>(frame_[3 + index * 2]) << 8) | frame_[4 + index * 2]);
        inputs_[index] = static_cast<float>(raw) / 10.0f;
      }
      valid_ = true;
      requests_++;
      return;
    }
    if (function == 0x06) { valid_ = true; requests_++; return; }
    errors_++;
  }
  uint8_t port_;
  uint32_t baud_;
  uint8_t rxPin_, txPin_, slaveId_;
  uint32_t pollMs_;
  uint32_t lastPollMs_ = 0;
  uint32_t lastByteMs_ = 0;
  uint8_t frame_[64];
  uint8_t length_ = 0;
  bool write_ = false, prevWrite_ = false;
  int writeValue_ = 0;
  float inputs_[4] = {0, 0, 0, 0};
  bool valid_ = false;
  int requests_ = 0;
  int errors_ = 0;
};
