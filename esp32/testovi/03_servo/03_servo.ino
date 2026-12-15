#include <ESP32Servo.h>

const int SERVO_PIN = 18;
Servo servo;

void setup() {
  Serial.begin(115200);
  servo.setPeriodHertz(50);
  servo.attach(SERVO_PIN, 500, 2400);
  Serial.println("Upisi ugao 0-180 i pritisni Enter");
}

void loop() {
  if (Serial.available()) {
    String s = Serial.readStringUntil('\n');
    s.trim();
    if (s.length() > 0) {
      int ugao = s.toInt();
      if (ugao >= 0 && ugao <= 180) {
        servo.write(ugao);
        Serial.printf("Ugao: %d\n", ugao);
      }
    }
  }
}