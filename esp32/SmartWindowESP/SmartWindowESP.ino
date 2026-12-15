/*
  Smart Window - ESP32
  Servo na GPIO18 otvara i zatvara prozor, servo na GPIO19 je brava.
  Senzori: kiša (GPIO34), svjetlost (GPIO35), DHT22 (GPIO4).
  Kad senzor osjeti kišu, prozor se odmah zatvara.
  Biblioteke: ESP32Servo, DHT sensor library (Adafruit), Adafruit Unified Sensor
  Board: ESP32 Dev Module, Serial Monitor 115200
*/
#include <WiFi.h>
#include <HTTPClient.h>
#include <ESP32Servo.h>
#include <DHT.h>

// podešavanja
// WiFi mreže, koristi se prva koja je u dometu. Uz svaku ide IP laptopa u toj mreži (ipconfig).
struct Net { const char* ssid; const char* pass; const char* server; };
#include "secrets.h"   // NETS[] i API_KEY, vidi secrets.example.h
const int NET_COUNT = sizeof(NETS) / sizeof(NETS[0]);
String serverUrl = "";                         // postavlja se kad se spoji na mrežu
const int   WINDOW_ID = 1;                     // id prozora iz baze

const int SERVO_PIN    = 18;
const int ANGLE_CLOSED = 0;                    
const int ANGLE_OPEN   = 90;

const int LOCK_PIN            = 19;            // servo brave (rezu)
const int LOCK_ANGLE_UNLOCKED = 0;             
const int LOCK_ANGLE_LOCKED   = 90;

const int RAIN_PIN      = 34;                  // AO pin senzora kise (samo 3.3 V!)
const int RAIN_DRY_RAW  = 4095;                // ocitanje kad je senzor suh  
const int RAIN_WET_RAW  = 1200;                // ocitanje kad je pokvasen   
const int RAIN_THRESHOLD = 20;                 // % od kojeg se smatra da pada kisa (isto kao na serveru)

// DHT22 (3 pina): OUT -> GPIO4, + -> 3.3 V, - -> GND
const int DHT_PIN = 4;
#define DHT_TYPE DHT22                         // DHT22 (AM2302), modul sa 3 pina

// LDR modul, samo digitalni izlaz DO -> GPIO35 (prag se podešava potenciometrom na modulu)
const int  LIGHT_PIN = 35;
const bool LIGHT_LOW_IS_BRIGHT = true;         // DO je LOW kad je svijetlo; ako je obrnuto, stavi false

Servo servo;
Servo lockServo;
DHT dht(DHT_PIN, DHT_TYPE);
float lastTemp = NAN, lastHum = NAN;
unsigned long lastDht = 0;
int currentAngle = -1;       // -1 = nepoznato (prvo pomjeranje ide direktno)
int lockAngle = -1;
bool serverOpen = false;     // zeljeno stanje sa servera
bool serverLocked = false;

float lastSentRain = -100;
bool  lastSentWet = false;
unsigned long lastSend = 0, lastPoll = 0, lastWifiTry = 0;

// servo se pomjera polako, u koracima; nema detach jer bi servo svaki put trznuo
void moveServo(Servo& sv, int& cur, int target) {
  if (target == cur) return;
  int step = target > cur ? 2 : -2;
  for (int a = cur; a != target; a += step) {
    if ((step > 0 && a > target) || (step < 0 && a < target)) break;
    sv.write(a);
    delay(15);
  }
  sv.write(target);
  delay(300);
  cur = target;
}

void moveTo(int target) {
  // prozor se nikad ne pomjera dok je brava zakljucana
  if (lockAngle == LOCK_ANGLE_LOCKED && target != ANGLE_CLOSED) return;
  moveServo(servo, currentAngle, target);
}

void moveLock(bool locked) {
  moveServo(lockServo, lockAngle, locked ? LOCK_ANGLE_LOCKED : LOCK_ANGLE_UNLOCKED);
}

float readRainPercent(int* rawOut) {
  long sum = 0;
  for (int i = 0; i < 10; i++) { sum += analogRead(RAIN_PIN); delay(2); }
  int raw = sum / 10;
  if (rawOut) *rawOut = raw;
  float p = (float)(RAIN_DRY_RAW - raw) * 100.0 / (RAIN_DRY_RAW - RAIN_WET_RAW);
  return constrain(p, 0.0, 100.0);
}

void connectWifi() {
  if (WiFi.status() == WL_CONNECTED) return;
  if (millis() - lastWifiTry < 12000 && lastWifiTry != 0) return;
  lastWifiTry = millis();

  WiFi.mode(WIFI_STA);
  Serial.println("WiFi: trazim poznate mreze...");
  int found = WiFi.scanNetworks();
  int pick = -1;
  for (int i = 0; i < NET_COUNT && pick < 0; i++)
    for (int j = 0; j < found; j++)
      if (WiFi.SSID(j) == NETS[i].ssid) { pick = i; break; }
  WiFi.scanDelete();
  if (pick < 0) { Serial.println("WiFi: nijedna poznata mreza nije u dometu"); return; }

  Serial.printf("WiFi: spajam se na %s...\n", NETS[pick].ssid);
  WiFi.begin(NETS[pick].ssid, NETS[pick].pass);
  unsigned long t0 = millis();
  while (WiFi.status() != WL_CONNECTED && millis() - t0 < 10000) delay(250);
  if (WiFi.status() == WL_CONNECTED) {
    serverUrl = NETS[pick].server;
    Serial.printf("WiFi: spojen, server %s\n", serverUrl.c_str());
  }
}

