# Smart Window: komponente, pinovi i opis rada

## 1. Šta je Smart Window

Smart Window je IoT sistem koji upravlja prozorom preko web aplikacije. Prozor otvara i zatvara servo motor na maketi, a senzori mjere kišu, temperaturu, vlažnost i svjetlost. Najvažnije pravilo sistema: **samo senzor kiše na prozoru** može zatvoriti prozor ili spriječiti njegovo otvaranje. Podaci s interneta (prognoza, vjetar) služe samo za prikaz i obavještenja.

Sistem ima tri dijela: ESP32 s maketom (uređaj), ASP.NET Core server i SQL Server Express baza, te web aplikacija u pregledniku.

## 2. Komponente i pinovi

### 2.1 Spisak komponenti i spoj na ESP32

| **Komponenta** | **Pin na komponenti → ESP32** | **GPIO** | **Uloga** |
|---|---|---|---|
| **ESP32 WROOM (CP2102)** | USB kabl na laptop (napajanje i programiranje)<br>Board: ESP32 Dev Module, 115200 | – | Mikrokontroler s WiFi vezom, izvršava program i komunicira sa serverom. |
| **Servo prozora** | Signal → GPIO18<br>VCC → 5 V<br>GND → GND | GPIO18 | Otvara (90°) i zatvara (0°) krilo prozora. |
| **Servo brave** | Signal → GPIO19<br>VCC → 5 V<br>GND → GND | GPIO19 | Simulira zaključavanje: 90° = zaključano, 0° = otključano. |
| **Senzor kiše** (modul) | AO → GPIO34<br>VCC → 3,3 V<br>GND → GND | GPIO34 | Analogno očitanje mokro/suho. Samo 3,3 V, da se ne ošteti ulaz ESP32. |
| **DHT22** (modul, 3 pina) | OUT → GPIO4<br>+ → 3,3 V<br>− → GND | GPIO4 | Temperatura (°C) i vlažnost zraka (%). |
| **Senzor svjetlosti** (LDR modul) | DO → GPIO35<br>VCC → 3,3 V<br>GND → GND | GPIO35 | Samo digitalni izlaz: svijetlo ili tamno. Prag se podešava plavim potenciometrom. |

Svi GND pinovi moraju biti spojeni zajedno. Ako se servoi ili ESP32 resetuju dok se servo kreće, servoe treba napajati iz zasebnog izvora od 5 V (uz zajednički GND), jer USB ne daje dovoljno struje.

### 2.2 Sažetak GPIO pinova

| **GPIO** | **Funkcija** | **Smjer** | **Vrsta signala** |
|---|---|---|---|
| 4 | DHT22 (temperatura, vlažnost) | ulaz | digitalni, jedna žica |
| 18 | Servo prozora | izlaz | PWM, 50 Hz |
| 19 | Servo brave | izlaz | PWM, 50 Hz |
| 34 | Senzor kiše (AO) | ulaz | analogni, ADC 12 bita (0–4095) |
| 35 | Senzor svjetlosti (DO) | ulaz | digitalni (0 ili 1) |

Pinovi 34 i 35 su samo ulazni, pa su prikladni za senzore. Pinovi su definisani konstantama na vrhu skeča `SmartWindowESP.ino`, pa se mogu promijeniti na jednom mjestu.

## 3. Kako sistem radi

### 3.1 Arhitektura

| **Sloj** | **Tehnologija** | **Zadatak** |
|---|---|---|
| Uređaj | ESP32, Arduino IDE (C++), biblioteke ESP32Servo i DHT | Čita senzore, pokreće servoe, šalje očitanja i pita server kakvo stanje prozor treba imati. |
| Server | ASP.NET Core 8 (minimal API), C#, Entity Framework Core | Prijava i registracija, komande prozora, rasporedi, automatika, statistika, API za ESP32. |
| Baza | SQL Server Express (SSMS za pregled) | Trajno čuva korisnike, prozore, događaje, rasporede, obavještenja i očitanja senzora. |
| Web aplikacija | HTML, CSS i JavaScript bez okvira | Prikaz prozora i senzora, upravljanje, statistika, postavke. |

ESP32 i preglednik nikad ne komuniciraju direktno. Oba razgovaraju sa serverom, a **baza je jedino mjesto istine** o tome da li je prozor otvoren ili zaključan.

