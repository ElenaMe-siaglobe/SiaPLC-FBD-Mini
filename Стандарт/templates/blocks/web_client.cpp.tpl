/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <WiFi.h>
#include <HTTPClient.h>
class WebClientBlock {
 public:
  WebClientBlock(const char* url, uint32_t timeoutMs) : url_(url), timeoutMs_(timeoutMs == 0 ? 1500 : timeoutMs) {}
  void begin() {}
  void setTrigger(bool value) { trigger_ = value; }
  void update(uint32_t) {
    if (!trigger_ || prevTrigger_) { prevTrigger_ = trigger_; return; }
    prevTrigger_ = true;
    if (WiFi.status() != WL_CONNECTED) {
      status_ = -1;
      ok_ = false;
      body_ = "нет Wi-Fi";
      return;
    }
    HTTPClient http;
    http.setTimeout(static_cast<uint16_t>(timeoutMs_));
    if (!http.begin(url_)) {
      status_ = -2;
      ok_ = false;
      body_ = "begin failed";
      return;
    }
    status_ = http.GET();
    ok_ = status_ >= 200 && status_ < 300;
    if (ok_) {
      body_ = http.getString();
      if (body_.length() > 256) { body_ = body_.substring(0, 256); }
    } else {
      body_ = http.errorToString(status_);
    }
    http.end();
  }
  int status() const { return status_; }
  bool ok() const { return ok_; }
  const String& body() const { return body_; }
 private:
  const char* url_;
  uint32_t timeoutMs_;
  bool trigger_ = false, prevTrigger_ = false;
  int status_ = 0;
  bool ok_ = false;
  String body_;
};
