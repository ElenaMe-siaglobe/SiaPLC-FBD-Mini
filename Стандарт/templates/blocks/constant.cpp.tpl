/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Уставка: число из свойств блока. Живёт на холсте в режиме симуляции
// так же, как любой выход — монитор показывает её значение плашкой.
class ConstValue {
 public:
  explicit ConstValue(double value) : value_(value) {}
  void begin() {}
  void update(uint32_t) {}
  double value() const { return value_; }
 private:
  double value_ = 0;
};
