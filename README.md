# Kućni budžet

Zajednički kućni budžet na hrvatskom, izrađen u .NET-u 11 i Blazoru. Svaki mjesec počinje od 0,00 €. Stanje prikazuje razliku knjiženih prihoda i rashoda.

## Pokretanje objavljene slike

Spremi ovaj primjer kao `compose.yaml` u praznu mapu.

```yaml
services:
  app:
    image: ghcr.io/dferenc-pannoniacode/home-budget:latest
    ports:
      - "0.0.0.0:${BUDGET_PORT:-5180}:8080"
    volumes:
      - blazor-budget-data:/data
    restart: unless-stopped

volumes:
  blazor-budget-data:
```

Pokreni Compose iz te mape.

```sh
docker compose up -d
```

Docker preuzima sliku za arhitekturu računala. Dostupne su verzije za `linux/amd64` i `linux/arm64`.

Na Docker računalu otvori [localhost:5180](http://localhost:5180). Na mobitelu ili drugom uređaju zamijeni `localhost` IP adresom Docker računala na kućnoj mreži. Aplikacija je dostupna bez prijave. Ako trebaš drugi port, postavi `BUDGET_PORT` u datoteci `.env` uz Compose konfiguraciju.

## Izgradnja iz izvornog koda

Za lokalnu izgradnju pokreni ovu naredbu u mapi s izvornim kodom.

```sh
docker compose up -d --build
```

## Korištenje

- **Pregled** prikazuje tekući mjesec, zadnje transakcije i sljedeća knjiženja.
- **Mjesečni izvještaj** prikazuje zbrojeve, kategorije i transakcije za odabrani mjesec. Klik na transakciju otvara uređivanje i brisanje.
- **Mjesečni planovi** knjiže se na dan određen datumom prvog knjiženja. U kraćem mjesecu koriste posljednji dan. Nakon prekida rada aplikacija pri pokretanju knjiži propuštene stavke s izvornim datumima.

Iznosi su u eurima, a datumi knjiženja prate vremensku zonu Europe/Zagreb. SQLite baza je u volumenu `blazor-budget-data` i zadržava podatke pri restartu ili ponovnoj izgradnji kontejnera.

## Verzije

GitHub Actions objavljuje slike za `linux/amd64` i `linux/arm64` na `ghcr.io/dferenc-pannoniacode/home-budget`. Svaka objava koristi verzijski tag, primjerice `v1.0.1`, i oznaku `latest` za istu sliku. Workflow se pokreće pri pushu tagiranog commita na `main` ili pri pushu verzijskog taga čiji je commit na `main`. Aplikacija u dnu izbornika prikazuje ugrađeni verzijski tag.

Za lokalni Docker build s tagom trenutnog commita u PowerShellu:

```powershell
$env:BUDGET_VERSION = git describe --tags --exact-match HEAD
docker compose up -d --build
```
