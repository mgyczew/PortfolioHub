# Portfolio Hub

Portfolio Michała z kartami aplikacji hostowanych na Render.com. Przy wejściu na stronę hub wysyła żądania budzące skonfigurowane projekty; aplikacje otwierają się w osobnych kartach.

## Uruchomienie lokalne

Wymagany .NET 10 SDK.

```powershell
dotnet run
```

Adres lokalny zostanie wyświetlony w konsoli (domyślnie `http://localhost:5075`). Aplikacja odczytuje `projects.json` z katalogu projektu. Edycje pliku wymagają ponownego uruchomienia aplikacji.

### Docker

```powershell
docker build -t portfolio-hub .
docker run --rm -p 8080:8080 portfolio-hub
```

Następnie otwórz `http://localhost:8080`.

## Dodawanie projektu

Dodaj obiekt do tablicy w `projects.json`:

```json
{
  "id": "moj-projekt",
  "name": "Mój projekt",
  "description": "Krótki opis aplikacji.",
  "tech": [".NET", "JavaScript"],
  "url": "https://moja-aplikacja.onrender.com/",
  "repoUrl": "https://github.com/uzytkownik/repozytorium",
  "screenshot": "/img/moj-projekt.png",
  "enabled": true
}
```

`id` musi być unikalne; `url` musi być bezwzględnym adresem HTTP(S). `repoUrl` i `screenshot` są opcjonalne. Umieść zrzuty ekranu w `wwwroot/img`. Ustaw `enabled` na `false`, aby ukryć projekt i wyłączyć jego pingowanie bez usuwania konfiguracji.

## Wdrożenie na Render

1. Wypchnij repozytorium do GitHub.
2. W Render wybierz **New → Web Service**, połącz repozytorium i wybierz **Docker** jako środowisko.
3. Wskaż główny katalog repozytorium; Render zbuduje dostarczony `Dockerfile`.
4. Serwis nasłuchuje na porcie `8080`. Ustaw Health Check Path na `/healthz`.
5. Wdróż usługę. Po uruchomieniu sprawdź adres Render i skonfiguruj swoje linki GitHub/LinkedIn w `wwwroot/index.html`.

## Konfiguracja

Domyślne wartości można nadpisać standardowymi zmiennymi środowiskowymi ASP.NET Core:

- `Wake__TimeoutSeconds` — timeout żądania budzącego (domyślnie 90 sekund).
- `Wake__BackgroundIntervalMinutes` — odstęp między pingami w tle (domyślnie 10 minut).
- `Wake__ActiveWindowMinutes` — czas aktywności odwiedzających, w którym pingowanie w tle jest dozwolone (domyślnie 30 minut).
- `ASPNETCORE_HTTP_PORTS` — port nasłuchiwania (kontener domyślnie używa `8080`). Można go nadpisać zmienną `ASPNETCORE_URLS`.
- `Wake__Credentials__course-platform__Username` — login/e-mail aplikacji Course Platform.
- `Wake__Credentials__course-platform__Password` — hasło aplikacji Course Platform.
- `Wake__Credentials__escape-room__Username` — login/e-mail aplikacji Escape Room.
- `Wake__Credentials__escape-room__Password` — hasło aplikacji Escape Room.
- `Wake__Credentials__tender-ai__Username` — login formularzowy aplikacji Tender AI.
- `Wake__Credentials__tender-ai__Password` — hasło formularzowe aplikacji Tender AI.
- `Wake__Credentials__warehouse-optimizer__Username` — login aplikacji Warehouse Optimizer.
- `Wake__Credentials__warehouse-optimizer__Password` — hasło aplikacji Warehouse Optimizer.

Nie zapisuj danych logowania w `projects.json` ani w `appsettings.json`. Ustaw je jako tajne zmienne środowiskowe w Renderze lub lokalnie przed uruchomieniem aplikacji:

```powershell
$env:Wake__Credentials__escape-room__Username = "login"
$env:Wake__Credentials__escape-room__Password = "haslo"
$env:Wake__Credentials__tender-ai__Username = "login"
$env:Wake__Credentials__tender-ai__Password = "haslo"
$env:Wake__Credentials__warehouse-optimizer__Username = "login"
$env:Wake__Credentials__warehouse-optimizer__Password = "haslo"
dotnet run
```

Course Platform loguje się przez endpoint backendu `/api/auth/login` z polem `email`. Escape Room loguje się przez `/api/auth/login-identifier` z polem `identifier`. Tender AI i Warehouse Optimizer używają swoich formularzy logowania. Gdy login lub hasło nie jest skonfigurowane, status projektu będzie `Zaloguj się` zamiast `Błąd`; właściwy błąd pozostanie widoczny, gdy dane są wpisane, ale aplikacja odrzuci logowanie lub nie odpowie.

Pingowanie w tle rozpoczyna się dopiero po wejściu na stronę główną i trwa wyłącznie, gdy taki odwiedzający pojawił się w ostatnim oknie aktywności.

## Statystyki odwiedzin

Strona pokazuje liczbę unikalnych odwiedzających oraz łączną liczbę wejść. Lista jest grupowana według dat i dostępna również przez `GET /api/analytics`. Unikalna osoba jest rozpoznawana przez anonimowe, jednoroczne ciasteczko `portfolio_visitor`; adresy IP i dane osobowe nie są zapisywane.

Nie jest używana baza danych. Odwiedziny i statusy projektów są przechowywane wyłącznie w pamięci procesu i resetują się po restarcie aplikacji.
