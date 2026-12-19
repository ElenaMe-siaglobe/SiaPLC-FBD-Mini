/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
class SevenSegDecoder {
 public:
  void begin() {}
  void setValue(int value) { value_ = value; }
  void setDp(bool value) { dpIn_ = value; }
  void update(uint32_t) {
    static const uint8_t table[16] = {
      0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07,
      0x7F, 0x6F, 0x77, 0x7C, 0x39, 0x5E, 0x79, 0x71
    };
    uint8_t mask = table[value_ & 0x0F];
    a_ = (mask & 0x01) != 0; b_ = (mask & 0x02) != 0; c_ = (mask & 0x04) != 0;
    d_ = (mask & 0x08) != 0; e_ = (mask & 0x10) != 0; f_ = (mask & 0x20) != 0;
    g_ = (mask & 0x40) != 0; dp_ = dpIn_;
  }
  bool a() const { return a_; } bool b() const { return b_; } bool c() const { return c_; }
  bool d() const { return d_; } bool e() const { return e_; } bool f() const { return f_; }
  bool g() const { return g_; } bool dp() const { return dp_; }
 private:
  int value_ = 0;
  bool dpIn_ = false;
  bool a_=false,b_=false,c_=false,d_=false,e_=false,f_=false,g_=false,dp_=false;
};
