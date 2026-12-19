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
// Сырой CAN-кадр 0..8 байт: стандартный или расширенный ID, данные data0..data7.
// intervalMs = 0 — отправка по фронту send; intervalMs > 0 — пока send удерживается
// включённым, кадр повторяется каждые intervalMs (первый — по фронту).
class CanFrameTx {
 public:
  CanFrameTx(uint8_t txPin, uint8_t rxPin, uint16_t baudKbps, uint32_t intervalMs)
      : txPin_(txPin), rxPin_(rxPin), baudKbps_(baudKbps), intervalMs_(intervalMs) {}
  void begin() {
    bus_ = &FbdCanBus::instance();
    valid_ = bus_->attach(txPin_, rxPin_, baudKbps_);
  }
  void setSend(bool value) { send_ = value; }
  void setId(int value) { id_ = value; }
  void setExtended(bool value) { extended_ = value; }
  void setLength(int value) { length_ = value; }
  void setData0(int value) { data_[0] = static_cast<uint8_t>(value); }
  void setData1(int value) { data_[1] = static_cast<uint8_t>(value); }
  void setData2(int value) { data_[2] = static_cast<uint8_t>(value); }
  void setData3(int value) { data_[3] = static_cast<uint8_t>(value); }
  void setData4(int value) { data_[4] = static_cast<uint8_t>(value); }
  void setData5(int value) { data_[5] = static_cast<uint8_t>(value); }
  void setData6(int value) { data_[6] = static_cast<uint8_t>(value); }
  void setData7(int value) { data_[7] = static_cast<uint8_t>(value); }
  void update(uint32_t now) {
    sent_ = false;
    if (bus_ == nullptr || !valid_) { prevSend_ = send_; return; }
    bus_->poll();  // кольцо RX и восстановление после bus-off работают и без RX-блока
    bool due = false;
    if (send_ && !prevSend_) due = true;
    else if (send_ && intervalMs_ > 0 && static_cast<uint32_t>(now - lastTx_) >= intervalMs_) due = true;
    prevSend_ = send_;
    if (!due) return;
    lastTx_ = now;
    int length = length_ < 0 ? 0 : (length_ > 8 ? 8 : length_);
    sent_ = bus_->transmit(static_cast<uint32_t>(id_), extended_, static_cast<uint8_t>(length), data_);
  }
  bool sent() const { return sent_; }
  bool valid() const { return valid_; }
 private:
  FbdCanBus* bus_ = nullptr;
  uint8_t txPin_, rxPin_;
  uint16_t baudKbps_;
  uint32_t intervalMs_;
  bool send_ = false, prevSend_ = false, extended_ = false;
  bool sent_ = false, valid_ = false;
  int id_ = 0, length_ = 0;
  uint32_t lastTx_ = 0;
  uint8_t data_[8] = {0, 0, 0, 0, 0, 0, 0, 0};
};