### 3.2 Baza podataka

Baza se zove SmartWindow i pravi se iz C# klasa pomoću EF Core migracija (Code First). Lozinke se ne čuvaju kao tekst, nego kao BCrypt hash.

| **Tabela** | **Šta čuva** |
|---|---|
| Users | Email (jedinstven), hash lozinke, lokacija kuće (naziv, širina, dužina), format vremena, prag vjetra, postavke čuvanja historije. |
| Windows | Prozori korisnika: naziv („Prozor 1“), prostorija, da li je otvoren, da li je zaključan. |
| WindowLogs | Historija događaja: radnja (otvori, zatvori, zaključaj, otključaj), izvor (aplikacija, raspored, kiša) i vrijeme. |
| Schedules | Rasporedi otvaranja: vrijeme otvaranja i zatvaranja, dani u sedmici (bit-maska), uključen/isključen, oznaka „već izvršeno danas“. |
| Notifications | Obavještenja korisniku (npr. jak vjetar), s oznakom pročitano. |
| SensorReadings | Očitanja ESP32: temperatura, vlažnost, svjetlost, kiša i vrijeme. Indeksirano po prozoru i vremenu radi brzih grafikona. |

Svaki korisnik vidi samo svoje prozore. Server uz svaku komandu provjerava da prozor pripada prijavljenom korisniku. Stara očitanja senzora brišu se nakon 35 dana, a događaji prema postavci korisnika (30, 90, 180 ili 365 dana, te najviše 100 do 1000 po prozoru).

### 3.3 Server

**Prijava.** Registracija provjerava email i lozinku (najmanje 8 znakova), a lozinka se sprema kao BCrypt hash. Nakon prijave server izdaje kolačić (HttpOnly, 8 sati, produžava se aktivnošću). Stranice aplikacije su u zaštićenom folderu i ne otvaraju se bez prijave, a neprijavljeni korisnik se preusmjerava na login.

**API.** Aplikacija i ESP32 koriste isti server, ali različite putanje:

| **Grupa** | **Primjeri i značenje** |
|---|---|
| Račun | /api/register, /api/login, /api/logout, /api/me, /api/password |
| Prozori | /api/windows (lista, dodavanje, izmjena, brisanje) i /api/windows/{id}/command (open, close, lock, unlock) |
| Rasporedi | /api/windows/{id}/schedules, uključivanje i brisanje rasporeda (najviše 10 po prozoru) |
| Događaji i obavještenja | /api/log, /api/notifications |
| Vrijeme i lokacija | /api/weather (Open-Meteo), /api/geocode (OpenStreetMap), /api/location |
| Statistika | /api/windows/{id}/stats?range=24h, 7d ili 30d |
| Postavke i testni režim | /api/settings, /api/sim (simulacija sata, kiše i vjetra) |
| Uređaj (ESP32) | POST /api/device/readings i GET /api/device/state, zaštićeno API ključem u zaglavlju X-Api-Key |

**Pravila komandi.** Prozor se ne može otvoriti ako je zaključan, već otvoren ili ako senzor detektuje kišu. Zaključati se može samo zatvoren prozor. Svaka komanda se upisuje u historiju događaja s izvorom „aplikacija“.

**Pozadinski procesi.** Uz zahtjeve iz preglednika, server ima tri procesa koji rade sami:

| **Proces** | **Period** | **Šta radi** |
|---|---|---|
| WeatherWorker | svakih 5 s | Ako senzor (ili simulirana kiša) javi kišu, zatvara otvorene prozore i upisuje događaj s izvorom „kiša“. Šalje obavještenje kad udari vjetra prijeđu prag, uz preporuku da se prozor zatvori. Internet prognoza se osvježava svakih 10 minuta. |
| ScheduleWorker | svakih 20 s | Otvara i zatvara prozore po rasporedu: jednom dnevno, samo u zadanim danima. Zaključan prozor preskače. Pri kiši čeka i pokušava ponovo dok traje interval. |
| LogCleanupWorker | svakih sat vremena | Briše stare događaje i stara očitanja prema postavkama čuvanja. |

