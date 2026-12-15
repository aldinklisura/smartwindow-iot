#include <WiFi.h>
#include <HTTPClient.h>

const char* WIFI_SSID = "NAZIV_WIFI";
const char* WIFI_PASS = "LOZINKA";
const char* SERVER = "http://192.168.0.10:5131";     // IP računara iz ipconfig
const char* API_KEY = "ovdje-upisi-svoj-kljuc";        // isti kao Device:ApiKey u appsettings.json
const int WINDOW_ID = 1;                             // Id prozora iz baze

void spojiWiFi() {
  WiFi.mode(WIFI_STA);
  WiFi.begin(WIFI_SSID, WIFI_PASS);
  Serial.print("Spajam se na WiFi");
  while (WiFi.status() != WL_CONNECTED) {
    delay(500);
    Serial.print(".");
  }
  Serial.println();
  Serial.print("Spojeno. IP ESP32: ");
  Serial.println(WiFi.localIP());
}

bool posaljiOcitanje(float temp, float vlaga, float svjetlo, float kisa) {
  if (WiFi.status() != WL_CONNECTED) return false;

  HTTPClient http;
  http.begin(String(SERVER) + "/api/device/readings");
  http.addHeader("Content-Type", "application/json");
  http.addHeader("X-Api-Key", API_KEY);

  String body = "{\"windowId\":" + String(WINDOW_ID) +
                ",\"temperature\":" + String(temp, 1) +
                ",\"humidity\":" + String(vlaga, 1) +
                ",\"light\":" + String(svjetlo, 0) +
                ",\"rain\":" + String(kisa, 0) + "}";

  int code = http.POST(body);
  Serial.printf("POST -> HTTP %d\n", code);
  http.end();
  return code == 200;
}

void setup() {
  Serial.begin(115200);
  spojiWiFi();
}

void loop() {
  // lazne vrijednosti dok senzori nisu spojeni
  float temp = 22.0 + random(-10, 10) / 10.0;
  posaljiOcitanje(temp, 48, 70, 0);
  delay(10000);   // svakih 10 sekundi
}