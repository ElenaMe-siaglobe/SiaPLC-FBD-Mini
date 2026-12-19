/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include "driver/twai.h"
#ifndef FBD_CAN_TWAI_BUS_H
#define FBD_CAN_TWAI_BUS_H
#include <string.h>
// Один встроенный контроллер TWAI (ESP32-S3): драйвер ставится ровно один раз на
// всю прошивку, даже если в схеме несколько CAN-блоков (старый io.can, io.can_tx,
// io.can_rx, типизированные io.can_tx_data / io.can_rx_data). Первый begin задаёт
// пины и скорость; остальные блоки работают через тот же драйвер. Принятые кадры
// лежат в общем кольце (16 кадров), у каждого RX-блока свой курсор чтения.
struct FbdCanFrame {
  uint32_t id;
  bool extended;
  uint8_t length;
  uint8_t data[8];
};

class FbdCanBus {
 public:
  static const int kRingSize = 16;
  static FbdCanBus& instance() { static FbdCanBus bus; return bus; }
  bool attach(uint8_t txPin, uint8_t rxPin, uint16_t baudKbps) {
    if (state_ == 1) return true;
    if (state_ == 2) return false;
    state_ = 2;
    twai_general_config_t general = TWAI_GENERAL_CONFIG_DEFAULT(
        static_cast<gpio_num_t>(txPin), static_cast<gpio_num_t>(rxPin), TWAI_MODE_NORMAL);
    general.tx_queue_len = 8;
    general.rx_queue_len = 16;
    twai_timing_config_t timing = TWAI_TIMING_CONFIG_500KBITS();
    if (baudKbps <= 100) timing = TWAI_TIMING_CONFIG_100KBITS();
    else if (baudKbps <= 125) timing = TWAI_TIMING_CONFIG_125KBITS();
    else if (baudKbps <= 250) timing = TWAI_TIMING_CONFIG_250KBITS();
    else if (baudKbps <= 500) timing = TWAI_TIMING_CONFIG_500KBITS();
    else if (baudKbps <= 800) timing = TWAI_TIMING_CONFIG_800KBITS();
    else timing = TWAI_TIMING_CONFIG_1MBITS();
    twai_filter_config_t filter = TWAI_FILTER_CONFIG_ACCEPT_ALL();
    esp_err_t err = twai_driver_install(&general, &timing, &filter);
    if (err == ESP_ERR_INVALID_STATE) {
      // Драйвер уже установлен (например, другим кодом): только запускаем.
      err = twai_start();
      if (err == ESP_ERR_INVALID_STATE) err = ESP_OK;
    } else if (err == ESP_OK) {
      err = twai_start();
    }
    if (err != ESP_OK) return false;
    state_ = 1;
    head_ = 0;
    lastHealth_ = 0;
    return true;
  }
  bool ready() const { return state_ == 1; }
  bool transmit(uint32_t id, bool extended, uint8_t length, const uint8_t* data) {
    if (state_ != 1) return false;
    twai_message_t message = {};
    message.identifier = extended ? (id & 0x1FFFFFFFu) : (id & 0x7FFu);
    message.extd = extended ? 1 : 0;
    message.data_length_code = length > 8 ? 8 : length;
    for (uint8_t i = 0; i < message.data_length_code; ++i) message.data[i] = data[i];
    return twai_transmit(&message, 0) == ESP_OK;
  }
  void poll() {
    if (state_ != 1) return;
    uint32_t now = millis();
    if (now - lastHealth_ >= 1000) {
      lastHealth_ = now;
      twai_status_info_t status = {};
      if (twai_get_status_info(&status) == ESP_OK) {
        if (status.state == TWAI_STATE_BUS_OFF) twai_initiate_recovery();
        else if (status.state == TWAI_STATE_STOPPED) twai_start();
      }
    }
    for (int guard = 0; guard < 8; ++guard) {
      twai_message_t message = {};
      if (twai_receive(&message, 0) != ESP_OK) break;
      if (message.rtr) continue;
      ++head_;
      FbdCanFrame& slot = ring_[head_ % kRingSize];
      slot.id = message.identifier;
      slot.extended = message.extd != 0;
      slot.length = message.data_length_code <= 8 ? message.data_length_code : 8;
      for (uint8_t i = 0; i < 8; ++i) slot.data[i] = i < slot.length ? message.data[i] : 0;
    }
  }
  uint32_t newest() const { return head_; }
  bool frameAt(uint32_t sequence, FbdCanFrame& out) const {
    if (sequence == 0 || sequence > head_) return false;
    if (head_ - sequence >= static_cast<uint32_t>(kRingSize)) return false;
    out = ring_[sequence % kRingSize];
    return true;
  }
 private:
  FbdCanBus() {}
  uint8_t state_ = 0;
  uint32_t head_ = 0;
  uint32_t lastHealth_ = 0;
  FbdCanFrame ring_[kRingSize];
};
#endif
// Приём CAN-кадров 0..8 байт. filterId < 0 — принимать все кадры; иначе только
// кадры с этим ID и совпадающим признаком extended. Каждый блок читает общее
// кольцо своим курсором, поэтому несколько RX-блоков не отнимают кадры друг у друга.
class CanFrameRx {
 public:
  CanFrameRx(uint8_t txPin, uint8_t rxPin, uint16_t baudKbps, int filterId, bool filterExtended)
      : txPin_(txPin), rxPin_(rxPin), baudKbps_(baudKbps), filterId_(filterId), filterExtended_(filterExtended) {}
  void begin() {
    bus_ = &FbdCanBus::instance();
    valid_ = bus_->attach(txPin_, rxPin_, baudKbps_);
    seen_ = bus_->newest();
  }
  void update(uint32_t) {
    received_ = false;
    if (bus_ == nullptr || !valid_) return;
    bus_->poll();
    uint32_t newest = bus_->newest();
    FbdCanFrame frame;
    while (seen_ < newest) {
      ++seen_;
      if (!bus_->frameAt(seen_, frame)) continue;
      if (filterId_ >= 0 && (static_cast<int>(frame.id & 0x1FFFFFFFu) != filterId_ || frame.extended != filterExtended_)) continue;
      rxId_ = static_cast<int>(frame.id);
      extended_ = frame.extended;
      length_ = frame.length;
      for (int i = 0; i < 8; ++i) data_[i] = i < frame.length ? frame.data[i] : 0;
      received_ = true;
      break;
    }
  }
  int id() const { return rxId_; }
  bool extended() const { return extended_; }
  int length() const { return length_; }
  int data0() const { return data_[0]; }
  int data1() const { return data_[1]; }
  int data2() const { return data_[2]; }
  int data3() const { return data_[3]; }
  int data4() const { return data_[4]; }
  int data5() const { return data_[5]; }
  int data6() const { return data_[6]; }
  int data7() const { return data_[7]; }
  bool received() const { return received_; }
  bool valid() const { return valid_; }
 private:
  FbdCanBus* bus_ = nullptr;
  uint8_t txPin_, rxPin_;
  uint16_t baudKbps_;
  int filterId_;
  bool filterExtended_;
  bool valid_ = false, received_ = false, extended_ = false;
  int rxId_ = 0, length_ = 0;
  int data_[8] = {0, 0, 0, 0, 0, 0, 0, 0};
  uint32_t seen_ = 0;
};
