/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Вызов квартиры по координатно-матричной схеме (как у Метакома):
// панель называет квартиру, блок сам раскладывает её на «десятки» и «единицы»,
// замыкает ключи выбранной линии и звонит: несколько импульсов звонка с паузой.
//
// Для 36 квартир: «десятки» 0..5, «единицы» 1..6; квартира = десятки*6 + единицы.
//
// Порядок как у настоящего домофона: сначала ВЫБРАТЬ линию (замкнуть её ключи),
// дать линии устояться (settleMs), и только потом смотреть, что на ней —
// занято, обрыв или можно звонить. Мерить линию до выбора нельзя: шина
// коммутатора висит в воздухе, и её «ноль» ничего не значит.
class CallMatrix {
 public:
  CallMatrix(uint16_t pulses, uint16_t onMs, uint16_t offMs, uint8_t perTen, uint32_t talkMs,
             uint16_t settleMs)
      : pulses_(pulses == 0 ? 1 : pulses),
        onMs_(onMs == 0 ? 1000 : onMs),
        offMs_(offMs == 0 ? 4000 : offMs),
        perTen_(perTen == 0 ? 6 : perTen),
        talkMs_(talkMs == 0 ? 60000 : talkMs),
        settleMs_(settleMs == 0 ? 250 : settleMs) {}

  void begin() {
    active_ = false;
    bell_ = false;
    left_ = 0;
    event_ = 0;
    tens_ = 0;
    units_ = 0;
    phase_ = kIdle;
    talking_ = false;
  }

  void setStart(bool value) { start_ = value; }
  void setApartment(int32_t value) { apartment_ = value; }
  // Состояние линии от кубика «Линия квартиры»: 0 покой, 1 снята, 3 кнопка, 4 обрыв, 5 замыкание.
  void setLine(int state) { line_ = state; }

  void update(uint32_t now) {
    // Код события живёт один скан — его успевает прочитать журнал.
    event_ = 0;
    if (start_ && !lastStart_) { beginCall_(now); }
    lastStart_ = start_;

    // Трубку сняли во время звонков — звонки прекращаются, начинается разговор.
    // Только в фазе звонка: на выбранной, но ещё не устоявшейся линии снятая
    // трубка — это проверка «занято», а не ответ на вызов.
    if (active_ && phase_ == kRing && line_ == 1) {
      bell_ = false;
      if (!talking_) {
        talking_ = true;
        talkAt_ = now;
      }
    }

    // Разговор: лимит времени (как в паспорте Метакома) или трубку положили.
    // Кнопка в трубке (состояние 3) — это кратковременное замыкание линии,
    // а не конец разговора: дверь открыли, а разговор продолжается.
    if (talking_) {
      if (line_ != 1 && line_ != 3) {
        talking_ = false;
        active_ = false;
        phase_ = kIdle;
        bell_ = false;
      } else if ((uint32_t)(now - talkAt_) >= talkMs_) {
        talking_ = false;
        active_ = false;
        phase_ = kIdle;
        bell_ = false;
        event_ = kEventTalkEnd;
      }
      return;
    }

    if (!active_) { bell_ = false; phase_ = kIdle; return; }

    // Линия выбрана, но ещё не устоялась: ключи замкнуты, звонка нет.
    if (phase_ == kSelect) {
      if ((uint32_t)(now - phaseAt_) < settleMs_) { return; }
      if (line_ == 1) {
        active_ = false;
        phase_ = kIdle;
        event_ = kEventBusy;
        return;
      }
      if (line_ == 4 || line_ == 5) {
        active_ = false;
        phase_ = kIdle;
        event_ = kEventNoLine;
        return;
      }
      phase_ = kRing;
      bell_ = true;
      left_ = pulses_ - 1;
      phaseAt_ = now;
      event_ = kEventCall;
      return;
    }

    if (bell_ && (uint32_t)(now - phaseAt_) >= onMs_) {
      bell_ = false;
      phaseAt_ = now;
      return;
    }
    if (!bell_ && (uint32_t)(now - phaseAt_) >= offMs_) {
      if (left_ > 0) {
        left_--;
        bell_ = true;
        phaseAt_ = now;
      } else {
        active_ = false;
        phase_ = kIdle;
      }
    }
  }

  int tens() const { return tens_; }
  int units() const { return units_; }
  int apartment() const { return apartment_; }
  bool bell() const { return bell_; }
  bool active() const { return active_; }
  int event() const { return event_; }

 private:
  void beginCall_(uint32_t now) {
    // Новый вызов всегда начинается с выбора линии, даже если линия «уже занята»:
    // панель обязана сначала замкнуть ключи квартиры, иначе она ничего не измерит.
    const int32_t flat = apartment_ < 1 ? 1 : apartment_;
    const int32_t index = flat - 1;
    tens_ = static_cast<int>(index / perTen_);
    units_ = static_cast<int>(index % perTen_ + 1);
    active_ = true;
    phase_ = kSelect;
    phaseAt_ = now;
    bell_ = false;
    left_ = 0;
    talking_ = false;
  }

  // Общий язык журнала: 6 — вызов, 10 — линия занята, 11 — линии нет,
  // 12 — разговор окончен по времени, 13 — трубку положили (даёт «Линия квартиры»).
  static const int kEventCall = 6;
  static const int kEventBusy = 10;
  static const int kEventNoLine = 11;
  static const int kEventTalkEnd = 12;

  static const int kIdle = 0;
  static const int kSelect = 1;
  static const int kRing = 2;

  uint16_t pulses_;
  uint16_t onMs_;
  uint16_t offMs_;
  uint8_t perTen_;
  uint32_t talkMs_;
  uint16_t settleMs_;
  bool start_ = false;
  bool lastStart_ = false;
  bool active_ = false;
  bool bell_ = false;
  int32_t apartment_ = 0;
  int line_ = 0;
  bool talking_ = false;
  uint32_t talkAt_ = 0;
  int tens_ = 0;
  int units_ = 0;
  uint16_t left_ = 0;
  uint32_t phaseAt_ = 0;
  int phase_ = 0;
  int event_ = 0;
};
