/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class MenuBlock {
 public:
  MenuBlock(int count, bool wrap) : count_(count < 1 ? 1 : count), wrap_(wrap) {}
  void begin() { index_ = 0; }
  void setUp(bool value) { up_ = value; }
  void setDown(bool value) { down_ = value; }
  void setEnter(bool value) { enter_ = value; }
  void update(uint32_t) {
    changed_ = false;
    selected_ = false;
    int index = index_;
    if (up_ && !prevUp_) { index--; }
    if (down_ && !prevDown_) { index++; }
    if (index != index_) {
      if (index < 0) { index = wrap_ ? count_ - 1 : 0; }
      if (index >= count_) { index = wrap_ ? 0 : count_ - 1; }
      index_ = index;
      changed_ = true;
    }
    if (enter_ && !prevEnter_) { selected_ = true; }
    prevUp_ = up_;
    prevDown_ = down_;
    prevEnter_ = enter_;
  }
  int index() const { return index_; }
  bool changed() const { return changed_; }
  bool selected() const { return selected_; }
 private:
  int count_;
  bool wrap_;
  bool up_ = false, down_ = false, enter_ = false;
  bool prevUp_ = false, prevDown_ = false, prevEnter_ = false;
  int index_ = 0;
  bool changed_ = false, selected_ = false;
};