float readLightPercent(int* rawOut) {
  int d = digitalRead(LIGHT_PIN);
  if (rawOut) *rawOut = d;
  bool bright = LIGHT_LOW_IS_BRIGHT ? (d == LOW) : (d == HIGH);
  return bright ? 100.0 : 0.0;
}

void readDht() {
  float t = dht.readTemperature();
  float h = dht.readHumidity();
  if (isnan(t) || isnan(h)) {
    Serial.println("DHT: ocitanje nije uspjelo (provjeri spoj)");
    return;                                   // zadrzi zadnje dobro ocitanje
  }
  lastTemp = t;
  lastHum = h;
}

bool sendReadings(float rain, float light) {
  if (WiFi.status() != WL_CONNECTED) return false;
  HTTPClient http;
  http.setTimeout(4000);
  http.begin(serverUrl + "/api/device/readings");
  http.addHeader("Content-Type", "application/json");
  http.addHeader("X-Api-Key", API_KEY);
  String body = "{\"windowId\":" + String(WINDOW_ID) +
                ",\"rain\":" + String(rain, 0) +
                ",\"light\":" + String(light, 0);
  if (!isnan(lastTemp)) body += ",\"temperature\":" + String(lastTemp, 1);
  if (!isnan(lastHum))  body += ",\"humidity\":" + String(lastHum, 0);
  body += "}";
  int code = http.POST(body);
  http.end();
  Serial.printf("POST %s -> HTTP %d\n", body.c_str(), code);
  return code == 200;
}

bool fetchState() {
  if (WiFi.status() != WL_CONNECTED) return false;
  HTTPClient http;
  http.setTimeout(4000);
  http.begin(serverUrl + "/api/device/state?windowId=" + String(WINDOW_ID));
  http.addHeader("X-Api-Key", API_KEY);
  int code = http.GET();
  if (code != 200) {
    Serial.printf("GET state -> HTTP %d\n", code);
    http.end();
    return false;
  }
  String s = http.getString();
  http.end();
  serverOpen   = s.indexOf("\"open\":true") >= 0;
  serverLocked = s.indexOf("\"locked\":true") >= 0;
  return true;
}

void setup() {
  Serial.begin(115200);
  delay(500);
  analogReadResolution(12);
  analogSetPinAttenuation(RAIN_PIN, ADC_11db);
  pinMode(LIGHT_PIN, INPUT);
  dht.begin();
  ESP32PWM::allocateTimer(0);
  ESP32PWM::allocateTimer(1);
  servo.setPeriodHertz(50);
  servo.attach(SERVO_PIN, 500, 2400);
  servo.write(ANGLE_CLOSED);        // pri paljenju pretpostavljamo da je prozor zatvoren
  currentAngle = ANGLE_CLOSED;
  lockServo.setPeriodHertz(50);
  lockServo.attach(LOCK_PIN, 500, 2400);
  lockServo.write(LOCK_ANGLE_UNLOCKED);   // do prve poruke servera pretpostavljamo da je otkljucano
  lockAngle = LOCK_ANGLE_UNLOCKED;
  delay(500);
  connectWifi();
}

void loop() {
  connectWifi();
  unsigned long now = millis();

  // senzori
  int raw;
  float rain = readRainPercent(&raw);
  bool wet = rain >= RAIN_THRESHOLD;
  int lightRaw;
  float light = readLightPercent(&lightRaw);

  // DHT citamo najvise svakih 5 s (senzor je spor)
  if (now - lastDht >= 5000 || lastDht == 0) {
    lastDht = now;
    readDht();
  }

  // pri kisi odmah zatvori (ne cekaj server)
  if (wet && currentAngle != ANGLE_CLOSED) {
    Serial.println("KISA! zatvaram prozor.");
    moveTo(ANGLE_CLOSED);
  }

  // salji kad se promijeni stanje (suho/mokro), jace promijeni ili svakih 30 s
  bool changed = (wet != lastSentWet) || fabs(rain - lastSentRain) >= 10;
  if (changed || now - lastSend >= 30000 || lastSend == 0) {
    if (sendReadings(rain, light)) {
      lastSentRain = rain;
      lastSentWet = wet;
      lastSend = now;
    } else if (changed) {
      lastSend = now - 25000;   // pokusaj ponovo za ~5 s
    }
    Serial.printf("kisa raw=%d (%.0f%%) %s | svjetlo raw=%d (%.0f%%) | T=%.1f H=%.0f\n",
                  raw, rain, wet ? "MOKRO" : "suho", lightRaw, light, lastTemp, lastHum);
  }

  // stanje sa servera -> servo
  if (now - lastPoll >= 2000 || lastPoll == 0) {
    lastPoll = now;
    if (fetchState()) {
      if (serverLocked) {
        // zakljucavanje: prvo zatvori prozor, pa tek onda zakljucaj
        moveTo(ANGLE_CLOSED);
        if (currentAngle == ANGLE_CLOSED && lockAngle != LOCK_ANGLE_LOCKED) {
          Serial.println("Zakljucavam prozor.");
          moveLock(true);
        }
      } else {
        // otkljucavanje: prvo otkljucaj, pa tek onda pomjeraj prozor
        if (lockAngle != LOCK_ANGLE_UNLOCKED) {
          Serial.println("Otkljucavam prozor.");
          moveLock(false);
        }
        bool wantOpen = serverOpen && !wet;   // kisa uvijek ima prednost
        moveTo(wantOpen ? ANGLE_OPEN : ANGLE_CLOSED);
      }
    }
  }

  delay(100);
}
