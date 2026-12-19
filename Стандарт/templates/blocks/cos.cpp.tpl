/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class CosBlock {
 public:
  explicit CosBlock(bool degrees) : degrees_(degrees) {}
  void begin() {}
  void setAngle(float value) { angle_ = value; }
  void update(uint32_t) {
    float angle = degrees_ ? angle_ * 0.01745329252f : angle_;
    out_ = cosf(angle);
  }
  float out() const { return out_; }
 private:
  bool degrees_;
  float angle_ = 0;
  float out_ = 0;
};
