/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Mux {
 public:
  void begin() {}
  void setA(float value) { a_ = value; }
  void setB(float value) { b_ = value; }
  void setSel(bool value) { sel_ = value; }
  void update(uint32_t) { out_ = sel_ ? b_ : a_; }
  float out() const { return out_; }
 private:
  float a_ = 0;
  float b_ = 0;
  bool sel_ = false;
  float out_ = 0;
};
