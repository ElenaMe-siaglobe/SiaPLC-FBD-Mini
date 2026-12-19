/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Ctud {
 public:
  explicit Ctud(int pv) : pv_(pv), count_(pv) {}
  void begin() {}
  void setCu(bool value) { cu_ = value; }
  void setCd(bool value) { cd_ = value; }
  void setReset(bool value) { reset_ = value; }
  void setLoad(bool value) { load_ = value; }
  void update(uint32_t) {
    if (reset_) { count_ = 0; prevCu_ = false; prevCd_ = false; }
    else if (load_) { count_ = pv_; prevCu_ = false; prevCd_ = false; }
    else {
      if (cu_ && !prevCu_ && count_ < 1000000) { count_++; }
      if (cd_ && !prevCd_ && count_ > 0) { count_--; }
    }
    prevCu_ = cu_;
    prevCd_ = cd_;
  }
  int cv() const { return count_; }
  bool qu() const { return count_ >= pv_; }
  bool qd() const { return count_ <= 0; }
 private:
  int pv_;
  int count_;
  bool cu_ = false;
  bool cd_ = false;
  bool reset_ = false;
  bool load_ = false;
  bool prevCu_ = false;
  bool prevCd_ = false;
};
