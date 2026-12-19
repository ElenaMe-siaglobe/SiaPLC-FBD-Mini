/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ArrayPushBlock {
 public:
  void begin() { started_ = false; }
  void setItems(const IntArray& value) { input_ = value; }
  void setPush(bool value) { push_ = value; }
  void setValue(int value) { value_ = value; }
  void update(uint32_t) {
    // Выход живёт между проходами: копируем вход только если он реально изменился,
    // иначе добавленные элементы затирались бы следующим update.
    if (!started_ || !same(input_, lastInput_)) {
      output_ = input_;
      lastInput_ = input_;
      started_ = true;
    }
    if (push_ && !prevPush_ && output_.count < 16) {
      output_.values[output_.count++] = value_;
    }
    prevPush_ = push_;
  }
  const IntArray& items() const { return output_; }
  int count() const { return output_.count; }
 private:
  static bool same(const IntArray& left, const IntArray& right) {
    if (left.count != right.count) { return false; }
    for (uint8_t index = 0; index < left.count && index < 16; ++index) {
      if (left.values[index] != right.values[index]) { return false; }
    }
    return true;
  }
  IntArray input_;
  IntArray lastInput_;
  IntArray output_;
  bool started_ = false;
  bool push_ = false, prevPush_ = false;
  int value_ = 0;
};
