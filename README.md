# Portfolio Hub

Portfolio Michała z kartami aplikacji hostowanych na Render.com. Projekty są budzone przy wejściu na stronę lub po kliknięciu przycisku budzenia; aplikacje otwierają się w osobnych kartach.

## Uruchomienie lokalne

Wymagany .NET 10 SDK.

```powershell
dotnet run
```

Uruchom testy przez `dotnet test PortfolioHub.slnx`.

Adres lokalny zostanie wyświetlony w konsoli (domyślnie `http://localhost:5075`). Aplikacja odczytuje `projects.json` z katalogu projektu. Edycje pliku wymagają ponownego uruchomienia aplikacji.

### Docker

```powershell
docker build -t portfolio-hub .
docker run --rm -p 8080:8080 portfolio-hub
```

Następnie otwórz `http://localhost:8080`.

Po każdym pushu na `master`, jeśli build i testy przejdą poprawnie, GitHub Actions publikuje obraz do GitHub Container Registry: `ghcr.io/mgyczew/portfoliohub`. Dostępne tagi: `latest` oraz skrót commita.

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
  "enabled": true,
  "wakeUrl": "https://moj-backend.onrender.com/"
}
```

`id` musi być unikalne; `url` musi być bezwzględnym adresem HTTP(S). `repoUrl`, `screenshot` i `wakeUrl` są opcjonalne. Dla publicznego repozytorium GitHub Hub automatycznie pobiera opis oraz listę języków z GitHub API; języki są wyświetlane jako technologie, a skonfigurowane wartości `description` i `tech` pozostają zapasowe, gdy repozytorium lub API nie udostępnia danych. Wynik jest cache'owany przez 6 godzin. `wakeUrl` to dodatkowy adres HTTPS do budzenia osobnego backendu przed frontendem (np. dla Course Platform). Umieść zrzuty ekranu w `wwwroot/img`. Ustaw `enabled` na `false`, aby ukryć projekt i wyłączyć jego budzenie bez usuwania konfiguracji.

## Wdrożenie na Render

1. Wypchnij repozytorium do GitHub.
2. W Render wybierz **New → Web Service**, połącz repozytorium i wybierz **Docker** jako środowisko.
3. Wskaż główny katalog repozytorium; Render zbuduje dostarczony `Dockerfile`.
4. Serwis nasłuchuje na porcie `8080`. Ustaw Health Check Path na `/healthz`.
5. Dodaj do usługi **Persistent Disk** z mount path `/var/data`. SQLite zapisuje statystyki w `/var/data/portfoliohub.db`; bez trwałego dysku plik bazy może zniknąć przy ponownym utworzeniu kontenera.
6. Wdróż usługę. Po uruchomieniu sprawdź adres Render i skonfiguruj swoje linki GitHub/LinkedIn w `wwwroot/index.html`.

## Konfiguracja

Domyślne wartości można nadpisać standardowymi zmiennymi środowiskowymi ASP.NET Core:

- `Wake__TimeoutSeconds` — timeout żądania budzącego (domyślnie 90 sekund).
- `ASPNETCORE_HTTP_PORTS` — port nasłuchiwania (kontener domyślnie używa `8080`). Można go nadpisać zmienną `ASPNETCORE_URLS`.
- `Data__DatabasePath` — ścieżka do pliku SQLite (domyślnie w Dockerze `/var/data/portfoliohub.db`; lokalnie `App_Data/portfoliohub.db`). Na Renderze ustaw dysk trwały zamontowany w `/var/data`.

### Nagłówki proxy i rate limiting na Renderze

`UseForwardedHeaders` działa przed rate limiterem, więc klucz limitu pochodzi z `RemoteIpAddress` ustalonego na podstawie `X-Forwarded-For`. Konfiguracja przetwarza jeden ostatni wpis nagłówka i nie ogranicza listy znanych proxy, ponieważ publiczny ruch do Render Web Service przechodzi przez load balancer Rendera, a port usługi nie jest bezpośrednio dostępny z Internetu ([dokumentacja Rendera](https://render.com/docs/web-services#port-binding)). Nie podajemy adresów ani liczby wewnętrznych proxy na chybił trafił.

Na `/healthz` w logach aplikacji tymczasowo zapisywane są adres połączenia transportowego, liczba wpisów `X-Forwarded-For` oraz adres klienta po przetworzeniu nagłówków. Po wdrożeniu wykonaj zwykłe żądanie do `/healthz`, zanotuj `X-Forwarded-For entries`, a następnie test z podrobionym nagłówkiem, np. `curl.exe -H "X-Forwarded-For: 198.51.100.77" https://<adres-uslugi>/healthz`. W obu wpisach `Forwarded-header diagnostics after processing` adres klienta musi pozostać Twoim rzeczywistym publicznym adresem, a nie `198.51.100.77`. Liczba wpisów zwykłego żądania pokaże liczbę hopów do zweryfikowania; skonfiguruj `ForwardLimit` tak, aby przetwarzał całą zaufaną ścieżkę, ale nie dodatkowe wartości dostarczone przez klienta. Po weryfikacji usuń tymczasowe logowanie z `/healthz`.

