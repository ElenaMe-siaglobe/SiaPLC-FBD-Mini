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
    // Все сохранённые данные Wi-Fi проходят через fbd-wifi, без второго скрытого NVS-кэша драйвера.
    WiFi.persistent(false);
    WiFi.mode(WIFI_STA);

    String ssid = FBD_WIFI_SSID;
    String pass = FBD_WIFI_PASS;
    credentialSource_ = ssid.length() > 0 ? "project" : "none";

    Preferences prefs;
    if (prefs.begin(FBD_WIFI_NS, false)) {
      const String storedSsid = prefs.isKey("ssid") ? prefs.getString("ssid", "") : String();
      const String storedPass = prefs.isKey("pass") ? prefs.getString("pass", "") : String();
      const String origin = prefs.isKey("origin") ? prefs.getString("origin", "") : String();

      if (origin == "user" && storedSsid.length() > 0) {
        // Явное переопределение, которое человек сохранил через wifi_setup.
        ssid = storedSsid;
        pass = storedPass;
        credentialSource_ = "user";
      } else if (origin == "project") {
        // Оставленный маркер миграции означает: старые байты в NVS игнорировать.
        const bool ssidRemoved = !prefs.isKey("ssid") || prefs.remove("ssid");
        const bool passRemoved = !prefs.isKey("pass") || prefs.remove("pass");
        if (ssidRemoved && passRemoved) prefs.remove("origin");
        credentialSource_ = ssid.length() > 0 ? "project" : "none";
      } else if (storedSsid.length() > 0) {
        const bool legacyProjectSeed =
            origin.length() == 0 && storedSsid == String(FBD_WIFI_SSID) &&
            storedPass == String(FBD_WIFI_PASS);
        if (legacyProjectSeed) {
          // Старая версия записывала private-default в ssid/pass без источника.
          // Убираем этот кэш; новый private-default всегда берётся из прошивки.
          const bool ssidRemoved = !prefs.isKey("ssid") || prefs.remove("ssid");
          const bool passRemoved = !prefs.isKey("pass") || prefs.remove("pass");
          if (!ssidRemoved || !passRemoved) {
            prefs.putString("origin", "project");
            Serial.println("Wi-Fi: legacy project seed ignored; cleanup will retry");
          } else {
            prefs.remove("origin");
            Serial.println("Wi-Fi: legacy project seed migrated");
          }
          credentialSource_ = ssid.length() > 0 ? "project" : "none";
        } else {
          // Старый wifi.save не писал origin: сохраняем такую сеть как user-override.
          ssid = storedSsid;
          pass = storedPass;
          credentialSource_ = "user";
          if (prefs.putString("origin", "user") > 0) {
            Serial.println("Wi-Fi: legacy user override migrated");
          } else {
            Serial.println("Wi-Fi: legacy override active; source marker not stored");
          }
        }
      } else if (origin == "user") {
        // Повреждённый пустой override не должен блокировать сеть проекта.
        prefs.remove("origin");
        prefs.remove("pass");
      }
      prefs.end();
    } else {
      // NVS недоступна — всё равно подключаемся к текущему private-default из прошивки.
      Serial.println("Wi-Fi: NVS unavailable; using project default in RAM");
    }

    ssid_ = ssid;
    configured_ = ssid_.length() > 0;
    if (configured_) {
      WiFi.begin(ssid.c_str(), pass.c_str());
    } else {
      Serial.println("Wi-Fi: no project STA network; reserve AP remains available");
    }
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

    if (!ap_ && now - started_ > fallbackMs_) {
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
  uint32_t fallbackMs() const { return fallbackMs_; }
  void setFallbackMs(uint32_t value) {
    fallbackMs_ = value < 1000UL ? 1000UL : (value > 120000UL ? 120000UL : value);
  }
  String ip() const { return ip_; }
  String apSsid() const { return String(FBD_WIFI_AP_SSID); }

  // Состояние для панели под ключом блока: имя резервной точки доступа,
  // сохранённая домашняя сеть и текущее подключение.
  String statusJson() const {
    String s = "{";
    s += "\"apSsid\":\"" + jsonEscape(String(FBD_WIFI_AP_SSID)) + "\",";
    s += "\"ssid\":\"" + jsonEscape(ssid_) + "\",";
    s += "\"configured\":" + String(configured_ ? "true" : "false") + ",";
    s += "\"source\":\"" + jsonEscape(credentialSource_) + "\",";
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
  uint32_t fallbackMs_ = 15000UL;
  String ip_;
  String ssid_;
  String key_;
  String credentialSource_ = "none";
};
