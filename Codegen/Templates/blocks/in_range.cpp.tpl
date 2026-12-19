/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class InRange {
 public:
  void begin() {}
  void setX(float value) { x_ = value; }
  void setMin(float value) { min_ = value; }
  void setMax(float value) { max_ = value; }
  void update(uint32_t) { q_ = x_ >= min_ && x_ <= max_; }
  bool q() const { return q_; }
 private:
  float x_ = 0;
  float min_ = 0;
  float max_ = 100;
  bool q_ = false;
};
