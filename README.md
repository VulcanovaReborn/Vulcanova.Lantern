# Lantern

Komunikaty wyświetlane w aplikacji Vulcanova niezależnie od jej aktualizacji (np. przerwa techniczna, wymagana aktualizacja) oraz liczba użytkowników.

## Uruchomienie

```bash
docker compose up -d --build
docker compose logs lantern
```

Panel działa pod adresem `http://127.0.0.1:5290`. Pierwsze uruchomienie tworzy konto `admin` i wypisuje w logach jednorazowe hasło, które trzeba zmienić po zalogowaniu. Dane są w wolumenie `lantern-data`.

Serwis ufa nagłówkom `X-Forwarded-*`, więc musi stać za reverse proxy z HTTPS, a port 5290 nie może być dostępny z internetu. Domyślnie jest otwarty tylko lokalnie. Jeśli proxy działa na innej maszynie w sieci prywatnej, ustaw w `.env` `LANTERN_BIND` na adres tej sieci.

Zapomniane hasło: ustaw w `.env` `LANTERN_RESET_PASSWORD_OF=admin`, uruchom `docker compose up -d`, odczytaj nowe hasło z logów, usuń wpis i jeszcze raz uruchom `docker compose up -d`. Bez tego hasło zmieni się przy każdym restarcie.

## API

`GET /api/notices` zwraca widoczne teraz komunikaty. Aplikacja sama wybiera te, które pasują do jej wersji, systemu i dzienników.

`POST /api/installs` przyjmuje raz dziennie losowy identyfikator instalacji, system z numerem głównej wersji i wersję aplikacji. Adres IP nie jest zapisywany, a instalacja niewidziana od roku jest usuwana.

## Prometheus

Ustaw `LANTERN_METRICS_TOKEN` w `.env`. Bez tokenu `/metrics` jest wyłączone.

```yaml
scrape_configs:
  - job_name: lantern
    scheme: https
    authorization:
      credentials: TOKEN
    static_configs:
      - targets: ["lantern.example.com"]
```

## Testy

```bash
dotnet test
```
