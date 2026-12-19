/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Сравнение с базой ключей: список карт живёт в памяти платы (NVS).
// Мастер-карта включает обучение; знакомая карта в обучении — убирается.
// Выход «событие» — код на один скан: 1 открыто картой, 2 кнопкой, 3 отказ,
// 4 ключ добавлен, 5 ключ удалён. Журнал событий читает его и записывает.
#include <Preferences.h>
#include <cstdio>

class KeyBase {
 public:
  KeyBase(uint16_t capacity, uint32_t openMs, uint32_t masterUid, uint32_t seedUid)
      : capacity_(capacity == 0 ? 1 : capacity),
        openMs_(openMs == 0 ? 3000 : openMs),
        master_(masterUid) {
    seed_ = seedUid;
  }

  void begin() {
    prefs_.begin("domofon", false);
    // Мастер может быть записан в память платы: тогда схема его не задаёт.
    master_ = prefs_.getUInt("m", master_);
    // База без мастера считается незаведённой: чистим её, чтобы первая карта
    // стала мастером. Иначе после смены схемы в памяти оставались бы чужие ключи.
    if (master_ == 0) {
      count_ = 0;
      prefs_.putUShort("n", 0);
    }
    count_ = prefs_.getUShort("n", 0);
    if (count_ > capacity_) { count_ = capacity_; }
    // Первый запуск: в базу попадает стартовая карта из схемы.
    if (count_ == 0 && seed_ != 0) {
      putCard(0, seed_);
      count_ = 1;
      prefs_.putUShort("n", count_);
    }
  }

  void setUid(int32_t uid) { uid_ = static_cast<uint32_t>(uid); }
  void setPresent(bool value) { present_ = value; }

  void update(uint32_t now) {
    // Код события живёт ровно один скан. Журнал стоит после блока по проводам,
    // поэтому успевает прочитать код в этом же скане; следующий скан видит ноль,
    // и два одинаковых события подряд не склеиваются в одно.
    event_ = 0;
    if (present_ && !lastPresent_) { onBadge(now); }
    lastPresent_ = present_;

    if (allowed_ && (uint32_t)(now - allowedAt_) >= openMs_) { allowed_ = false; }
    if (learn_ && (uint32_t)(now - learnAt_) >= kLearnMs) { learn_ = false; }
  }

  bool allowed() const { return allowed_; }
  bool learnMode() const { return learn_; }
  int count() const { return static_cast<int>(count_); }
  int event() const { return event_; }

 private:
  static const uint32_t kLearnMs = 30000;

  // Коды событий — общий язык с журналом и панелью: 2 (открыто кнопкой)
  // выставляет сам орган управления, остальные — этот блок.
  static const int kEventCardOpen = 1;
  static const int kEventRefused = 3;
  static const int kEventAdded = 4;
  static const int kEventRemoved = 5;

  static void keyOf(uint16_t index, char* out, size_t size) {
    std::snprintf(out, size, "k%u", static_cast<unsigned>(index));
  }

  void putCard(uint16_t index, uint32_t uid) {
    char key[8];
    keyOf(index, key, sizeof(key));
    prefs_.putUInt(key, uid);
  }

  uint32_t cardAt(uint16_t index) {
    char key[8];
    keyOf(index, key, sizeof(key));
    return prefs_.getUInt(key, 0);
  }

  int findCard(uint32_t uid) {
    for (uint16_t i = 0; i < count_; ++i) {
      if (cardAt(i) == uid) { return static_cast<int>(i); }
    }
    return -1;
  }

  // 1 — карта добавлена, -1 — убрана, 0 — база полна и добавлять некуда.
  int toggleCard(uint32_t uid) {
    int index = findCard(uid);
    if (index >= 0) {
      // Убираем: на место удалённой встаёт последняя карта базы.
      if (count_ > 0) {
        putCard(static_cast<uint16_t>(index), cardAt(count_ - 1));
        count_--;
        prefs_.putUShort("n", count_);
      }
      return -1;
    }
    if (count_ >= capacity_) { return 0; }
    putCard(count_, uid);
    count_++;
    prefs_.putUShort("n", count_);
    return 1;
  }

  void onBadge(uint32_t now) {
    if (uid_ == 0) { return; }
    // Пустая база и мастера нет: первая карта становится мастером и сразу включает
    // обучение — так домофон заводится без компьютера и без знания кода карты.
    if (master_ == 0 && count_ == 0) {
      master_ = uid_;
      prefs_.putUInt("m", master_);
      putCard(count_, uid_);
      count_++;
      prefs_.putUShort("n", count_);
      learn_ = true;
      learnAt_ = now;
      event_ = kEventAdded;
      return;
    }
    if (master_ != 0 && uid_ == master_) {
      learn_ = !learn_;
      learnAt_ = now;
      return;
    }
    if (learn_) {
      int result = toggleCard(uid_);
      learnAt_ = now;
      event_ = result > 0 ? kEventAdded : (result < 0 ? kEventRemoved : kEventRefused);
      return;
    }
    if (findCard(uid_) >= 0) {
      allowed_ = true;
      allowedAt_ = now;
      event_ = kEventCardOpen;
    } else {
      event_ = kEventRefused;
    }
  }

  Preferences prefs_;
  uint16_t capacity_;
  uint32_t openMs_;
  uint32_t master_ = 0;
  uint32_t seed_ = 0;
  uint16_t count_ = 0;
  uint32_t uid_ = 0;
  bool present_ = false;
  bool lastPresent_ = false;
  bool allowed_ = false;
  bool learn_ = false;
  int event_ = 0;
  uint32_t allowedAt_ = 0;
  uint32_t learnAt_ = 0;
};
