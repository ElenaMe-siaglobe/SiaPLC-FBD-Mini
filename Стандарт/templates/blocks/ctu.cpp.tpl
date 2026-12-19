/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Ctu {
 public:
  explicit Ctu(uint32_t pv) : pv_(pv) {}
  void begin() {}
  void setCu(bool value) { cu_ = value; }
  void setReset(bool value) { reset_ = value; }
  void update(uint32_t) {
    if (reset_) { count_ = 0; prev_ = false; }
    else if (cu_ && !prev_) { count_++; }
    prev_ = cu_;
    q_ = count_ >= pv_;
  }
  uint32_t cv() const { return count_; }
  bool q() const { return q_; }
 private:
  uint32_t pv_; uint32_t count_ = 0; bool cu_ = false; bool reset_ = false; bool prev_ = false; bool q_ = false;
};