**Kiša.** Prozor se smatra mokrim ako je zadnje očitanje senzora (staro najviše 2 minute) 20 % ili više. Prognoza s interneta namjerno ne utiče na prozor, jer prozor može biti natkriven pa kiša ga ne kvasi.

**Testni režim.** Za demonstraciju se sat može ubrzati (60, 360 ili 3600 puta) i uključiti simulirana kiša ili vjetar. Tako se raspored od 24 sata može pokazati za nekoliko sekundi. Režim vrijedi za cijeli server i gasi se jednim dugmetom.

### 3.4 ESP32 – šta radi program

**Pri paljenju** ESP32 postavlja oba servoa (prozor zatvoren, brava otključana), pa traži poznatu WiFi mrežu. U fajlu `secrets.h` (vidi `secrets.example.h`) je tabela WiFi mreža i ESP32 bira prvu koja je u dometu. Uz svaku mrežu je upisan IP računara sa serverom u toj mreži.

**U petlji** ESP32 stalno radi sljedeće:

- **Čita senzore.** Kiša je prosjek 10 očitanja pretvoren u postotke (suho 4095, mokro 1200, prag 20 %). Svjetlost se čita digitalno, a DHT22 najviše svakih 5 sekundi jer je spor.
- **Zatvara prozor odmah pri kiši**, bez čekanja servera. To radi i ako je server nedostupan.
- **Šalje očitanja serveru** (HTTP POST, JSON) svakih 30 sekundi, a odmah kad se kiša promijeni iz suhog u mokro ili se vrijednost promijeni za 10 % i više.
- **Pita server za stanje** svaka 2 sekunde (HTTP GET) i dobije: otvoren (da/ne), zaključan (da/ne).
- **Pokreće servoe** prema odgovoru. Servo se pomjera polako, u koracima od 2°, i ostaje stalno spojen da ne trzne.

**Redoslijed sa bravom.** Pri zaključavanju ESP32 prvo zatvori prozor, pa tek onda zaključa. Pri otključavanju prvo otključa, pa tek onda pomjera prozor. Dok je brava zaključana, program ne dozvoljava pomjeranje prozora ni iz koda.

### 3.5 Primjeri toka podataka

| **Situacija** | **Korak po korak** |
|---|---|
| Korisnik pritisne „Otvori“ | 1. Preglednik šalje komandu serveru.<br>2. Server provjeri (nije zaključan, ne pada kiša) i u bazi postavi IsOpen = true, uz zapis u historiju.<br>3. ESP32 pri sljedećem upitu (do 2 s) dobije open:true.<br>4. Servo na GPIO18 ide na 90°. Dashboard osvježava prikaz svake 2 s. |
| Počne kiša | 1. Senzor na GPIO34 pokaže 20 % ili više.<br>2. ESP32 odmah zatvara prozor i šalje očitanje.<br>3. Server (WeatherWorker) upisuje zatvaranje s izvorom „kiša“ i u bazi postavlja IsOpen = false.<br>4. Dok kiša traje, otvaranje je blokirano u aplikaciji i po rasporedu. |
| Raspored 06:00–08:00 | 1. ScheduleWorker u 06:00 otvara prozor (ako nije zaključan i ne pada kiša).<br>2. Do 08:00 prozor je otvoren, a u 08:00 se zatvara.<br>3. Oba događaja se upisuju s izvorom „raspored“. |
| Korisnik zaključa prozor | 1. Mora biti zatvoren, a server postavlja IsLocked = true.<br>2. ESP32 dobije locked:true i servo na GPIO19 ide na 90°.<br>3. Otvaranje je blokirano dok se ne otključa. |
| Jak vjetar | 1. WeatherWorker uzima prognozu za lokaciju kuće.<br>2. Ako udari vjetra prijeđu prag, a neki prozor je otvoren, korisnik dobije obavještenje (zvonce i skočno obavještenje preglednika). Prozor se ne zatvara sam. |

### 3.6 Stranice web aplikacije

