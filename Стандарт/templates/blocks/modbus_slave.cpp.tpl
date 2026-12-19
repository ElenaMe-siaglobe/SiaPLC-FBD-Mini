/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ModbusSlaveBlock {
 public:
  ModbusSlaveBlock(uint8_t port, uint32_t baud, uint8_t rxPin, uint8_t txPin, uint8_t slaveId)
      : port_(port), baud_(baud), rxPin_(rxPin), txPin_(txPin), slaveId_(slaveId == 0 ? 1 : slaveId) {}
  void begin() { g_hal->uartBegin(port_, rxPin_, txPin_, baud_); length_ = 0; }
  void setIn0(float value) { inputs_[0] = value; }
  void setIn1(float value) { inputs_[1] = value; }
  void setIn2(float value) { inputs_[2] = value; }
  void setIn3(float value) { inputs_[3] = value; }
  void setCoil0(bool value) { coilStates_[0] = value; }
  void setCoil1(bool value) { coilStates_[1] = value; }
  void update(uint32_t now) {
    while (g_hal->uartAvailable(port_) > 0 && length_ < sizeof(frame_)) {
      int byte = g_hal->uartRead(port_);
      if (byte < 0) { break; }
      frame_[length_++] = static_cast<uint8_t>(byte);
      lastByteMs_ = now;
    }
    if (length_ == 0) { return; }
    if ((uint32_t)(now - lastByteMs_) < 5) { return; }
    if (length_ >= 8) { processFrame(); } else { errors_++; }
    length_ = 0;
  }
  int out0() const { return holding_[0]; }
  int out1() const { return holding_[1]; }
  int out2() const { return holding_[2]; }
  int out3() const { return holding_[3]; }
  bool coilOut0() const { return outputCoils_[0]; }
  bool coilOut1() const { return outputCoils_[1]; }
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
  void sendByte(uint8_t value) { g_hal->uartWrite(port_, value); }
  void sendFrame(uint8_t* data, uint8_t length) {
    uint16_t crc = crc16(data, length);
    data[length] = static_cast<uint8_t>(crc & 0xFF);
    data[length + 1] = static_cast<uint8_t>(crc >> 8);
    for (uint8_t index = 0; index < length + 2; ++index) { sendByte(data[index]); }
  }
  int16_t scaled(float value) const {
    float scaledValue = value * 10.0f;
    if (scaledValue > 32767) { scaledValue = 32767; }
    if (scaledValue < -32768) { scaledValue = -32768; }
    return static_cast<int16_t>(scaledValue);
  }
  void processFrame() {
    uint8_t id = frame_[0];
    if (id != slaveId_ && id != 0) { return; }
    uint16_t receivedCrc = static_cast<uint16_t>(frame_[length_ - 2]) | (static_cast<uint16_t>(frame_[length_ - 1]) << 8);
    if (crc16(frame_, static_cast<uint8_t>(length_ - 2)) != receivedCrc) { errors_++; return; }
    if (id == 0) { return; }

    uint8_t function = frame_[1];
    uint8_t response[64];
    response[0] = slaveId_;
    response[1] = function;
    if (function == 0x03 || function == 0x04) {
      uint16_t start = (static_cast<uint16_t>(frame_[2]) << 8) | frame_[3];
      uint16_t count = (static_cast<uint16_t>(frame_[4]) << 8) | frame_[5];
      if (count < 1 || count > 4 || start + count > 4) { sendException(function, 0x02); return; }
      response[2] = static_cast<uint8_t>(count * 2);
      for (uint16_t index = 0; index < count; ++index) {
        int16_t value = function == 0x03 ? holding_[start + index] : scaled(inputs_[start + index]);
        response[3 + index * 2] = static_cast<uint8_t>(value >> 8);
        response[4 + index * 2] = static_cast<uint8_t>(value & 0xFF);
      }
      sendFrame(response, static_cast<uint8_t>(3 + count * 2));
      requests_++;
      return;
    }
    if (function == 0x01) {
      uint16_t start = (static_cast<uint16_t>(frame_[2]) << 8) | frame_[3];
      uint16_t count = (static_cast<uint16_t>(frame_[4]) << 8) | frame_[5];
      if (count < 1 || count > 2 || start + count > 2) { sendException(function, 0x02); return; }
      response[2] = 1;
      uint8_t bits = 0;
      for (uint16_t index = 0; index < count; ++index) { if (coilStates_[start + index]) { bits |= static_cast<uint8_t>(1U << index); } }
      response[3] = bits;
      sendFrame(response, 4);
      requests_++;
      return;
    }
    if (function == 0x06) {
      uint16_t address = (static_cast<uint16_t>(frame_[2]) << 8) | frame_[3];
      int16_t value = static_cast<int16_t>((static_cast<uint16_t>(frame_[4]) << 8) | frame_[5]);
      if (address > 3) { sendException(function, 0x02); return; }
      holding_[address] = value;
      for (uint8_t index = 0; index < 6; ++index) { response[index] = frame_[index]; }
      sendFrame(response, 6);
      requests_++;
      return;
    }
    if (function == 0x05) {
      uint16_t address = (static_cast<uint16_t>(frame_[2]) << 8) | frame_[3];
      if (address > 1) { sendException(function, 0x02); return; }
      outputCoils_[address] = (frame_[4] == 0xFF);
      for (uint8_t index = 0; index < 6; ++index) { response[index] = frame_[index]; }
      sendFrame(response, 6);
      requests_++;
      return;
    }
    if (function == 0x10) {
      uint16_t start = (static_cast<uint16_t>(frame_[2]) << 8) | frame_[3];
      uint16_t count = (static_cast<uint16_t>(frame_[4]) << 8) | frame_[5];
      uint8_t bytes = frame_[6];
      if (count < 1 || count > 4 || start + count > 4 || bytes != count * 2) { sendException(function, 0x02); return; }
      for (uint16_t index = 0; index < count; ++index) {
        uint8_t high = frame_[7 + index * 2];
        uint8_t low = frame_[8 + index * 2];
        holding_[start + index] = static_cast<int16_t>((static_cast<uint16_t>(high) << 8) | low);
      }
      for (uint8_t index = 0; index < 6; ++index) { response[index] = frame_[index]; }
      sendFrame(response, 6);
      requests_++;
      return;
    }
    sendException(function, 0x01);
  }
  void sendException(uint8_t function, uint8_t code) {
    uint8_t response[5] = {slaveId_, static_cast<uint8_t>(function | 0x80), code, 0, 0};
    sendFrame(response, 3);
    errors_++;
  }
  uint8_t port_;
  uint32_t baud_;
  uint8_t rxPin_, txPin_, slaveId_;
  uint8_t frame_[64];
  uint8_t length_ = 0;
  uint32_t lastByteMs_ = 0;
  int16_t holding_[4] = {0, 0, 0, 0};
  float inputs_[4] = {0, 0, 0, 0};
  bool coilStates_[2] = {false, false};
  bool outputCoils_[2] = {false, false};
  int requests_ = 0;
  int errors_ = 0;
};
