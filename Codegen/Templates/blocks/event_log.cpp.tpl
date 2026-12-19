/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Журнал событий домофона: кольцо записей в памяти платы (NVS) — переживает
// перезагрузку. Код события приходит на один скан; пишем по фронту.
#include <Preferences.h>
#include <cstdio>
#include <cstring>

class EventLog {
 public:
  explicit EventLog(uint16_t capacity)
      : capacity_(capacity == 0 ? 16 : capacity) {}

  void begin() {
    head_ = 0;
    count_ = 0;
    lastEvent_ = 0;
    lastKey_ = 0;
    prev_ = 0;
    prev2_ = 0;
    prev3_ = 0;
    prev4_ = 0;
    event2_ = 0;
    event3_ = 0;
    event4_ = 0;
    clock_ = 0;
    if (!prefs_.begin("evlog", false)) { return; }
    count_ = prefs_.getUShort("n", 0);
    head_ = prefs_.getUShort("h", 0);
    // Мусор в памяти (обрезанная база, чужая прошивка) — начинаем с чистого листа.
    if (count_ > capacity_ || head_ >= capacity_) {
      count_ = 0;
      head_ = 0;
      return;
    }
    for (uint16_t i = 0; i < count_; i++) { load(i); }
    // Последнее событие — из самой свежей записи кольца: панель после перезагрузки
    // сразу знает, чем кончился прошлый день.
    if (count_ > 0) {
      const int last = indexAt(count_ - 1);
      if (last >= 0) {
        lastEvent_ = eventAt_[last];
        lastKey_ = static_cast<int>(keyAt_[last]);
      }
    }
  }

  void setEvent(int32_t code) { event_ = static_cast<int32_t>(code); }
  void setEvent2(int32_t code) { event2_ = static_cast<int32_t>(code); }
  void setEvent3(int32_t code) { event3_ = static_cast<int32_t>(code); }
  void setEvent4(int32_t code) { event4_ = static_cast<int32_t>(code); }
  void setKey(int32_t key) { key_ = static_cast<int32_t>(key); }
  void setKey3(int32_t key) { key3_ = static_cast<int32_t>(key); }
  void setKey4(int32_t key) { key4_ = static_cast<int32_t>(key); }
  // Время от часов платы (эпоха). 0 — часы ещё не знают времени.
  void setClock(int32_t epoch) { clock_ = epoch > 1600000000 ? epoch : 0; }

  void update(uint32_t now) {
    // Событие приходит кодом на один скан, между событиями — ноль.
    // Поэтому новое событие — это ненулевой код, отличный от предыдущего входа:
    // два одинаковых события подряд (4 → 0 → 4) не склеиваются в одну запись.
    // Два потока событий (база ключей и, например, кнопка) считаются раздельно.
    record(event_, prev_, now, key_);
    record(event2_, prev2_, now, key_);
    // Третий поток со своим ключом: вызов квартиры (ключ — номер квартиры).
    record(event3_, prev3_, now, key3_);
    // Четвёртый поток: состояние линии квартиры (трубка, кнопка, обрыв).
    record(event4_, prev4_, now, key4_);
  }

  int count() const { return static_cast<int>(count_); }
  int lastEvent() const { return lastEvent_; }
  int lastKey() const { return lastKey_; }

  // Чтение кольца по порядку: 0 — самая старая запись, count()-1 — последняя.
  // По этим методам композер собирает журнал для страницы панели.
  int eventAt(int i) const {
    int k = indexAt(i);
    return k < 0 ? 0 : static_cast<int>(eventAt_[k]);
  }

  int keyAt(int i) const {
    int k = indexAt(i);
    return k < 0 ? 0 : static_cast<int>(keyAt_[k]);
  }

  uint32_t timeAt(int i) const {
    int k = indexAt(i);
    return k < 0 ? 0 : at_[k];
  }

  // Настоящее время записи (эпоха) или 0, если часы тогда ещё молчали.
  int32_t whenAt(int i) const {
    int k = indexAt(i);
    return k < 0 ? 0 : when_[k];
  }

 private:
  // Одна запись по фронту: ненулевой код, отличный от предыдущего значения входа.
  void record(int32_t code, int32_t& prev, uint32_t now, int32_t key) {
    const bool fresh = code != 0 && code != prev;
    prev = code;
    if (!fresh) { return; }
    const uint16_t slot = head_;
    lastEvent_ = code;
    lastKey_ = key;
    at_[slot] = now;
    when_[slot] = clock_;
    eventAt_[slot] = static_cast<uint8_t>(code);
    keyAt_[slot] = static_cast<uint32_t>(key);
    head_ = static_cast<uint16_t>((head_ + 1) % capacity_);
    if (count_ < capacity_) { count_++; }
    persist(slot);
  }

  int indexAt(int i) const {
    if (i < 0 || i >= count_) { return -1; }
    return static_cast<int>((head_ + capacity_ - count_ + static_cast<uint16_t>(i)) % capacity_);
  }

  // Запись в память платы: одна запись события и счётчики кольца.
  void persist(uint16_t slot) {
    char name[8];
    std::snprintf(name, sizeof(name), "e%u", static_cast<unsigned>(slot));
    Stored value;
    std::memset(&value, 0, sizeof(value));
    value.when = when_[slot];
    value.key = static_cast<int32_t>(keyAt_[slot]);
    value.code = eventAt_[slot];
    prefs_.putBytes(name, &value, sizeof(value));
    prefs_.putUShort("n", count_);
    prefs_.putUShort("h", head_);
  }

  void load(uint16_t slot) {
    char name[8];
    std::snprintf(name, sizeof(name), "e%u", static_cast<unsigned>(slot));
    Stored value;
    if (prefs_.getBytes(name, &value, sizeof(value)) != sizeof(value)) { return; }
    when_[slot] = value.when;
    keyAt_[slot] = static_cast<uint32_t>(value.key);
    eventAt_[slot] = value.code;
    at_[slot] = 0;
  }

  struct Stored {
    int32_t when;
    int32_t key;
    uint8_t code;
    uint8_t pad[3];
  };

  Preferences prefs_;
  uint16_t capacity_;
  uint16_t head_ = 0;
  uint16_t count_ = 0;
  int32_t event_ = 0;
  int32_t event2_ = 0;
  int32_t event3_ = 0;
  int32_t event4_ = 0;
  int32_t key_ = 0;
  int32_t key3_ = 0;
  int32_t key4_ = 0;
  int32_t clock_ = 0;
  int32_t prev_ = 0;
  int32_t prev2_ = 0;
  int32_t prev3_ = 0;
  int32_t prev4_ = 0;
  int lastEvent_ = 0;
  int lastKey_ = 0;
  uint32_t at_[200];
  int32_t when_[200];
  uint8_t eventAt_[200];
  uint32_t keyAt_[200];
};
