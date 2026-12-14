# Neste steg – Breakout

*Skrevet 14.12.2026 for å fortsette 15.12.2026.*

## Status per 14.12.2026

**Ferdig og kjører lokalt** (`docker compose`, http://localhost:8080):
- Regelmotor med 11 betingelser, overgangsvarsler (bare ikke-match → match) og 44 tester som består.
- Webapp med innlogging, strategibygger, signaler og aksjeliste.
- Worker med daglig screening hverdager kl. 17:30 og manuell kjøring.
- **Kursdata:** EODHD gratisplan med egen nøkkel. Gir 20 kall per dag, og 20 aksjer er aktive i `data/oslo-universe.csv`.
- **Nøkkeltall:** regnes ut fra `data/key-figures.csv` (antall aksjer, EPS og utbytte fra stockanalysis.com 14.12) og `data/fx-rates.csv` (USD 10,05).
- **Yahoo er fjernet.** Vilkårene forbyr maskinell innhenting, og det finnes ingen søknadsvei.

**Ikke gjort:**
- Telegram er ikke koblet til.
- Ingenting er committet til git, og repoet har ingen GitHub-remote.

## I morgen, i denne rekkefølgen

### 1. Sjekk den automatiske kjøringen (etter 17:30)
- Åpne fanen **Aksjer** i webappen. Står siste kurs på **15.12.2026**?
  - **Ja:** EODHD publiserer tidsnok, og det er ingenting å gjøre.
  - **Nei (står 14.12):** EODHD publiserer etter 17:30. Sett `SCREENING_RUN_AT=21:00` i `.env` og kjør `docker compose up -d` fra `C:\GitHub\BreakOut`.
- Øverst på siden skal det stå «Planlagt screening · Fullført».

### 2. Telegram
1. Opprett en bot hos **@BotFather** med `/newbot` og kopier tokenet.
2. Sett `TELEGRAM_BOT_TOKEN=<token>` i `.env`, ikke i chatten.
3. Claude starter workeren på nytt, du sender en melding til boten, og Claude finner chat-ID-en i loggen og legger den i `TELEGRAM_ALLOWED_CHAT_IDS`.
4. Test `/strategier`, `/signaler` og `/kjor` fra mobilen, og sjekk at et varsel kommer fram.

### 3. Git og GitHub
1. Første commit til `main`. `.env` er i `.gitignore` og skal ikke med. Sjekk med `git status` før commit.
2. Bestem om repoet skal være offentlig nå eller senere (lisensen er AGPL-3.0).
3. Lag repoet på GitHub og push. CI i `.github/workflows/ci.yml` bygger og tester automatisk.

### 4. Onsdag 16.12: aktiver «Fallen kjempe»
- Gratisplanen ga 250 handelsdager. «Ned fra topp» trenger 252, som er på plass etter onsdagens kjøring.
- Aktiver strategien i webappen. Første kjøring sender en oversikt over hva som matcher, og deretter kommer bare nye treff.

## Kjente forhold å huske

- **Aker har P/E 2,6** på grunn av engangsgevinster, og vil feilaktig treffe regler med lav P/E.
- **Nøkkeltall må oppdateres** etter hver kvartalsrapport, neste gang etter Q4-rapportene i februar 2027. USD-kursen i `data/fx-rates.csv` bør også oppdateres av og til.
- **Kvotetelleren** for EODHD ligger i minnet. Restartes workeren flere ganger samme dag, kan den kalle på nytt, men EODHDs egen sperre (402/429) stopper det.
- **Ufarlig støy i loggene:** `libgssapi_krb5.so.2`-advarsel og en «Failed executing DbCommand» første gang databasen migreres.
- **Bytter du datakilde** (`demo` ↔ `eodhd`), slettes lagrede kurser automatisk, så demo-data aldri blandes med ekte.

## Senere (veikart steg 2 og videre)

- Endre strategier med knapper i Telegram (`/strategier` → velg → endre grense).
- Oppsettsveiviser i webappen ved første oppstart.
- Ferdige Docker-images på ghcr.io.
- Flere strategimaler.
- Eventuelt betalt EODHD-plan for flere aksjer (fjern `#` i universet og sett `EODHD_DAILY_CALL_LIMIT`).
- Steg 3: AI-agent med egen nøkkel (BYOK) for nyhetsoppsummeringer.
