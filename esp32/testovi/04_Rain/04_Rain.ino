const int RAIN_PIN = 34;

void setup() {
  Serial.begin(115200);
}

void loop() {
  Serial.println(analogRead(RAIN_PIN));
  delay(300);
}