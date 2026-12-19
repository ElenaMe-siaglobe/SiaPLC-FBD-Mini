/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// Имитатор теплового объекта (кипятильник/автоклава): замыкает контур управления
// на столе без воды. program/hysteresis/pulse решают греть — thermal1.celsius
// отвечает, как ведёт себя железо: растёт от мощности и остывает к комнате.
class ThermalSim {
 public:
  ThermalSim(float roomC, float heatRate, float coolTau, float minC, float maxC, float speed)
      : roomC_(roomC), heatRate_(heatRate), coolTau_(coolTau),
        minC_(minC), maxC_(maxC), tempC_(roomC),
        speed_(speed < 0.1f ? 0.1f : speed) {}
  // Время берём у HAL: в стенде это виртуальные часы, а не реальные.
  void begin() { tempC_ = roomC_; lastMs_ = g_hal->millis(); }
  void setPower(float value) { power_ = value < 0.0f ? 0.0f : (value > 1.0f ? 1.0f : value); }
  void setFault(bool value) { fault_ = value; }
  void setSpeed(float value) { speed_ = value < 0.1f ? 0.1f : value; }
  // Команда оператора: ручная установка температуры и «к комнате».
  void setTemp(float value) { if (value == value) { tempC_ = Constrain(value); } }
  void resetToRoom() { tempC_ = roomC_; }
  void update(uint32_t now) {
    int32_t dtMs = static_cast<int32_t>(now - lastMs_);
    lastMs_ = now;
    if (dtMs <= 0 || fault_) { return; }
    if (dtMs > 5000) { dtMs = 5000; }  // долгое отсутствие цикла: без скачка
    float dt = static_cast<float>(dtMs) / 1000.0f;
    dt = (dt > 5.0f ? 5.0f : dt) * speed_;
    float value = tempC_;
    // Нагрев от мощности и остывание к комнате (Ньютон) считаются всегда
    // вместе: ТЭН не мешает отдаче тепла в среду, как в настоящем котле.
    value += heatRate_ * power_ * dt;
    value -= (value - roomC_) / coolTau_ * dt;
    tempC_ = Constrain(value);
  }
  float temperature() const { return fault_ ? NAN : tempC_; }
  bool valid() const { return !fault_; }
 private:
  float Constrain(float value) const {
    if (value < minC_) { return minC_; }
    if (value > maxC_) { return maxC_; }
    return value;
  }
  float roomC_; float heatRate_; float coolTau_; float minC_; float maxC_;
  float tempC_; float power_ = 0.0f; uint32_t lastMs_ = 0; bool fault_ = false;
  float speed_ = 1.0f;
};
