/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class MuxBool {
 public:
  void begin() {}
  void setA(bool value) { a_ = value; }
  void setB(bool value) { b_ = value; }
  void setSel(bool value) { sel_ = value; }
  void update(uint32_t) { out_ = sel_ ? b_ : a_; }
  bool out() const { return out_; }
 private:
  bool a_ = false, b_ = false, sel_ = false, out_ = false;
};
