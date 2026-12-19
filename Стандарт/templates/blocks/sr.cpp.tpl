/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class SrLatch {
 public:
  void begin() {}
  void setSet(bool value) { set_ = value; }
  void setReset(bool value) { reset_ = value; }
  void update(uint32_t) { if (set_) q_ = true; else if (reset_) q_ = false; }
  bool q() const { return q_; }
 private:
  bool set_ = false;
  bool reset_ = false;
  bool q_ = false;
};
