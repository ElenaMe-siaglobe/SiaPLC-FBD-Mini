/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class LcdFormat {
 public:
  void begin() {}
  void setTemperature(float value) { temperature_ = value; }
  void setTimer(float value) { timer_ = value; }
  void setProgress(float value) { progress_ = value; }
  void setHeating(bool value) { heating_ = value; }
  void setStatus(const String& value) { status_ = value; }
  void update(uint32_t) {
    char line1[24];
    char line2[24];
    char state[12];
    int length = status_.length();
    if (length > 11) { length = 11; }
    for (int i = 0; i < length; i++) {
      char c = status_.charAt(i);
      state[i] = (c >= 32 && c < 127) ? c : '?';
    }
    state[length] = 0;
    int seconds = timer_ > 0 ? static_cast<int>(timer_) : 0;
    if (seconds > 3599) { seconds = 3599; }
    float temperature = isnan(temperature_) ? 0.0f : temperature_;
    snprintf(line1, sizeof(line1), "T:%5.1fC %s", temperature, heating_ ? "HEAT" : "----");
    snprintf(line2, sizeof(line2), "%-8s %02d:%02d", state, seconds / 60, seconds % 60);
    line1_ = line1;
    line2_ = line2;
  }
  String line1() const { return line1_; }
  String line2() const { return line2_; }
 private:
  float temperature_ = NAN;
  float timer_ = 0;
  float progress_ = 0;
  bool heating_ = false;
  String status_;
  String line1_;
  String line2_;
};
