/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class RingBufferBlock {
 public:
  explicit RingBufferBlock(uint32_t capacity) : capacity_(capacity < 1 ? 1 : (capacity > 32 ? 32 : capacity)) {}
  void begin() { head_ = 0; count_ = 0; }
  void setPush(bool value) { push_ = value; }
  void setPop(bool value) { pop_ = value; }
  void setValue(int value) { value_ = value; }
  void update(uint32_t) {
    if (push_ && !prevPush_ && count_ < capacity_) {
      buffer_[(head_ + count_) % capacity_] = value_;
      count_++;
    }
    prevPush_ = push_;
    if (pop_ && !prevPop_ && count_ > 0) {
      out_ = buffer_[head_];
      head_ = (head_ + 1) % capacity_;
      count_--;
    }
    prevPop_ = pop_;
    hasData_ = count_ > 0;
  }
  int out() const { return out_; }
  bool hasData() const { return hasData_; }
 private:
  uint32_t capacity_;
  int buffer_[32] = {0};
  uint32_t head_ = 0;
  uint32_t count_ = 0;
  bool push_ = false, pop_ = false, prevPush_ = false, prevPop_ = false;
  int value_ = 0, out_ = 0;
  bool hasData_ = false;
};
