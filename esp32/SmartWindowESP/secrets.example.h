// Kopiraj ovaj fajl u "secrets.h" (u istom folderu) i upisi svoje podatke.
// secrets.h je u .gitignore pa ne ide na GitHub.

// WiFi mreze: koristi se prva koja je u dometu.
// Treci podatak je adresa racunara na kojem radi server (ipconfig -> IPv4).
const Net NETS[] = {
  { "NAZIV_WIFI_1", "LOZINKA_1", "http://192.168.0.10:5131" },
  { "NAZIV_WIFI_2", "LOZINKA_2", "http://192.168.1.10:5131" },
};

// Isti kljuc kao Device:ApiKey u serveru (appsettings.Development.json)
const char* API_KEY = "ovdje-upisi-svoj-kljuc";