Subject SSO jest konfigurowany niezależnie dla każdego projektu przez `Wake__Sso__<id>__Username`; dla Course Platform domyślną wartością jest `TestUser`. Przy uruchamianiu projektu chronionego przez SSO Hub wyświetla animowany ekran przygotowywania połączenia, a potem automatycznie wysyła ticket.

- `Wake__Sso__course-platform__SharedSecret` oraz opcjonalnie `Wake__Sso__course-platform__Username` (domyślnie `TestUser`)
- `Wake__Sso__escape-room__SharedSecret` i `Wake__Sso__escape-room__Username` (domyślnie `TestUser`)
- `Wake__Sso__TextAnalyzerWithAI__SharedSecret` i `Wake__Sso__TextAnalyzerWithAI__Username` (domyślnie `TestUser`)
- `Wake__Sso__warehouse-optimizer__SharedSecret` i `Wake__Sso__warehouse-optimizer__Username` (domyślnie `TestUser`)
- `Wake__Sso__InvestorChat__SharedSecret` i opcjonalnie `Wake__Sso__InvestorChat__Username` (`TestUser`)

Nie zapisuj sekretów w `projects.json` ani `appsettings.json`. Używaj odrębnego, niskoprzywilejowanego konta `TestUser` w każdej aplikacji; hub nie tworzy kont i nie przechowuje haseł. Dla TextAnalyzerWithAI techniczne ID projektu i wartość `aud` pozostają `tender-ai`; klucz konfiguracji SSO to `TextAnalyzerWithAI`.

Hub budzi projekty po wejściu na stronę główną lub po kliknięciu „Obudź wszystkie” albo przycisku odświeżenia karty. Nie wykonuje cyklicznych żądań budzących. Przeglądarka odświeża zapisane statusy co minutę, maksymalnie przez 24 godziny od załadowania strony; samo pobieranie `/api/status` nie odpytuje ani nie budzi aplikacji. Status „Działa” zmienia się na „Nieznany”, gdy ostatnie sprawdzenie jest starsze niż 15 minut; w trakcie sprawdzania status „Budzi się” pozostaje bez zmian.

## Jednorazowe logowanie SSO do projektów testowych

Karty Course Platform, Escape Room, Tender AI i Warehouse Optimizer obsługują przygotowany przepływ SSO. Konto wskazane przez `Username` należy najpierw skonfigurować w aplikacji docelowej i nadać mu wyłącznie uprawnienia demonstracyjne. Gdy w Portfolio Hub skonfigurujesz sekret oraz subject, przycisk karty przejdzie przez `/launch/{id}`: Hub tworzy podpisany HS256 JWT z `iss=PortfolioHub`, właściwym `aud`, `iat`, `exp` (ważność 60 sekund) i nowym losowym `jti` dla każdego logowania.
Hub wysyła JWT w polu formularza `ticket` przez POST `application/x-www-form-urlencoded`; sekret służy tylko do podpisu i nigdy nie jest wysyłany. Ticket nie trafia do nagłówka Authorization ani do URL.

