# Breakout

Breakout er en open source, self-hosted aksjescreener. Du definerer strategier som regler, og Breakout varsler deg på Telegram når en aksje **går fra å ikke matche til å matche** en strategi (selve «breakouten»). Første marked er Oslo Børs.

> Breakout varsler bare når aksjer treffer reglene du selv har satt. Det er ikke investeringsråd.

**Status:** MVP. Strategier i databasen, daglig screening, Telegram-varsler og en enkel webapp.

## Slik fungerer det

1. **Lag en strategi** i webappen av betingelser som alle må være oppfylt, for eksempel *Markedsverdi > 50 mrd + Ned fra topp > 30 % + P/E < 10*.
2. **Workeren screener** hver dag etter børsslutt (standard 17:30), eller når du ber om det. Hverdagsgruppen screenes mandag–fredag, og to helgegrupper screenes lørdag og søndag (se [Universet og helgerotasjon](#universet-og-helgerotasjon)).
3. **Du får varsel** med de faktiske tallene: `🚀 Fallen kjempe: Equinor (EQNR) · MC 720 mrd · Ned 31 % fra topp · P/E 7,2`

Første kjøring av en ny eller endret strategi gir én oversikt over hva som matcher nå. Oversikten lagres også i signallisten, merket som «Første oversikt», og telles ikke med i treffstatistikk. Etter det varsles bare nye treff, så samme aksje ikke varsles hver dag. Screeningen er deterministisk: et signal betyr alltid nøyaktig det regelen sier. Mangler det data for en aksje, regnes det aldri som et treff.

| Kategori | Betingelser |
| --- | --- |
| Kursbevegelse | Kursendring over N dager, ned fra topp, ny 52-ukers bunn/topp |
| Teknisk | Avstand til glidende snitt (SMA), RSI, golden cross, death cross |
| Fundamental | P/E, markedsverdi, utbytteavkastning |

## Installasjon

Du trenger en maskin som alltid er på (hjemme-PC, mini-PC, Raspberry Pi, NAS eller VPS) med [Docker](https://docs.docker.com/get-docker/) og Git. En laptop holder til testing, men du får ingen varsler når den sover.

Kjør dette i terminalen **på maskinen som skal kjøre Breakout**, fra hjemmemappen:

```bash
cd ~
git clone https://github.com/<brukernavn>/breakout.git
cd ~/breakout
cp .env.example .env
```

Åpne `~/breakout/.env` og fyll inn minst `POSTGRES_PASSWORD` og `ADMIN_PASSWORD`. Start deretter, fortsatt i `~/breakout`:

```bash
docker compose up -d --build
```

Åpne `http://<maskinens-ip>:8080` (eller `http://localhost:8080` på samme maskin) og logg inn med `ADMIN_PASSWORD`.

### Telegram (anbefalt)

1. Snakk med [@BotFather](https://t.me/BotFather) i Telegram, send `/newbot` og kopier tokenet.
2. Lim det inn som `TELEGRAM_BOT_TOKEN` i `.env` og kjør `docker compose up -d` (i `~/breakout`).
3. Send en melding til boten din, og finn chat-ID-en din i loggen (i `~/breakout`):
   ```bash
   docker compose logs worker | grep "non-whitelisted"
   ```
4. Sett `TELEGRAM_ALLOWED_CHAT_IDS=<id>` i `.env` og kjør `docker compose up -d` igjen.

Boten bruker long polling, så det trengs ingen åpne porter, domene eller VPN. Den svarer bare hvitelistede chat-ID-er.

**Meny med knapper:** Send `/start` én gang. Da får du en meny med knappene 📋 Strategier, 🎯 Treff nå, 🔔 Signaler, ▶️ Kjør nå og ❓ Hjelp. Under strategilista ligger undermenyen ⏸ Pause og ▶️ Fortsett (bare de som passer akkurat nå). Du får også et fast tastatur nederst i chatten med «Strategier», «Treff nå», «Signaler» og «Meny». Hver knapp gjør det samme som kommandoen, og svarene har knappen «⬅️ Meny» nederst. Korte svar erstatter menymeldingen, så chatten ikke fylles opp. Lange lister og varsler kommer som nye meldinger. `/meny` viser menyen igjen.

| Kommando | Hva den gjør |
| --- | --- |
| `/start` / `/meny` | Viser menyen med knapper. `/start` setter også det faste tastaturet |
| `/hjelp` | Viser alle kommandoene, med menyen under |
| `/strategier` | Viser strategier, regler og antall treff nå, med knappen «Vis treff» for strategier som har treff, og knappene «Pause» og «Fortsett» |
| `/signaler` | Viser de 10 siste signalene (📋 = første oversikt da strategien ble aktivert) |
| `/matcher [navn]` | Viser aksjene som matcher nå, med tallene og datoen de begynte å matche. Uten navn får du én knapp per aktiv strategi og «Alle aktive» |
| `/pause [navn]` / `/fortsett [navn]` | Pauser eller aktiverer en strategi. Uten navn får du knapper |
| `/kjor [navn]` | Kjører screening nå for dagens gruppe. Uten navn får du knapper for strategiene, «Alle aktive» og «Hverdag / Lørdag / Søndag». En annen gruppe kjøres først når du har sett kalloverslaget og bekreftet |

`/matcher` og «Vis treff» henter ingen nye kurser. Hvilke aksjer som matcher, kommer fra siste screening, og tallene regnes ut fra lagrede kurser og `data/key-figures.csv`. I webappen klikker du på «N treff nå» under en strategi for å se den samme listen.

Uten Telegram lagres signalene likevel og vises i webappen, og varslene skrives til loggen.

## Kursdata

Kilden velges med `MARKETDATA_PROVIDER` i `.env`. Breakout leverer ingen data selv. Du bruker din egen personlige nøkkel hos en lisensiert leverandør, på samme måte som med AI-nøkkelen.

| Verdi | Kilde | Bruk |
| --- | --- | --- |
| `eodhd` | [EODHD](https://eodhd.com) med din egen nøkkel | Ekte kurser fra Oslo Børs. **Anbefalt.** |
| `demo` (standard) | Syntetiske, deterministiske kurser og nøkkeltall | For å prøve Breakout uten konto. **Ikke ekte data.** |
| `csv` | Egne filer i `./data/csv` | Hvis du har data med lovlig opphav selv |

### EODHD

1. Lag en konto på [eodhd.com](https://eodhd.com) og kopier API-nøkkelen fra dashbordet.
2. Sett dette i `.env` og kjør `docker compose up -d` (i `~/breakout`):
   ```
   MARKETDATA_PROVIDER=eodhd
   EODHD_API_KEY=<nøkkelen din>
   ```

| Plan | Pris (sjekk eodhd.com) | Hva virker i Breakout |
| --- | --- | --- |
| Free | 0 | 20 kall per dag, ca. 1 års historikk, ingen nøkkeltall. Breakout bruker 1 kall per aksje: 20 aksjer hver hverdag og 18 + 18 i helgen. |
| EOD All World | ca. $20/mnd | Alle kurs- og tekniske regler for hele universet. Sett `EODHD_DAILY_CALL_LIMIT=100000`. Da kan alle aksjene settes til `daily` i universfilen. |
| Fundamentals / All-In-One | ca. $60–100/mnd | Også P/E, markedsverdi og utbytte. Sett `EODHD_FETCH_FUNDAMENTALS=true`. |

- **Studenter** kan få 50 % rabatt i 12 måneder. Se EODHDs side om planer.
- **Nøkkeltall uten fundamentals-plan:** se [Egne nøkkeltall](#egne-nøkkeltall) under.
- **Med gratisplanens ett års historikk** kan 52-ukers-regler mangle data de første dagene. Breakout lagrer kursene og bygger opp historikken selv.
- **Kvotevern:** Breakout teller kall og stopper ved grensen. Forbruket lagres i databasen, så en omstart av workeren gir ikke nye kall samme døgn. Telleren nullstilles ved midnatt UTC, som hos EODHD. En ny screening samme dag henter bare aksjer som mangler siste handelsdag. Men har EODHD ikke publisert dagens kurs ennå, koster en ny kjøring like mange kall igjen.
- **Nøkkelen er personlig.** EODHDs personlige planer tillater screening i programvare som kjører bare for deg, men nøkkelen og dataene skal ikke deles. Breakout er ikke tilknyttet EODHD.

### Egne nøkkeltall

Uten EODHDs fundamentals-plan regner Breakout ut nøkkeltallene selv, fra siste sluttkurs og tall du legger inn i [`data/key-figures.csv`](data/key-figures.csv):

| Nøkkeltall | Utregning | Du legger inn |
| --- | --- | --- |
| Markedsverdi | kurs × antall aksjer | `shares`: endres sjelden |
| P/E | kurs / resultat per aksje | `eps_ttm`: siste 12 mnd, oppdater hvert kvartal |
| Utbytteavkastning | utbytte per aksje / kurs | `dividend_per_share`: siste 12 mnd |

- Tall i annen valuta enn NOK (`currency`) regnes om med faste kurser i [`data/fx-rates.csv`](data/fx-rates.csv).
- Negativ eller tom EPS gir «mangler data», aldri en lav P/E.
- Filene leses ved hver screening, så endringer trenger ingen omstart.
- Har du fundamentals-plan hos EODHD (`EODHD_FETCH_FUNDAMENTALS=true`), brukes EODHDs tall i stedet.

> **Hvorfor ikke Yahoo Finance?** Yahoo har ikke noe offentlig API for kursdata, og [vilkårene](https://legal.yahoo.com/us/en/yahoo/terms/otos/index.html) (seksjon 2(d)) forbyr maskinell innhenting uten skriftlig tillatelse. Breakout støtter derfor ikke Yahoo.

**CSV-format** (`./data/csv`, montert inn i worker-containeren):

- `EQNR.csv`: `Date,Open,High,Low,Close,Volume` med datoer som `2026-12-11`
- `fundamentals.csv`: `Ticker,PeRatio,MarketCap,DividendYieldPct,Currency`, der tomt felt betyr at verdien mangler

## Universet og helgerotasjon

Universet (hvilke aksjer som screenes) står i [`data/oslo-universe.csv`](data/oslo-universe.csv) med kolonnene `ticker,name,group`. Listen er et utvalg, ikke hele børsen. Den bygges inn i api-imaget. Hvis du endrer den, bygger du på nytt med `docker compose up -d --build` (i `~/breakout`).

| `group` | Hentes og screenes | Aksjer nå |
| --- | --- | --- |
| `daily` (eller tom) | Mandag–fredag på `SCREENING_RUN_AT` | 20 |
| `saturday` | Lørdag på samme klokkeslett | 18 |
| `sunday` | Søndag på samme klokkeslett | 18 |

- **Kvoten:** ingen gruppe kan ha flere aksjer enn `EODHD_DAILY_CALL_LIMIT` (20 på gratisplanen). Med `EODHD_FETCH_FUNDAMENTALS=true` koster hver aksje 11 kall. Api-loggen advarer ved oppstart hvis en gruppe er for stor.
- **Helgeaksjene får én kurs i uken**, sluttkursen fra fredag. Ett kall henter alt siden forrige lagrede kurs, så historikken blir uten hull, også om en helg hoppes over.
- **Hver kjøring vurderer bare sin egen gruppe.** En helgeaksje med en uke gammel kurs vurderes aldri på en hverdag. Den kan derfor ikke gi et feilaktig signal eller endre match-tilstand.
- **Første oversikt per gruppe:** når en strategi aktiveres, gir første kjøring en 📋-oversikt for den gruppen. Helgegruppene får sin egen oversikt første lørdag og søndag, i stedet for en flom av «nye treff».
- **Visning:** `/matcher` og trefflisten i webappen viser «kurs fra dd.MM» for helgeaksjer, så du ser hvor gammel kursen er. Fanen **Aksjer** viser gruppe og dato for siste kurs.
- **Er workeren nede en hel lørdag eller søndag**, kjøres den gruppen neste helg. Å ta den igjen dagen etter ville brukt over 20 kall.
- **Manuell kjøring** (`/kjor` eller «Kjør screening nå») kjører dagens gruppe. Du kan velge en annen gruppe og ser først hvor mange kall det bruker og hvor mange som er igjen i dag.

## Arkitektur

```
docker-compose.yml
├── web     → React + TypeScript (nginx, port 8080, proxy /api → api)
├── api     → .NET 10 Web API: strategier, signaler, innlogging, migrasjoner
├── worker  → .NET 10 BackgroundService: kursdata, screening, varsler, Telegram-bot
└── db      → PostgreSQL 17 (EF Core)
```

All trafikk ut fra maskinen går utover (kursdata, Telegram). Bare webappen eksponeres, og bare på hjemmenettet.

```
src/
├── Breakout.Core/            Domene, indikatorer, regelmotor, varseltekst (ingen avhengigheter)
├── Breakout.Infrastructure/  EF Core, migrasjoner, datakilder, Telegram-notifier
├── Breakout.Api/             Minimal API + cookie-innlogging
└── Breakout.Worker/          Scheduler, screeningjobb, Telegram-bot
tests/Breakout.Core.Tests/    Enhetstester for indikatorer, regler og overganger
web/                          Webappen
```

## Utvikling

Krever .NET 10 SDK, Node 22 og Docker. Alle kommandoer kjøres fra repo-mappen (`cd ~/breakout`).

```bash
# Tester
dotnet test

# Bare databasen i Docker, resten lokalt
docker compose up -d db
# Fyll inn passordet fra .env:
export ConnectionStrings__Default="Host=localhost;Port=5432;Database=breakout;Username=breakout;Password=<POSTGRES_PASSWORD>"
```

For lokal kjøring må `db` publisere port 5432. Legg til `ports: ["5432:5432"]` i en egen `docker-compose.override.yml`. Deretter:

```bash
Auth__AdminPassword=utvikling123 dotnet run --project src/Breakout.Api       # http://localhost:5289
dotnet run --project src/Breakout.Worker
cd web && npm install && npm run dev                                           # http://localhost:5173
```

Ny migrasjon (fra repo-mappen):

```bash
dotnet ef migrations add <Navn> -p src/Breakout.Infrastructure -s src/Breakout.Infrastructure -o Data/Migrations
```

## Sikkerhet

- Hemmeligheter ligger bare i `.env`, som aldri sjekkes inn.
- Webappen krever innlogging, også på hjemmenettet. Innloggingen er rate-limitert, og cookien er HttpOnly og SameSite=Strict.
- Telegram-boten ignorerer alle chatter som ikke står i hvitelisten.
- Ikke eksponer port 8080 mot internett.

## Veikart

1. **MVP** (denne versjonen): strategier, daglig screening, Telegram-varsler, enkel webapp
2. **Brukervennlighet:** redigering med Telegram-knapper, oppsettsveiviser, flere maler, ferdige images på ghcr.io
3. **AI-agent med egen nøkkel (BYOK):** nyhetsoppsummeringer ved siden av signaler. AI avgjør aldri om et signal utløses.
4. **Utvidelser:** flere AI-leverandører, YAML-import/-eksport, eventuelt Tailscale Funnel og PWA

## Lisens

[AGPL-3.0](LICENSE). Kjører du en endret versjon som en tjeneste for andre, må du dele kildekoden.
