/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
#include <WiFi.h>
#include <Preferences.h>

static const char* FBD_WIFI_SSID = "@@WIFI_SSID@@";
static const char* FBD_WIFI_PASS = "@@WIFI_PASS@@";
static const char* FBD_WIFI_HOST = "@@WIFI_HOST@@";
// Резервная точка доступа: параметры блока WiFi STA/AP на схеме, не виджета.
static const char* FBD_WIFI_AP_SSID = "@@WIFI_AP_SSID@@";
static const char* FBD_WIFI_AP_PASS = "@@WIFI_AP_PASS@@";

// Сеть, введённая человеком на странице, важнее вшитой: она лежит в NVS платы.
static const char* FBD_WIFI_NS = "fbd-wifi";

class WifiLink {
 public:
  explicit WifiLink(const char* key) : key_(key ? key : "") {}

  // Ключ привязки к панели: по нему веб-сервер принимает wifi.save/wifi.forget.
  const char* key() const { return key_.c_str(); }

  void begin() {
    WiFi.setHostname(FBD_WIFI_HOST);
    WiFi.mode(WIFI_STA);
    String ssid = FBD_WIFI_SSID;
    String pass = FBD_WIFI_PASS;
    Preferences prefs;
    if (prefs.begin(FBD_WIFI_NS, true)) {
      String stored = prefs.getString("ssid", "");
      if (stored.length() > 0) {
        ssid = stored;
        pass = prefs.getString("pass", "");
        ssid_ = stored;
        configured_ = true;
        Serial.println("Wi-Fi: сеть из памяти платы");
      }
      prefs.end();
    }
    WiFi.begin(ssid.c_str(), pass.c_str());
    started_ = millis();
  }

  void update(uint32_t now) {
    if (WiFi.status() == WL_CONNECTED) {
      connected_ = true;
      ap_ = false;
      String ip = WiFi.localIP().toString();
      if (ip != ip_) {
        ip_ = ip;
        // Программа слушает порт и запоминает адрес: монитор находит плату сам.
        Serial.println("FBD:IP=" + ip_);
      }
      return;
    }

    if (!ap_ && now - started_ > 15000) {
      WiFi.mode(WIFI_AP);
      WiFi.softAP(FBD_WIFI_AP_SSID, FBD_WIFI_AP_PASS);
      ap_ = true;
      connected_ = false;
      ip_ = WiFi.softAPIP().toString();
      Serial.println(String("Wi-Fi: AP ") + FBD_WIFI_AP_SSID);
      Serial.println("FBD:IP=" + ip_);
    }
  }

  bool staConnected() const { return connected_; }
  bool apActive() const { return ap_; }
  String ip() const { return ip_; }
  String apSsid() const { return String(FBD_WIFI_AP_SSID); }

  // Состояние для панели под ключом блока: имя резервной точки доступа,
  // сохранённая домашняя сеть и текущее подключение.
  String statusJson() const {
    String s = "{";
    s += "\"apSsid\":\"" + jsonEscape(String(FBD_WIFI_AP_SSID)) + "\",";
    s += "\"ssid\":\"" + jsonEscape(ssid_) + "\",";
    s += "\"configured\":" + String(configured_ ? "true" : "false") + ",";
    s += "\"staConnected\":" + String(connected_ ? "true" : "false") + ",";
    s += "\"apActive\":" + String(ap_ ? "true" : "false") + ",";
    s += "\"ip\":\"" + jsonEscape(ip_) + "\"";
    s += "}";
    return s;
  }

 private:
  static String jsonEscape(const String& value) {
    String out;
    for (size_t i = 0; i < value.length(); i++) {
      char c = value[i];
      if (c == '"' || c == '\\') out += '\\';
      out += c;
    }
    return out;
  }

  bool connected_ = false;
  bool ap_ = false;
  bool configured_ = false;
  uint32_t started_ = 0;
  String ip_;
  String ssid_;
  String key_;
};
