/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Сборщик строки из фрагментов CAN. Первый символ part — номер части '1'..'8',
// остаток (до 8 байт) — текст части. Когда заполнены все partsCount частей,
// text = склейка частей 1..partsCount, complete = true на один скан, буфер очищен.
// Фрагмент принимается по фронту newPart (импульс: подключить rx.received) или,
// если newPart не подключён, по изменению строки part. clear сбрасывает буфер.
class CanTextCollector {
 public:
  explicit CanTextCollector(int partsCount)
      : partsCount_(partsCount < 1 ? 1 : (partsCount > 8 ? 8 : partsCount)) {}
  void begin() {}
  void setPart(const String& value) { part_ = value; }
  void setNewPart(bool value) { newPart_ = value; }
  void setClear(bool value) { clear_ = value; }
  void update(uint32_t) {
    complete_ = false;
    if (clear_) {
      resetParts();
      text_ = "";
      filled_ = 0;
      lastPart_ = part_;
      prevNewPart_ = newPart_;
      return;
    }
    bool edge = newPart_ && !prevNewPart_;
    prevNewPart_ = newPart_;
    if (!edge && part_ == lastPart_) return;
    lastPart_ = part_;
    if (part_.length() == 0) return;
    char first = part_[0];
    if (first < '1' || first > '8') return;
    int number = first - '0';
    if (number > partsCount_) return;
    String remainder = part_.substring(1);
    if (remainder.length() > 8) remainder = remainder.substring(0, 8);
    parts_[number - 1] = remainder;
    present_[number - 1] = true;
    filled_ = 0;
    for (int i = 0; i < partsCount_; ++i) {
      if (present_[i]) ++filled_;
    }
    if (filled_ < partsCount_) return;
    String full;
    for (int i = 0; i < partsCount_; ++i) full += parts_[i];
    text_ = full;
    complete_ = true;
    resetParts();
    filled_ = 0;
  }
  const String& text() const { return text_; }
  bool complete() const { return complete_; }
  int filled() const { return filled_; }
 private:
  void resetParts() {
    for (int i = 0; i < 8; ++i) {
      parts_[i] = "";
      present_[i] = false;
    }
  }
  String parts_[8];
  bool present_[8] = {false, false, false, false, false, false, false, false};
  String part_, lastPart_, text_;
  bool clear_ = false, newPart_ = true, prevNewPart_ = false, complete_ = false;
  int partsCount_ = 8, filled_ = 0;
};
