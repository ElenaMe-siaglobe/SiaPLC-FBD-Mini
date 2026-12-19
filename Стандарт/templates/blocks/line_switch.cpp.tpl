/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Коммутация линий квартир: адрес «десятки/единицы» превращается в набор
// ключей. На железе это сдвиговые регистры (например, 74HC595), поэтому
// блок выдаёт 16 бит: младший байт — десятки, старший — единицы.
class LineSwitch {
 public:
  LineSwitch(uint8_t dataPin, uint8_t clockPin, uint8_t latchPin, uint8_t tensBits, uint8_t unitsBits)
      : dataPin_(dataPin),
        clockPin_(clockPin),
        latchPin_(latchPin),
        tensBits_(tensBits == 0 ? 4 : tensBits),
        unitsBits_(unitsBits == 0 ? 6 : unitsBits) {}

  void begin() {
    pinMode(dataPin_, OUTPUT);
    pinMode(clockPin_, OUTPUT);
    pinMode(latchPin_, OUTPUT);
    digitalWrite(dataPin_, LOW);
    digitalWrite(clockPin_, LOW);
    digitalWrite(latchPin_, LOW);
    mask_ = 0;
    last_ = 0xFFFF;
    push(0);
    last_ = 0;
  }

  void setTens(int value) { tens_ = value; }
  void setUnits(int value) { units_ = value; }
  void setEnable(bool value) { enabled_ = value; }

  void update(uint32_t) {
    uint16_t next = 0;
    if (enabled_) {
      const int tens = tens_ < 0 ? 0 : (tens_ > 7 ? 7 : tens_);
      const int units = units_ < 0 ? 0 : (units_ > 7 ? 7 : units_);
      next = static_cast<uint16_t>((1u << tens) | ((1u << units) << 8));
    }
    if (next != last_) {
      push(next);
      last_ = next;
    }
    mask_ = next;
  }

  int mask() const { return static_cast<int>(mask_); }

 private:
  // Отправка 16 бит: старший байт (единицы) идёт первым, младший (десятки) — вторым.
  void push(uint16_t mask) {
    digitalWrite(latchPin_, LOW);
    for (int i = 15; i >= 0; i--) {
      digitalWrite(dataPin_, (mask >> i) & 1 ? HIGH : LOW);
      digitalWrite(clockPin_, HIGH);
      digitalWrite(clockPin_, LOW);
    }
    digitalWrite(latchPin_, HIGH);
  }

  uint8_t dataPin_;
  uint8_t clockPin_;
  uint8_t latchPin_;
  uint8_t tensBits_;
  uint8_t unitsBits_;
  int tens_ = 0;
  int units_ = 0;
  bool enabled_ = false;
  uint16_t mask_ = 0;
  uint16_t last_ = 0xFFFF;
};
