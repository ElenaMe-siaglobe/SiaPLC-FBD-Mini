/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ChangeBoolBlock {
 public:
  void begin() { started_ = false; pulse_ = false; }
  void setIn(bool value) { in_ = value; }
  void update(uint32_t) {
    if (!started_) { prev_ = in_; started_ = true; pulse_ = false; return; }
    pulse_ = in_ != prev_;
    if (pulse_) { prev_ = in_; }
  }
  bool pulse() const { return pulse_; }
 private:
  bool in_ = false;
  bool prev_ = false;
  bool started_ = false;
  bool pulse_ = false;
};
