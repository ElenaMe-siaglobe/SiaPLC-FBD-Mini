/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include "driver/twai.h"
class CanTwai {
 public:
  CanTwai(uint8_t txPin, uint8_t rxPin, uint16_t baudKbps)
      : txPin_(txPin), rxPin_(rxPin), baudKbps_(baudKbps) {}
  void begin() {
    twai_general_config_t general = TWAI_GENERAL_CONFIG_DEFAULT(
        static_cast<gpio_num_t>(txPin_), static_cast<gpio_num_t>(rxPin_), TWAI_MODE_NORMAL);
    twai_timing_config_t timing = TWAI_TIMING_CONFIG_500KBITS();
    if (baudKbps_ <= 125) { timing = TWAI_TIMING_CONFIG_125KBITS(); }
    else if (baudKbps_ <= 250) { timing = TWAI_TIMING_CONFIG_250KBITS(); }
    else if (baudKbps_ <= 500) { timing = TWAI_TIMING_CONFIG_500KBITS(); }
    else { timing = TWAI_TIMING_CONFIG_1MBITS(); }
    twai_filter_config_t filter = TWAI_FILTER_CONFIG_ACCEPT_ALL();
    valid_ = twai_driver_install(&general, &timing, &filter) == ESP_OK;
    if (valid_) { valid_ = twai_start() == ESP_OK; }
  }
  void setSend(bool value) { send_ = value; }
  void setId(int value) { id_ = value; }
  void setD0(int value) { data_[0] = static_cast<uint8_t>(value); }
  void setD1(int value) { data_[1] = static_cast<uint8_t>(value); }
  void setD2(int value) { data_[2] = static_cast<uint8_t>(value); }
  void setD3(int value) { data_[3] = static_cast<uint8_t>(value); }
  void update(uint32_t) {
    if (!valid_) { return; }
    if (send_ && !prevSend_) {
      twai_message_t message = {};
      message.identifier = static_cast<uint32_t>(id_);
      message.data_length_code = 4;
      for (int index = 0; index < 4; ++index) { message.data[index] = data_[index]; }
      twai_transmit(&message, 0);
    }
    prevSend_ = send_;
    twai_message_t incoming = {};
    received_ = twai_receive(&incoming, 0) == ESP_OK;
    if (received_) {
      rxId_ = static_cast<int>(incoming.identifier);
      for (int index = 0; index < 4; ++index) {
        rx_[index] = index < incoming.data_length_code ? incoming.data[index] : 0;
      }
    }
  }
  int rxId() const { return rxId_; }
  int rx0() const { return rx_[0]; }
  int rx1() const { return rx_[1]; }
  int rx2() const { return rx_[2]; }
  int rx3() const { return rx_[3]; }
  bool received() const { return received_; }
  bool valid() const { return valid_; }
 private:
  uint8_t txPin_, rxPin_;
  uint16_t baudKbps_;
  bool send_ = false, prevSend_ = false;
  int id_ = 0;
  uint8_t data_[4] = {0, 0, 0, 0};
  int rx_[4] = {0, 0, 0, 0};
  int rxId_ = 0;
  bool received_ = false;
  bool valid_ = false;
};
