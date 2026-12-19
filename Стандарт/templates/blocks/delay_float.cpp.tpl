/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio / SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Задержка числа: выход равен входу с ПРЕДЫДУЩЕГО скана.
// Композер (codegen.breaksCycle) читает вход в конце скана, после всех блоков,
// поэтому задержка ровно один такт и не зависит от порядка блоков в схеме.
// NAN считается законным значением: «команды не было».
class FloatDelay {
 public:
  void begin() { published_ = NAN; }
  void setIn(float value) { published_ = value; }
  void update(uint32_t) {}
  float out() const { return published_; }
 private:
  float published_ = NAN;
};
