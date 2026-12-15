const int LED = 2;   // ugrađena LED na većini ploča

void setup() {
  Serial.begin(115200);
  pinMode(LED, OUTPUT);
  Serial.println("ESP32 radi!");
}

void loop() {
  digitalWrite(LED, HIGH);
  Serial.println("LED upaljen");
  delay(500);
  digitalWrite(LED, LOW);
  Serial.println("LED ugasen");
  delay(500);
}