# Smart Window (IoT)

Pametni prozor s web aplikacijom: ESP32 pomjera maketu prozora, a server sprema podatke u bazu. Fakultetski projekat iz predmeta *Dizajn i razvoj Internet of Things projekata* (FIT Mostar).

*Smart window controlled from a web app: ESP32 + servo motors, rain / light / temperature sensors, ASP.NET Core 8 and SQL Server.*

## Šta radi

- Registracija i prijava korisnika (lozinke se spremaju kao BCrypt hash).
- Otvaranje, zatvaranje i zaključavanje prozora iz web aplikacije, uz historiju događaja u bazi.
- Raspored (schedule): automatsko otvaranje i zatvaranje u zadano vrijeme.
- Senzor kiše na prozoru zatvara prozor čim osjeti kišu, bez čekanja servera.
- Očitanja temperature, vlage i svjetlosti na stranici sa statistikom.
- Vanjsko vrijeme (temperatura, vjetar, padavine) preko Open-Meteo API-ja. Vjetar šalje samo obavijest, a prozor zatvara isključivo senzor kiše.
- Lokacija se traži preko Nominatim (OpenStreetMap) geocodinga.
- Simulacija vremena i sata za testiranje bez hardvera.

## Hardver

| Dio | Pin |
|---|---|
| ESP32 (WROOM, CP2102) | |
| Servo, krilo prozora | GPIO18 |
| Servo, brava | GPIO19 |
| Senzor kiše (analogni) | GPIO34 |
| Senzor svjetlosti (digitalni) | GPIO35 |
| DHT22 (temperatura i vlaga) | GPIO4 |

Dijagram spajanja je u `docs/smartwindow-iot.png`, a dijagram stanja (FSM) u `docs/SmartWindow FSM.png`. Detaljan opis komponenti, baze i rada sistema je u [docs/opis-sistema.md](docs/opis-sistema.md), a popis ruta u [docs/api.md](docs/api.md).

## Maketa

Prozor je od kartona, a senzori i servo motori su zalijepljeni unutra. ESP32 je na protoboardu pored makete.

<p>
  <img src="docs/img/maketa-pregled.jpg" alt="Maketa prozora sa senzorima i ESP32" width="32%">
  <img src="docs/img/maketa-pozadi.jpg" alt="Maketa gledana s druge strane" width="32%">
  <img src="docs/img/maketa-senzori.jpg" alt="Maketa u radu, na senzoru svijetli LED" width="32%">
</p>

## Struktura

```
server/    ASP.NET Core 8 aplikacija (API, baza, HTML/CSS/JS)
esp32/     Arduino kod za ESP32 i mali testni sketchevi
docs/      dijagrami i dokumentacija
```

## Pokretanje servera

Treba: .NET 8 SDK, SQL Server Express (instanca `SQLEXPRESS`).

1. U `server/` kopiraj `appsettings.Development.example.json` u `appsettings.Development.json` i upiši svoj API ključ i email (Nominatim traži kontakt u zaglavlju).
2. Napravi bazu (jednom):
   ```
   dotnet tool install --global dotnet-ef
   cd server
   dotnet ef database update
   ```
3. Pokreni `server/start.bat` ili `dotnet run --urls "http://0.0.0.0:5131"`, pa otvori http://localhost:5131 i registruj se.

Connection string je u `server/appsettings.json` (`Server=localhost\SQLEXPRESS`). `start.bat` pokreće i Cloudflare Tunnel (`cloudflared`) ako je instaliran, za javni link.

## ESP32

1. Arduino IDE, board *ESP32 Dev Module*, Serial Monitor 115200.
2. Biblioteke: ESP32Servo, DHT sensor library (Adafruit), Adafruit Unified Sensor.
3. U `esp32/SmartWindowESP/` kopiraj `secrets.example.h` u `secrets.h` i upiši WiFi mreže, IP računara sa serverom i isti API ključ kao na serveru.
4. Upload `SmartWindowESP.ino`.

ESP32 šalje očitanja na `POST /api/device/readings` i svake 2 sekunde pita `GET /api/device/state` šta prozor treba da radi. Oba poziva nose zaglavlje `X-Api-Key`.

## Poznata ograničenja

Komunikacija je preko HTTP-a bez šifriranja (ne HTTPS), nema MQTT-a, a svjetlosni senzor je samo digitalni. Servo nema povratnu informaciju o poziciji.

Autor: Aldin Klisura
