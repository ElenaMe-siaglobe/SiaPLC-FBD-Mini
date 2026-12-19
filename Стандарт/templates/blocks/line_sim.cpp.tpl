/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Стендовая линия квартиры: пока настоящего делителя нет, панель сама задаёт
// «напряжение линии» теми же ступенями, что даст живая трубка. При подключении
// железа этот блок меняется на АЦП одной связью — дальше логика та же.
class LineSim {
 public:
  LineSim(uint16_t onHookMv, uint16_t offHookMv, uint16_t buttonMv, uint16_t openMv)
      : onHookMv_(onHookMv),
        offHookMv_(offHookMv),
        buttonMv_(buttonMv),
        openMv_(openMv) {}

  void begin() {
    handsetUp_ = false;
    button_ = false;
    broken_ = false;
  }

  void setHandset(bool value) { handsetUp_ = value; }
  void setButton(bool value) { button_ = value; }
  void setBroken(bool value) { broken_ = value; }

  void update(uint32_t) {}

  // Порядок проверок — как у настоящей линии: обрыв важнее трубки,
  // кнопка важнее снятой трубки.
  int mv() const {
    if (broken_) { return static_cast<int>(openMv_); }
    if (button_) { return static_cast<int>(buttonMv_); }
    if (handsetUp_) { return static_cast<int>(offHookMv_); }
    return static_cast<int>(onHookMv_);
  }

  bool broken() const { return broken_; }
  bool button() const { return button_; }

 private:
  uint16_t onHookMv_;
  uint16_t offHookMv_;
  uint16_t buttonMv_;
  uint16_t openMv_;
  bool handsetUp_ = false;
  bool button_ = false;
  bool broken_ = false;
};
