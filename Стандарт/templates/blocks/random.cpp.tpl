/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class RandomBlock {
 public:
  RandomBlock(int minValue, int maxValue, int seed) : min_(minValue), max_(maxValue), seed_(seed) {
    if (max_ < min_) { int t = min_; min_ = max_; max_ = t; }
    if (max_ - min_ > 32766) { max_ = min_ + 32766; }
  }
  void begin() {
    randomSeed(seed_ > 0 ? (unsigned long)seed_ : (g_hal->micros() | 1UL));
    value_ = min_;
  }
  void setNext(bool value) { next_ = value; }
  void update(uint32_t) {
    if (next_ && !prev_) { value_ = min_ + (int)random(max_ - min_ + 1); }
    prev_ = next_;
  }
  int value() const { return value_; }
 private:
  int min_;
  int max_;
  int seed_;
  bool next_ = false;
  bool prev_ = false;
  int value_ = 0;
};
