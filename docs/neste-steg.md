# Neste steg – Breakout

*Oppdatert 22.12.2026.*

## Status per 18.12.2026

**Ferdig og kjører lokalt** (`docker compose`, http://localhost:8080):
- Regelmotor med 11 betingelser og overgangsvarsler (bare ikke-match → match).
- Webapp med innlogging, strategibygger, signaler, aksjeliste og treffliste per strategi.
- **Kursdata:** EODHD gratisplan med egen nøkkel, 20 kall per døgn.
- **Nøkkeltall:** regnes ut fra `data/key-figures.csv` og `data/fx-rates.csv`.

**Gjort 22.12** (commit-melding: `docs/commits/0003-telegram-menu.txt`, ikke committet ennå):
- **Telegram-meny:** `/start`, `/meny` og `/hjelp` viser en meny med knapper. Pause og Fortsett er en undermeny under strategilista. Svarene har «⬅️ Meny» nederst, og korte svar erstatter menymeldingen.
- **Fast tastatur:** `/start` setter «Strategier», «Treff nå», «Signaler» og «Meny» nederst i chatten.
- **Prøv selv:** send `/start` til boten og trykk deg gjennom knappene.

**Gjort 18.12** (committet i `c9a6d88`):
- **Telegram-knapper:** `/kjor`, `/pause` og `/fortsett` uten navn viser én knapp per strategi. `/kjor` kan kjøre én strategi eller «Alle aktive».
- **`/matcher`:** viser hvilke aksjer som matcher nå, med tallene og «matcher siden». `/strategier` har knappen «Vis treff», og webappen viser samme liste når du klikker på «N treff nå».
- **Første oversikt lagres som signaler** (`IsInitial`, vist med 📋). De skal ikke telles med i treffprosent.
- **Helgerotasjon:** universet har tre grupper. `daily` har 20 aksjer mandag–fredag, `saturday` har 18 på lørdag og `sunday` har 18 på søndag.
  - Scheduleren kjører hver dag og bruker gruppen for ukedagen.
  - Hver kjøring henter og vurderer bare sin egen gruppe.
  - Hver gruppe får sin egen første oversikt per strategi (`Strategy.InitializedGroups`).
- **Kvoten** lagres i AppSettings (`MarketData.CallsUsed`), så en omstart ikke gir nye kall samme døgn.
- **Manuell kjøring** kan velge gruppe og viser først kalloverslaget, både i Telegram og i webappen.

## Følg med på

### Lørdag 19.12 og søndag 20.12: første helgekjøringer
- **Kvoten:** første kjøring henter ca. 1 års historikk for 18 nye aksjer, altså 18 kall per dag. Sjekk fanen **Aksjer**. Helgeaksjene skal ha siste kurs **18.12** etter sin kjøring.
- **Telegram:** for hver aktive strategi skal det komme én 📋-melding, «første oversikt for lørdagsgruppen» (og søndagsgruppen dagen etter), ikke en serie «nye treff».
- **Loggen:** sjekk `docker compose logs worker | grep "group Saturday"`.

### EODHD publiserer etter 17:30
- **Hva skjedde 18.12:** den planlagte kjøringen kl. 17:30 fikk ikke dagens kurs. En ny kjøring ett kvarter etter hentet alle 20 aksjene på nytt (20 kall).
- **Hva du gjør:** sett `SCREENING_RUN_AT=21:00` (eller senere) i `.env` og kjør `docker compose up -d` fra `C:\GitHub\BreakOut`.
- **Mulig forbedring:** ikke hent en aksje på nytt samme døgn hvis forrige forsøk ikke ga ny kurs. Det sparer kall når EODHD er sen.

## Gjenstår fra oppgavelista

1. **Kursgraf på varsler:** knappene «3 mnd» og «1 år» og `/graf <ticker>`, med PNG fra lagrede kurser.
2. **Signalhistorikk per dag:** `/signaler 16.12`, «i dag» og knappene «I dag», «I går» og «Siste 7 dager».
3. **Volumhopp:** ny betingelse, dagens volum i prosent av snittet over N dager.
4. **«Dip i opptrend»:** malen **«Oversolgt i opptrend»** finnes allerede i `DatabaseInitializer` med nøyaktig de reglene: kurs over SMA200 (avstand > 0 %) og RSI(14) < 30. Bestem om den skal få nytt navn eller beholdes.
5. **Backtesting og treffprosent:** `/treff` og webvisning. Utelat signaler med `IsInitial`.
6. **README:** veikartet med AI-agenten «på is».

## Kjente forhold å huske

- **Aker har P/E 2,6** på grunn av engangsgevinster, og vil feilaktig treffe regler med lav P/E.
- **Nøkkeltall må oppdateres** etter hver kvartalsrapport, neste gang etter Q4-rapportene i februar 2027. Helgeaksjene har ingen rader i `data/key-figures.csv` ennå, så P/E, markedsverdi og utbytte mangler for dem.
- **Feiler en planlagt kjøring**, prøves den igjen hvert 10. sekund samme dag. Kvoten stopper nye kall, men loggen kan bli støyete.
- **Ufarlig støy i loggene:** `libgssapi_krb5.so.2`-advarsel.
- **Bytter du datakilde** (`demo` ↔ `eodhd`), slettes lagrede kurser og alle første oversikter nullstilles.
