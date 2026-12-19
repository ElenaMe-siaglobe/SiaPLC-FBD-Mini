/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class Pid {
 public:
  Pid(float kp, float ki, float kd, float outMin, float outMax)
      : kp_(kp), ki_(ki), kd_(kd), outMin_(outMin), outMax_(outMax) {}
  void begin() { lastMs_ = 0; }
  void setPv(float value) { pv_ = value; }
  void setSp(float value) { sp_ = value; }
  void setEnable(bool value) { enable_ = value; }
  void update(uint32_t now) {
    if (lastMs_ == 0) { lastMs_ = now; return; }
    float dt = (now - lastMs_) / 1000.0f;
    lastMs_ = now;
    if (!enable_) { out_ = 0; integral_ = 0; error_ = 0; return; }
    error_ = sp_ - pv_;
    if (dt > 0 && dt < 2) {
      integral_ += error_ * dt;
      float derivative = (error_ - prevError_) / dt;
      out_ = kp_ * error_ + ki_ * integral_ + kd_ * derivative;
      prevError_ = error_;
    }
    out_ = out_ < outMin_ ? outMin_ : (out_ > outMax_ ? outMax_ : out_);
  }
  float out() const { return out_; }
  float error() const { return error_; }
 private:
  float kp_, ki_, kd_, outMin_, outMax_;
  float pv_ = 0, sp_ = 0, error_ = 0, prevError_ = 0, integral_ = 0, out_ = 0;
  bool enable_ = true; uint32_t lastMs_ = 0;
};
