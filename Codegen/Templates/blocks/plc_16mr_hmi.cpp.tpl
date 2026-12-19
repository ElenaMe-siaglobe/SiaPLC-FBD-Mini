/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio / SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
// SiaPLC-16MR-HMI (STM32F407): промышленный узел со встроенным табло 128×64.
// Полевые входы AD0–AD3 и X0–X7 приходят снаружи; Y0–Y7 — клеммы нагрузки.
// Внутри уже зашиты термостат, защита и режим стенда.
#include <time.h>

class Plc16MrHmi {
 public:
  Plc16MrHmi(float benchSpeed, bool startInBench, float targetC, float hysteresisC)
      : benchSpeed_(benchSpeed < 0.1f ? 0.1f : benchSpeed),
        benchMode_(startInBench),
        target_(targetC),
        hysteresis_(hysteresisC < 0.1f ? 0.1f : hysteresisC) {}

  void begin() {
    lastLog_ = 0;
    lastBenchMs_ = millis();
    run_ = true;
    Serial.println("SiaPLC-16MR-HMI: готовый узел, входы AD/X, выходы Y/AO, LCD 128x64");
    Serial.println(benchMode_ ? "Режим: СТЕНД (виртуальные входы)" : "Режим: живой ПЛК");
  }

  void update(uint32_t now) {
    readUsbCommand();
    if (benchMode_) updateBench(now);

    // Внутренний термостат и защита — то, что «зашито» в ПЛК.
    if (x_[1]) {
      run_ = false;
      alarm_ = true;
    }
    if (x_[0] && !lastX0_) run_ = true;
    lastX0_ = x_[0];
    if (!run_) {
      heating_ = false;
    } else if (ad_[0] < target_ - hysteresis_) {
      heating_ = true;
    } else if (ad_[0] > target_ + hysteresis_) {
      heating_ = false;
    }

    y_[0] = ad_[0] > target_ + 2.0f * hysteresis_; // вентилятор охлаждения
    y_[1] = heating_;                              // лампа «Нагрев»
    y_[2] = alarm_ || x_[1];                       // авария
    y_[3] = false;
    y_[4] = false;
    y_[5] = false;
    yPwm_[0] = heating_ ? 1.0f : 0.0f;             // Y6 → SSR → ТЭН
    yPwm_[1] = 0.0f;
    ao_[0] = heating_ ? 0.5f : 0.0f;
    ao_[1] = 0.0f;

    if (now - lastLog_ < 1000) return;
    lastLog_ = now;
    String mode = benchMode_ ? "[СТЕНД] " : "";
    String l1 = line1_.length() ? line1_ : "T " + String(ad_[0], 1) + " C";
    String l2 = line2_.length() ? line2_ : "Y6 " + String(yPwm_[0], 1) + " Y0 " + String(y_[0] ? 1 : 0) + " Y1 " + String(y_[1] ? 1 : 0);
    String l3 = line3_.length() ? line3_ : rtcTime();
    String l4 = line4_.length() ? line4_ : mode + "PLC-16MR-HMI";
    Serial.printf("[LCD] %s | %s | %s | %s\n", l1.c_str(), l2.c_str(), l3.c_str(), l4.c_str());
    Serial.printf("[AI] AD0=%.2f AD1=%.2f AD2=%.2f AD3=%.2f  Y2=%d\n",
                  ad_[0], ad_[1], ad_[2], ad_[3], y_[2] ? 1 : 0);
  }

  void setAd0(float v) { ad_[0] = v; }
  void setAd1(float v) { ad_[1] = v; }
  void setAd2(float v) { ad_[2] = v; }
  void setAd3(float v) { ad_[3] = v; }
  void setX0(bool v) { x_[0] = v; }
  void setX1(bool v) { x_[1] = v; }
  void setX2(bool v) { x_[2] = v; }
  void setX3(bool v) { x_[3] = v; }
  void setX4(bool v) { x_[4] = v; }
  void setX5(bool v) { x_[5] = v; }
  void setX6(bool v) { x_[6] = v; }
  void setX7(bool v) { x_[7] = v; }
  void setBenchMode(bool value) {
    if (value == lastBenchInput_) return;
    lastBenchInput_ = value;
    benchMode_ = value;
  }
  void setLine1(const String& v) { line1_ = v; }
  void setLine2(const String& v) { line2_ = v; }
  void setLine3(const String& v) { line3_ = v; }
  void setLine4(const String& v) { line4_ = v; }

  bool y0() const { return y_[0]; }
  bool y1() const { return y_[1]; }
  bool y2() const { return y_[2]; }
  bool y3() const { return y_[3]; }
  bool y4() const { return y_[4]; }
  bool y5() const { return y_[5]; }
  float y6() const { return yPwm_[0]; }
  float y7() const { return yPwm_[1]; }
  float ao0() const { return ao_[0]; }
  float ao1() const { return ao_[1]; }
  bool btnUp() const { return false; }
  bool btnDown() const { return false; }
  bool btnOk() const { return false; }
  bool btnBack() const { return false; }
  bool benchActive() const { return benchMode_; }

  String rtcTime() const {
    time_t epoch = time(nullptr);
    struct tm t;
    if (!localtime_r(&epoch, &t) || t.tm_year < 120) return "--:--:--";
    char buf[16];
    snprintf(buf, sizeof(buf), "%02d:%02d:%02d", t.tm_hour, t.tm_min, t.tm_sec);
    return String(buf);
  }

 private:
  void readUsbCommand() {
    while (Serial.available()) {
      String cmd = Serial.readStringUntil('\n');
      cmd.trim();
      cmd.toLowerCase();
      if (cmd == "bench on") benchMode_ = true;
      else if (cmd == "bench off") benchMode_ = false;
      else if (cmd == "bench") benchMode_ = !benchMode_;
    }
  }

  // Замкнутый стендовый контур: Y6 греет, Y0 охлаждает, AD0 — виртуальная температура.
  void updateBench(uint32_t now) {
    int32_t dtMs = static_cast<int32_t>(now - lastBenchMs_);
    if (dtMs <= 0) return;
    lastBenchMs_ = now;
    if (dtMs > 200) dtMs = 200;
    float dt = (static_cast<float>(dtMs) / 1000.0f) * benchSpeed_;
    float temp = ad_[0] < 1.0f ? 25.0f : ad_[0];
    if (yPwm_[0] > 0.05f) temp += 0.04f * dt;
    if (y_[0]) temp -= 0.08f * dt;
    temp -= (temp - 25.0f) / 600.0f * dt;
    ad_[0] = constrain(temp, -40.0f, 150.0f);
    ad_[1] = 45.0f + (y_[0] ? 10.0f : 0.0f);
    ad_[2] = 50.0f + (y_[1] ? 20.0f : 0.0f);
    ad_[3] = 4.0f + (y_[2] ? 12.0f : 0.0f);
  }

  bool x_[8] = {false, false, false, false, false, false, false, false};
  float ad_[4] = {0, 0, 0, 0};
  bool y_[6] = {false, false, false, false, false, false};
  float yPwm_[2] = {0, 0};
  float ao_[2] = {0, 0};
  String line1_, line2_, line3_, line4_;
  uint32_t lastLog_ = 0;
  uint32_t lastBenchMs_ = 0;
  float benchSpeed_ = 20.0f;
  bool benchMode_ = false;
  bool lastBenchInput_ = false;
  bool run_ = true;
  bool heating_ = false;
  bool alarm_ = false;
  bool lastX0_ = false;
  float target_ = 60.0f;
  float hysteresis_ = 1.0f;
};