W usłudze Portfolio Hub w Renderze ustaw dla każdej aplikacji osobny, losowy sekret o długości co najmniej 32 znaków (możesz wygenerować 64 znaki poleceniem `openssl rand -hex 32`). Skopiuj tę samą wartość do Environment Variables odpowiadającej aplikacji docelowej:

- `Wake__Sso__course-platform__SharedSecret` i opcjonalnie `Wake__Sso__course-platform__Username` (domyślnie `TestUser`)
- `Wake__Sso__escape-room__SharedSecret` oraz `Wake__Sso__escape-room__Username` (`TestUser`)
- `Wake__Sso__TextAnalyzerWithAI__SharedSecret` oraz `Wake__Sso__TextAnalyzerWithAI__Username` (`TestUser`)
- `Wake__Sso__warehouse-optimizer__SharedSecret` oraz `Wake__Sso__warehouse-optimizer__Username` (`TestUser`)
- `Wake__Sso__InvestorChat__SharedSecret` oraz opcjonalnie `Wake__Sso__InvestorChat__Username` (`TestUser`)

W InvestorChat ustaw `PortfolioHubSso__SharedSecret` na tę samą wartość i skonfiguruj `PortfolioHubSso__AllowedSubject` oraz `PortfolioHubSso__DemoUserName` zgodnie z dokumentacją tej aplikacji.

W backendzie Course Platform pozostaw `PortfolioHubSso__AllowedSubject` zgodne z wartością `Wake__Sso__course-platform__Username` (domyślnie `TestUser`). `PortfolioHubSso__DemoUserEmail` wskazuje istniejące konto, do którego backend mapuje subject; jeśli konto demo ma adres `demo@courseplatform.local`, ustaw tę zmienną w Course Platform na ten adres. W Portfolio Hub dla Course Platform wymagany jest `Wake__Sso__course-platform__SharedSecret`; subject domyślnie `TestUser` można nadpisać zmienną środowiskową.

Nie używaj jednego sekretu współdzielonego przez wszystkie aplikacje i nie commituj go do repozytorium. Gdy sekret, subject oraz `ssoEndpoint` są skonfigurowane, przycisk zawsze uruchamia przepływ SSO i wysyła ticket do skonfigurowanego adresu. Hub nie sprawdza, czy aplikacja docelowa wdrożyła `/sso/consume`, ani nie przełącza się wtedy na zwykłą stronę logowania; bez tego endpointu aplikacja docelowa nie zaloguje użytkownika.

### Co dodać w każdej aplikacji docelowej

1. Dodaj `POST /sso/consume`, przyjmujący pole formularza `ticket` (`application/x-www-form-urlencoded`).
2. Zweryfikuj podpis JWT HS256 stałoczasowo, `iss=PortfolioHub`, `aud` równe ID aplikacji (`course-platform`, `escape-room`, `tender-ai` lub `warehouse-optimizer`), `iat` oraz `exp` (60 sekund). Sekret pobierz ze zmiennej środowiskowej aplikacji docelowej, np. `PORTFOLIO_HUB_SSO_SECRET`; wartość musi być identyczna jak odpowiednie `Wake__Sso__<id>__SharedSecret` w Portfolio Hub.
3. Atomowo zapisz `jti` jako zużyte i odrzuć ponowne użycie. Przechowuj zużyte `jti` do wygaśnięcia biletu (np. Redis lub baza danych; pamięć wystarczy wyłącznie dla jednej instancji i resetuje się po restarcie).
4. Użyj `sub` wyłącznie do wskazania istniejącego konta demonstracyjnego `TestUser` — nie przyjmuj z biletu roli ani uprawnień. Odrzuć użytkowników innych niż dozwolony testowy.
5. Utwórz zwykłą sesję i przekieruj na główny ekran. Escape Room, Tender AI i Warehouse Optimizer mogą ustawić dokładnie takie samo bezpieczne ciasteczko sesyjne, jak po standardowym logowaniu (`HttpOnly`, `Secure`, odpowiednie `SameSite`). Nie loguj biletu; endpoint musi działać wyłącznie po HTTPS.