| **Stranica** | **Šta nudi** |
|---|---|
| Prijava i registracija | Pristup računu. Registracija traži ispravan email i lozinku od najmanje 8 znakova. |
| Početna | Kartice prozora sa stanjem i senzorima (temperatura, vlažnost, kiša suho/mokro, svjetlost), dugmad za otvaranje, zatvaranje i zaključavanje, zadnji događaji. U bočnoj traci su vrijeme na lokaciji (s interneta), lokacija kuće, testni režim i javni link. |
| Upravljanje prozorima | Dodavanje, preimenovanje i brisanje prozora, zajedničke radnje, rasporedi po danima i historija svakog prozora. |
| Statistika | Grafikoni temperature, vlažnosti, svjetlosti i kiše za 24 sata, 7 ili 30 dana, te broj otvaranja, vrijeme otvorenosti i uzroci događaja. |
| Postavke | Format vremena, prag vjetra, čuvanje historije, lokacija, obavještenja preglednika i promjena lozinke. |

### 3.7 Pokretanje i pristup

- Server se pokreće sa `server/start.bat` na portu 5131 i sluša na svim mrežnim adresama laptopa.
- Laptop i ESP32 moraju biti u istoj WiFi mreži (hotspot telefona ili kućna). Windows mrežu mora označiti kao „Private“, inače blokira dolazne veze.
- Za pristup izvana `start.bat` pokreće i Cloudflare Tunnel. Javni link se prikazuje u bočnoj traci početne stranice (dugme Kopiraj). Link se mijenja pri svakom pokretanju, a vrijedi dok laptop i server rade.

## 4. Zašto je tako urađeno

| **Pitanje** | **Odgovor** |
|---|---|
| Zašto kišu mjeri senzor, a ne internet? | Prognoza vrijedi za cijelo mjesto, a prozor može biti natkriven. Senzor mjeri ono što se stvarno događa na prozoru. |
| Šta ako server padne ili nema interneta? | ESP32 i dalje čita senzor kiše i lokalno zatvara prozor. Samo komande iz aplikacije i očitanja čekaju vezu. |
| Kako se štiti pristup? | Lozinke su BCrypt hash, prijava ide preko kolačića, svaki korisnik vidi samo svoje prozore, a ESP32 se predstavlja API ključem. |
| Zašto ESP32 pita server, a ne server ESP32? | ESP32 je iza WiFi mreže bez javne adrese. Jednostavnije je da on šalje upit nego da prima veze. |
| Kako se testira raspored od cijelog dana? | Testni režim ubrza sat do 3600 puta, pa se 24 sata prođe za 24 sekunde. Kiša i vjetar se mogu simulirati prekidačem. |
| Šta se bilježi u bazu? | Korisnici, prozori, historija događaja, rasporedi, obavještenja i očitanja senzora, uz automatsko brisanje starih podataka. |

## 5. Poznata ograničenja

- Senzor svjetlosti ima samo digitalni izlaz, pa je prikaz samo 0 % ili 100 %. Za pravu skalu treba analogni modul ili senzor kao BH1750.
- Upozorenje na vjetar je implementirano. Preporuke za zavjese pri visokoj temperaturi nisu.
- Servo ne vraća povratnu informaciju o poziciji, pa se stanje prozora pretpostavlja prema zadnjoj komandi. Pri paljenju ESP32 pretpostavlja da je prozor zatvoren.
- Brava je simulirana drugim servoom, a stvarnu zaštitu daje provjera na serveru.
- Komunikacija ESP32 i servera je običan HTTP u lokalnoj mreži, uz API ključ u zaglavlju. ESP32 pita server svake 2 sekunde, pa komanda kasni do 2 sekunde.
- U statistici postoji dugme za demo podatke, koje služi samo za testiranje bez uređaja.

## 6. Struktura repozitorija

| **Folder** | **Sadržaj** |
|---|---|
| `server/` | Web aplikacija: `Program.cs` (API), `Data.cs` (baza), radni procesi, `Migrations/`, `start.bat` |
| `server/Private/` | Zaštićene stranice: početna, upravljanje, statistika, postavke |
| `server/wwwroot/` | Javni dio: login i registracija, CSS, JavaScript i slike |
| `esp32/SmartWindowESP/` | Glavni program za ESP32 (`SmartWindowESP.ino`) i šablon `secrets.example.h` |
| `esp32/testovi/` | Probni skečevi (LED, WiFi, servo, senzor kiše) |
| `docs/` | Ovaj dokument, popis API ruta, dijagram stanja (FSM) i dijagram spajanja |
