# Lantern

Komunikaty wyświetlane w aplikacji Vulcanova niezależnie od jej aktualizacji (np. przerwa techniczna, wymagana aktualizacja) liczba użytkowników oraz raporty o błędach aplikacji.

## Uruchomienie

```bash
docker compose up -d
docker compose logs lantern
```

Compose pobiera gotowy obraz `ghcr.io/vulcanovareborn/lantern`. Aktualizacja to `docker compose pull && docker compose up -d`, a własna kompilacja to `docker compose up -d --build`.

Dopóki paczka w GitHub Container Registry jest prywatna, serwer musi się raz zalogować: `docker login ghcr.io` z nazwą użytkownika GitHub i tokenem z uprawnieniem `read:packages`. Zamiast tego można zmienić widoczność paczki na publiczną.

Panel działa pod adresem `http://127.0.0.1:5290`. Pierwsze uruchomienie tworzy konto `admin` i wypisuje w logach jednorazowe hasło, które trzeba zmienić po zalogowaniu. Dane są w wolumenie `lantern-data`.

Serwis ufa nagłówkom `X-Forwarded-*`, więc musi stać za reverse proxy z HTTPS, a port 5290 nie może być dostępny z internetu. Domyślnie jest otwarty tylko lokalnie. Jeśli proxy działa na innej maszynie w sieci prywatnej, ustaw w `.env` `LANTERN_BIND` na adres tej sieci.

Zapomniane hasło: ustaw w `.env` `LANTERN_RESET_PASSWORD_OF=admin`, uruchom `docker compose up -d`, odczytaj nowe hasło z logów, usuń wpis i jeszcze raz uruchom `docker compose up -d`. Bez tego hasło zmieni się przy każdym restarcie.

## API

`GET /api/notices` zwraca widoczne teraz komunikaty. Aplikacja sama wybiera te, które pasują do jej wersji, systemu i dzienników.

`POST /api/installs` przyjmuje raz dziennie losowy identyfikator instalacji, system z numerem głównej wersji i wersję aplikacji. Adres IP nie jest zapisywany, a instalacja niewidziana od roku jest usuwana.

`POST /api/errors` przyjmuje rodzaj błędu, miejsce w kodzie, system z numerem głównej wersji i wersję aplikacji. Treść komunikatu błędu i identyfikator instalacji nie są wysyłane, a adres IP nie jest zapisywany. Takie same błędy są łączone, zostaje najwyżej 500 ostatnio widzianych, a niewidziane od 90 dni znikają.

Użytkownik może w aplikacji osobno wyłączyć liczenie instalacji, raporty o błędach i raporty o awariach.

## Prometheus

Ustaw `LANTERN_METRICS_TOKEN` w `.env`. Bez tokenu `/metrics` jest wyłączone.

```yaml
scrape_configs:
  - job_name: lantern
    scheme: https
    authorization:
      credentials: TOKEN
    static_configs:
      - targets: ["lantern.naplet.ovh"]
```

## GitHub Actions

Każdy pull request i push do `main` buduje projekt, uruchamia testy i buduje obraz. Nowszy push przerywa budowanie poprzedniego. Po pushu do `main` obraz trafia do GitHub Container Registry z tagami `latest` i `sha-<commit>`.

## Testy

```bash
dotnet test
```