**Course Platform ma inny model sesji:** frontend trzyma `authToken` i `authUser` w `localStorage`, więc backend callback nie może sam ustawić tej sesji ciasteczkiem. `POST /sso/consume` przyjmuje wyłącznie pole formularza `ticket`, weryfikuje JWT i tworzy losowy, jednorazowy kod wymiany ważny maksymalnie 60 sekund. Następnie backend przekierowuje przeglądarkę do frontendu `/sso/callback?code=...`. Frontend wysyła kod do backendu przez `POST /sso/exchange` z JSON-em `{"code":"..."}` — kodu nie wysyła w URL ani nagłówku Authorization. Backend atomowo unieważnia kod przy pierwszym użyciu i zwraca ten sam kształt odpowiedzi co zwykłe logowanie. Callback zapisuje `authToken`/`authUser` tym samym mechanizmem co zwykłe logowanie, czyści URL i przechodzi do aplikacji. Ticket, sekret podpisujący ani `authToken` nie są wymieniane w żądaniu do `/sso/exchange`.

Adresy callbacków są już wpisane w `projects.json`; Course Platform callback jest na backendzie `courseplatform-p8b0.onrender.com`, pozostałe na domenach samych aplikacji. Ta zmiana dodaje stronę startową SSO w Portfolio Hub, ale **nie modyfikuje osobnych repozytoriów aplikacji docelowych**. Linki zaczną logować automatycznie dopiero po wdrożeniu opisanych endpointów i skonfigurowaniu tych samych sekretów po obu stronach.

Kafelek Course Platform pokazuje dostępność aplikacji, a nie to, czy konto demo jest zalogowane. Dla tego projektu `wakeUrl` wskazuje osobny backend (`https://courseplatform-p8b0.onrender.com/`). Po kliknięciu „Otwórz” animowany ekran pojawia się od razu; Hub równolegle budzi frontend, backend oraz host endpointu SSO, jeśli jest odrębny. Ponawia próby po odpowiedziach 502/503/504 i błędach połączenia, w ramach jednego limitu `Wake__TimeoutSeconds`. Dopiero gdy wszystkie adresy odpowiedzą sukcesem, Hub tworzy 60-sekundowy ticket. Jeśli limit minie lub któryś adres zwróci trwały błąd, endpoint zwraca 503, ticket nie powstaje, a ekran pozwala ponowić próbę. Uruchomienie może potrwać do kilku minut. Hub monitoruje osobny wynik budzenia z kafelka przez `GET /api/status`; sprawdzanie statusu logowania nie jest potrzebne.

## Statystyki odwiedzin

Strona pokazuje liczbę unikalnych odwiedzających oraz łączną liczbę wejść. Lista jest grupowana według dat i dostępna również przez `GET /api/analytics`. Oczywiste boty są pomijane na podstawie User-Agent. Unikalna osoba jest rozpoznawana przez anonimowe, jednoroczne ciasteczko `portfolio_visitor`; adresy IP i dane osobowe nie są zapisywane. SQLite przechowuje dzienniki odwiedzin, a w bazie zapisywany jest skrót SHA-256 identyfikatora z ciasteczka zamiast jego surowej wartości. Wpisy starsze niż 365 dni są usuwane; oba łączne liczniki obejmują wyłącznie zachowane odwiedziny z ostatnich 365 dni i mogą maleć, gdy starsze wpisy wygasają.

Lokalna baza znajduje się w `App_Data/portfoliohub.db`. Kontener domyślnie używa `/var/data/portfoliohub.db`; na Renderze podłącz **Persistent Disk** do `/var/data`, aby dane przetrwały restart lub ponowne wdrożenie kontenera. Statystyki i statusy projektów nie są współdzielone między wieloma instancjami aplikacji; uruchamiaj jedną instancję z tym plikiem SQLite.
