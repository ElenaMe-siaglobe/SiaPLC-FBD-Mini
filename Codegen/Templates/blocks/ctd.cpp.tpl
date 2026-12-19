/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Ctd {
 public:
  explicit Ctd(int pv) : pv_(pv), count_(pv) {}
  void begin() {}
  void setCd(bool value) { cd_ = value; }
  void setLoad(bool value) { load_ = value; }
  void update(uint32_t) {
    if (load_) { count_ = pv_; prev_ = false; }
    else if (cd_ && !prev_ && count_ > 0) { count_--; }
    prev_ = cd_;
    q_ = count_ <= 0;
  }
  int cv() const { return count_; }
  bool q() const { return q_; }
 private:
  int pv_;
  int count_;
  bool cd_ = false;
  bool load_ = false;
  bool prev_ = false;
  bool q_ = false;
};
