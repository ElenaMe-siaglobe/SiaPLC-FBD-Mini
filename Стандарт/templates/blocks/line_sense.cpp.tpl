/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Контроль линии квартиры: панель измеряет линию, выбранную коммутатором,
// и различает состояния трубки по трём порогам (как у Метакома):
//   ниже shortMax  — трубка снята и нажата кнопка (или короткое замыкание);
//   до offHookMax  — трубка снята (разговор);
//   до openMin     — трубка лежит на подставке;
//   выше openMin   — линии нет: обрыв или трубка не подключена.
//
// Кнопка в трубке — это замыкание линии, а провод без сигнала даёт те же 0 мВ.
// Поэтому кнопкой считается только замыкание при СНЯТОЙ трубке: пока трубка
// лежит, 0 мВ — это замыкание линии, а не «открыть дверь». Иначе оборванный
// или замкнутый провод открывал бы дверь сам.
class LineSense {
 public:
  LineSense(uint16_t shortMax, uint16_t offHookMax, uint16_t openMin, uint16_t debounceMs)
      : shortMax_(shortMax),
        offHookMax_(offHookMax),
        openMin_(openMin),
        debounceMs_(debounceMs == 0 ? 100 : debounceMs) {}

  void begin() {
    state_ = 0;
    prevState_ = 0;
    pending_ = 0;
    pendingSince_ = 0;
    armed_ = false;
    baseline_ = false;
    event_ = 0;
  }

  void setMv(int32_t value) { mv_ = value; }
  void setEnabled(bool value) { enabled_ = value; }

  void update(uint32_t now) {
    // Событие живёт один скан: журнал успевает прочитать код.
    event_ = 0;
    if (!enabled_) {
      state_ = 0;
      prevState_ = 0;
      pending_ = 0;
      armed_ = false;
      baseline_ = false;
      return;
    }
    // Линию только что выбрали: напряжение на шине ещё не устоялось, и первое
    // прочитанное состояние — это точка отсчёта, а не событие. Иначе проверка
    // занятой линии писала бы в журнал «Трубку взяли», хотя трубку взяли давно.
    // Отсчёт стартует заново: пока новое состояние не продержится debounceMs,
    // судить о линии нельзя.
    if (!armed_) {
      armed_ = true;
      baseline_ = true;
      pending_ = pendingClassify();
      pendingSince_ = now;
    }

    int next = pendingClassify();
    if (next != pending_) {
      pending_ = next;
      pendingSince_ = now;
    }

    // Дребезг линии: состояние принимается, когда продержалось debounceMs.
    // Первое принятое состояние после выбора линии — точка отсчёта, без события.
    if ((pending_ != state_ || baseline_) && (uint32_t)(now - pendingSince_) >= debounceMs_) {
      prevState_ = state_;
      state_ = pending_;
      event_ = baseline_ ? 0 : eventFor(state_, prevState_);
      baseline_ = false;
    }
  }

  int state() const { return state_; }
  bool offHook() const { return state_ == 1; }
  int button() const { return state_ == 3 ? 1 : 0; }
  bool openLine() const { return state_ == 4; }
  bool shorted() const { return state_ == 5; }
  int event() const { return event_; }
  int mv() const { return mv_; }

 private:
  int classify(int32_t mv) const {
    if (mv <= static_cast<int32_t>(shortMax_)) { return 3; }
    if (mv <= static_cast<int32_t>(offHookMax_)) { return 1; }
    if (mv >= static_cast<int32_t>(openMin_)) { return 4; }
    return 0;
  }

  // Классификация с поправкой: замыкание при лежащей трубке — не кнопка,
  // а неисправность линии (код 14), иначе оборванный провод открывал бы дверь.
  int pendingClassify() const {
    int next = classify(mv_);
    if (next == 3 && state_ != 1 && state_ != 3) { next = 5; }
    return next;
  }

  // Коды журнала: 7 трубку взяли, 8 кнопка в трубке, 9 обрыв линии,
  // 13 трубку положили, 14 замыкание линии. Событие — только на переходе,
  // а не на каждом скане: отпустили кнопку с поднятой трубкой — это не новый вызов.
  int eventFor(int state, int prev) const {
    if (state == 1 && prev != 3) { return 7; }
    if (state == 3) { return 8; }
    if (state == 4) { return 9; }
    if (state == 5) { return 14; }
    if (state == 0 && (prev == 1 || prev == 3)) { return 13; }
    return 0;
  }

  uint16_t shortMax_;
  uint16_t offHookMax_;
  uint16_t openMin_;
  uint16_t debounceMs_;
  int32_t mv_ = 0;
  bool enabled_ = true;
  bool armed_ = false;
  bool baseline_ = false;
  int state_ = 0;
  int prevState_ = 0;
  int pending_ = 0;
  uint32_t pendingSince_ = 0;
  int event_ = 0;
};
