/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio / SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Задержка булева сигнала: выход равен входу с ПРЕДЫДУЩЕГО скана.
// Композер (codegen.breaksCycle) читает вход в конце скана, после всех блоков,
// поэтому задержка ровно один такт и не зависит от порядка блоков в схеме.
class BoolDelay {
 public:
  void begin() { published_ = false; }
  void setIn(bool value) { published_ = value; }
  void update(uint32_t) {}
  bool out() const { return published_; }
 private:
  bool published_ = false;
};
