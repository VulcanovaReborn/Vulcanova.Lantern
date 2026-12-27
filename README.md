# Lantern

Komunikaty wyświetlane w aplikacji Vulcanova niezależnie od jej aktualizacji (np. przerwa techniczna, wymagana aktualizacja) liczba użytkowników oraz raporty o błędach aplikacji.

## Uruchomienie

```bash
docker compose up -d
docker compose logs lantern
```

Compose pobiera gotowy obraz `ghcr.io/vulcanovareborn/lantern`. Aktualizacja to `docker compose pull && docker compose up -d`, a własna kompilacja to `docker compose up -d --build`.

Panel działa pod adresem `http://127.0.0.1:5290`. Pierwsze uruchomienie tworzy konto `admin` i wypisuje w logach jednorazowe hasło, które trzeba zmienić po zalogowaniu. Dane są w wolumenie `lantern-data`.

Serwis ufa nagłówkom `X-Forwarded-*`, więc musi stać za reverse proxy z HTTPS, a port 5290 nie może być dostępny z internetu. Domyślnie jest otwarty tylko lokalnie. Jeśli proxy działa na innej maszynie w sieci prywatnej, ustaw w `.env` `LANTERN_BIND` na adres tej sieci.

Zapomniane hasło: ustaw w `.env` `LANTERN_RESET_PASSWORD_OF=admin`, uruchom `docker compose up -d`, odczytaj nowe hasło z logów, usuń wpis i jeszcze raz uruchom `docker compose up -d`. Bez tego hasło zmieni się przy każdym restarcie.

## API

`GET /api/notices` zwraca widoczne teraz komunikaty. Aplikacja sama wybiera te, które pasują do jej wersji, systemu i dzienników. `summary` to treść karty bez zmian, a `summaryHtml` jest dołączone, gdy ta treść używa Markdown. `details` to zawsze gotowy HTML. Obrazy zamieniają się w linki, a ze znaczników HTML zostają tylko proste, bez atrybutów.

`POST /api/installs` przyjmuje raz dziennie identyfikator instalacji (losowany raz, potem stały), system z numerem głównej wersji, wersję aplikacji i rodzaje używanych dzienników (`backends`, bez żadnych danych kont). Zmiana wersji aplikacji lub zestawu dzienników jest zgłaszana od razu. Starsze wersje aplikacji nie wysyłają dzienników. Instalacja niewidziana od roku jest usuwana. Licznik wszystkich instalacji od początku nie maleje po ich usunięciu.

`POST /api/errors` przyjmuje rodzaj błędu, miejsce w kodzie, system z numerem głównej wersji i wersję aplikacji. Dołączony jest też identyfikator instalacji, o ile użytkownik nie wyłączył liczenia instalacji. Treść komunikatu błędu nie jest wysyłana, a adres IP nie jest zapisywany. Przy każdym błędzie zostaje najwyżej 200 ostatnich instalacji. Takie same błędy są łączone, zostaje najwyżej 500 ostatnio widzianych, a niewidziane od 90 dni znikają.

Użytkownik może w aplikacji osobno wyłączyć liczenie instalacji, raporty o błędach i raporty o awariach.

Panel pokazuje w zakładce „Użytkownicy” listę instalacji z wyszukiwarką (numer instalacji lub treść notatki) i filtrami, a przy każdej jej dzienniki, błędy i miejsce na notatkę. Notatka znika razem z instalacją niewidzianą od roku. Raporty ze starszych wersji aplikacji nie mają identyfikatora.

## Prometheus

Ustaw `LANTERN_METRICS_TOKEN` w `.env`. Bez tokenu `/metrics` jest wyłączone.

```yaml
scrape_configs:
  - job_name: lantern
    scheme: https
    authorization:
      credentials: TOKEN
    static_configs:
      - targets: ["lantern.cvp.ovh"]
```

## GitHub Actions

Każdy pull request i push do `main` buduje projekt, uruchamia testy i buduje obraz. Nowszy push przerywa budowanie poprzedniego. Po pushu do `main` obraz dla amd64 i arm64 trafia do GitHub Container Registry z tagami `latest` i `sha-<commit>`.

## Testy

```bash
dotnet test
```
