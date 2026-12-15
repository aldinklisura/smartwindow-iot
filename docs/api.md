# API rute

Sve rute su u `server/Program.cs`. Oznaka **prijava** znači da treba kolačić prijavljenog korisnika, a **ključ** da treba zaglavlje `X-Api-Key` (koristi ga samo ESP32). Svaki korisnik vidi i mijenja samo svoje prozore.

## Uređaj (ESP32)

| Metoda | Ruta | Zaštita | Šta radi |
|---|---|---|---|
| POST | `/api/device/readings` | ključ | ESP32 šalje očitanja: `{ windowId, temperature, humidity, light, rain }` |
| GET | `/api/device/state?windowId=1` | ključ | ESP32 pita stanje: vraća `{ open, locked }` |

## Račun

| Metoda | Ruta | Zaštita | Šta radi |
|---|---|---|---|
| POST | `/api/register` | otvoreno | Registracija (email, lozinka od najmanje 8 znakova) |
| POST | `/api/login` | otvoreno | Prijava, server postavlja kolačić |
| POST | `/api/logout` | otvoreno | Odjava |
| GET | `/api/me` | prijava | Podaci o prijavljenom korisniku |
| POST | `/api/password` | prijava | Promjena lozinke |
| GET, PUT | `/api/settings` | prijava | Postavke (format vremena, prag vjetra, čuvanje historije) |

## Prozori

| Metoda | Ruta | Zaštita | Šta radi |
|---|---|---|---|
| GET | `/api/windows` | prijava | Lista prozora sa stanjem i zadnjim očitanjima |
| POST | `/api/windows` | prijava | Dodavanje prozora |
| PUT | `/api/windows/{id}` | prijava | Izmjena naziva i prostorije |
| DELETE | `/api/windows/{id}` | prijava | Brisanje prozora |
| POST | `/api/windows/{id}/command` | prijava | Komanda: `open`, `close`, `lock`, `unlock` |
| GET | `/api/windows/{id}/log` | prijava | Historija događaja prozora |
| DELETE | `/api/windows/{id}/log` | prijava | Brisanje historije prozora |
| GET | `/api/windows/{id}/stats?range=24h` | prijava | Statistika (`24h`, `7d` ili `30d`) |
| DELETE | `/api/windows/{id}/readings` | prijava | Brisanje očitanja senzora |
| POST | `/api/windows/{id}/seed-demo` | prijava | Generiše probna očitanja (za testiranje bez uređaja) |
| GET, DELETE | `/api/log` | prijava | Zadnji događaji svih prozora, brisanje |

## Rasporedi

| Metoda | Ruta | Zaštita | Šta radi |
|---|---|---|---|
| GET, POST | `/api/windows/{id}/schedules` | prijava | Lista i dodavanje rasporeda (najviše 10 po prozoru) |
| POST | `/api/schedules/{id}/toggle` | prijava | Uključi ili isključi raspored |
| DELETE | `/api/schedules/{id}` | prijava | Brisanje rasporeda |

## Obavještenja

| Metoda | Ruta | Zaštita | Šta radi |
|---|---|---|---|
| GET | `/api/notifications` | prijava | Lista obavještenja |
| POST | `/api/notifications/read` | prijava | Označi kao pročitano |
| DELETE | `/api/notifications` | prijava | Brisanje obavještenja |

## Vrijeme i lokacija

| Metoda | Ruta | Zaštita | Šta radi |
|---|---|---|---|
| GET | `/api/weather` | prijava | Vrijeme na lokaciji korisnika (Open-Meteo) |
| GET | `/api/geocode?q=Mostar` | prijava | Pretraga lokacije (Nominatim / OpenStreetMap) |
| GET, POST | `/api/location` | prijava | Čitanje i spremanje lokacije kuće |

## Testni režim i ostalo

| Metoda | Ruta | Zaštita | Šta radi |
|---|---|---|---|
| GET | `/api/sim` | prijava | Stanje testnog režima |
| POST | `/api/sim/start`, `/api/sim/stop` | prijava | Ubrzani sat uključen ili isključen |
| POST | `/api/sim/weather` | prijava | Simulirana kiša i vjetar |
| GET | `/api/tunnel` | prijava | Adresa javnog linka (Cloudflare Tunnel) |

Testni režim se isključuje u `appsettings.json` sa `"Simulation": { "Enabled": false }`.

## Stranice

`/` preusmjerava na `/dashboard` (prijavljen) ili `/login.html`. Zaštićene stranice su `/dashboard`, `/manage`, `/stats` i `/settings`.
