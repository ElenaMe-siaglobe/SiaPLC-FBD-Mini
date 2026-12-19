/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class ToneBlock {
 public:
  explicit ToneBlock(int durationMs) : durationMs_(durationMs < 0 ? 0 : durationMs) {}
  void begin() {}
  void setEnable(bool value) { enable_ = value; }
  void setFrequency(int value) { frequency_ = value; }
  void update(uint32_t) {
    on_ = enable_ && frequency_ > 0;
    freq_ = frequency_ > 0 ? frequency_ : 0;
    durationMs_ = durationMs_;
  }
  bool on() const { return on_; }
  bool isOn() const { return on_; }
  int freq() const { return freq_; }
  int durationMs() const { return durationMs_; }
 private:
  int durationMs_;
  bool enable_ = false;
  int frequency_ = 0;
  bool on_ = false;
  int freq_ = 0;
};
