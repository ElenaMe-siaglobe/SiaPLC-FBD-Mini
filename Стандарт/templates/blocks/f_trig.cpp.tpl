/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class FTrig {
 public:
  void begin() {}
  void setIn(bool value) { in_ = value; }
  void update(uint32_t) { q_ = !in_ && prev_; prev_ = in_; }
  bool q() const { return q_; }
 private:
  bool in_ = false;
  bool prev_ = false;
  bool q_ = false;
};
