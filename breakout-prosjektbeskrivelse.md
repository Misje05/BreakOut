# Breakout – prosjektbeskrivelse

*Sist oppdatert: 16. november 2026 · Magnus Tvedt Misje*

## Sammendrag

Breakout er en open source, self-hosted aksjescreener der brukeren definerer egne strategier som regler og får varsel når en aksje treffer dem. Første marked er Oslo Børs. Løsningen ligger på GitHub, kjøres med Docker på en maskin som alltid er på, og styres fra mobilen via en Telegram-bot.

- **Problem:** Investorer vet hva de ser etter, men må manuelt lete gjennom hundrevis av aksjer og diagrammer, og går glipp av muligheter.
- **Løsning:** Regelbasert, deterministisk screening som kjører automatisk og varsler når en aksje går fra å ikke matche til å matche en strategi (selve «breakouten»).
- **Tillegg:** Valgfri AI-agent for nyheter, der brukeren kobler til sin egen API-nøkkel (BYOK). Breakout selger ikke AI.
- **Kostnad for utvikler:** Tilnærmet null. Ingen servere, ingen domene, ingen AI-kostnader.
- **Formål nå:** Nyttig verktøy for teknisk interesserte investorer og et sterkt porteføljeprosjekt.

## Kjernekonsept

En strategi er et sett med betingelser som alle må være oppfylt. Breakout sjekker alle aksjene i universet mot hver strategi og varsler bare ved overgang fra ikke-match til match, slik at samme aksje ikke gir varsel hver dag.

1. **Bygg en strategi** av betingelser fra tre kategorier.
2. **Workeren overvåker** markedet automatisk, daglig eller oftere.
3. **Varsel sendes** (Telegram først, senere eventuelt ntfy, e-post eller web push) med nøkkeltallene i selve varselteksten.

| Kategori | Eksempler på betingelser |
| --- | --- |
| Kursbevegelse | Falt mer enn 30 % siste 3 måneder, ny 52-ukers bunn |
| Teknisk | Over 50 dagers glidende snitt men under 200, RSI under 30, golden cross |
| Fundamental | P/E under 10, markedsverdi over 10 mrd, utbytte over 4 % |

**Eksempelstrategi «Fallen kjempe»:** markedsverdi over 50 mrd + ned over 30 % fra topp + P/E under 10.

**Eksempelvarsel:** «Fallen kjempe: Equinor (EQNR) · Ned 31 % fra topp · P/E 7,2 · MC 720 mrd». Her er 7,2 aksjens faktiske P/E, mens regelen er P/E under 10.

**Navn:** Breakout er valgt. Begrepet fra teknisk analyse betyr at kursen bryter gjennom et nivå, og beskriver det produktet gjør. Alternativene som ble vurdert var Tripwire, Signalvakt, Crossover og Strike.

## AI-agent med egen nøkkel (BYOK)

Brukeren kobler til sin egen API-nøkkel, for eksempel fra Claude, og betaler leverandøren direkte. Breakout leverer bare instruksjoner, planlegging og visning. Nyheter er bevisst holdt utenfor selve screeningen: et signal skal alltid bety nøyaktig det brukeren har definert, og aldri avhenge av en språkmodell.

**Det Breakout leverer:**

- **Systemprompt med føringer:** «Du er ikke finansiell rådgiver. Oppsummer nyheter og fakta, ikke gi kjøps- eller salgsanbefalinger. Oppgi alltid kilde og dato.»
- **Oppgaver:** for eksempel «sjekk nyheter for aksjene som matcher strategi X» eller «nyheter om EQNR siste 24 timer».
- **Planlegging:** én gang, eller hver x time / kl. x, x ganger.
- **Visning:** resultatet vises ved siden av signalet, eller sendes som varsel.

**Nyhetskilde:** Modellen søker selv med leverandørens web search-verktøy, på brukerens regning. Da har Breakout ingen nyhetskostnad og ingen lisensforpliktelser. Børsmeldinger fra Oslo Børs kan vurderes som egen kilde senere, etter avklaring av vilkår.

**Viktige detaljer:**

- Et Claude Pro- eller Max-abonnement gir ikke API-tilgang. API er egen konto og egen fakturering i Claude Console, og det må forklares i onboardingen. Det samme gjelder ChatGPT Plus kontra OpenAI API.
- Vis kostnadsestimat per planlagt jobb, og la brukeren sette et tak på kjøringer eller tokens per måned.
- Bygg et abstraksjonslag (`IAgentProvider`), slik at OpenAI, Gemini og andre kan legges til senere.

## Distribusjon, tilgang og varsler

Breakout publiseres som open source på GitHub og kjøres av hver bruker på egen maskin. Da bruker hver bruker sine egne API-nøkler privat, og Breakout driver ingen kommersiell tjeneste. Mobiltilgang og varsler går via en Telegram-bot, så det trengs verken VPN, domene, åpne porter eller HTTPS.

**Hvor det kjøres:** på en maskin som alltid er på. Ellers stopper screening og varsler.

| Alternativ | Egnet til | Merknad |
| --- | --- | --- |
| Hjemme-PC, mini-PC, Raspberry Pi, NAS | Anbefalt for de fleste | Gratis, må stå på hele tiden |
| VPS (Hetzner, DigitalOcean o.l.) | Brukere som vil ha det i skyen | Omtrent 5 euro i måneden for minste størrelse |
| Egen laptop | Kun testing og utvikling | Ingen varsler når den sover |

**Telegram-bot (hovedløsning for mobil):**

- Boten henter selv meldinger fra Telegram (long polling), så ingen trafikk må inn til maskinen.
- Den sender varsler og tar imot kommandoer: `/signaler`, `/strategier`, `/pause <strategi>`, `/nyheter <ticker>`.
- Inline-knapper gjør at brukeren slipper å huske kommandoer.
- Boten svarer kun på hvitelistede chat-ID-er og ignorerer alle andre.

**Webappen** brukes på hjemmenettet (`http://<ip>:8080`) til oppsett og større endringer.

**Valgfritt senere:** Tailscale Funnel gir en gratis HTTPS-adresse (`*.ts.net`) uten domene og uten VPN på telefonen. Det gjør hele PWA-en og web push tilgjengelig overalt, men krever skikkelig innlogging fordi appen da er åpen mot internett.

**Web push på iPhone** (hvis det tas inn senere): krever iOS 16.4+, at PWA-en er lagt til på hjemskjermen, tillatelse via et knappetrykk og HTTPS. Varselet ser ut som et vanlig app-varsel med ikon og navn fra `manifest.json`.

## Arkitektur og teknologistack

Fire tjenester kjører i Docker Compose på brukerens maskin. Workeren tar selv kontakt med kursdatakilde, AI-leverandør og Telegram, så ingen porter må åpnes mot internett. Webappen nås bare fra hjemmenettet. Mobilen snakker kun med Telegram, aldri direkte med maskinen.

```
                 ┌──────── Docker Compose på brukerens maskin (alltid på) ────────┐
                 │                                                               │
 PC-nettleser ───┼──▶ web (React + TS) ───▶ api (.NET Web API)                   │
 (hjemmenettet)  │                              │                                │
                 │                              ▼                                │
                 │    db (PostgreSQL)  ◀─── worker (BackgroundService) ──────────┼──▶ Kursdatakilde
                 │    strategier,           screening, varsler,                  ├──▶ AI-leverandør (brukerens nøkkel)
                 │    signaler, nøkler      Telegram-bot, AI-jobber              ├──▶ Telegram Bot-API ◀──▶ Mobil
                 └───────────────────────────────────────────────────────────────┘
                        Alle tilkoblinger fra maskinen går utover
```

```
docker-compose.yml
├── api     → .NET Web API (strategier, brukere, innstillinger)
├── worker  → .NET BackgroundService (kursdata, screening, varsler, Telegram-bot, AI-jobber)
├── web     → React + TypeScript (strategibygger, senere PWA)
└── db      → PostgreSQL (EF Core)
```

**Stack:** C#/.NET, Entity Framework Core, PostgreSQL, React + TypeScript, Docker Compose. Telegram via Telegram.Bot-pakken. CI/CD med GitHub Actions som bygger og publiserer images til ghcr.io.

**Installasjon for brukeren** (kjøres i terminalen på maskinen som skal kjøre Breakout, fra hjemmemappen):

```bash
cd ~
git clone https://github.com/<brukernavn>/breakout.git
cd ~/breakout
cp .env.example .env    # fyll inn Telegram-token, chat-ID, eventuelt API-nøkkel
docker compose up -d
```

## Regelstyring og brukervennlighet

Strategiene lagres i PostgreSQL, ikke i kode eller konfigurasjonsfiler, slik at webappen og Telegram-boten leser og endrer de samme reglene. Målet er at folk uten IT-kompetanse skal kunne endre regler. Det største hinderet for dem er likevel installasjonen, ikke regelendringene.

| Grensesnitt | Brukes til | Form |
| --- | --- | --- |
| Webapp (PC, hjemmenett) | Lage nye strategier og gjøre større endringer | Visuell bygger med nedtrekkslister: [P/E] [under] [10] |
| Telegram | Raske justeringer fra mobilen | Knapper: velg strategi, velg betingelse, skriv ny grense, pause eller slett |
| YAML/JSON-fil | Import, eksport og deling av maler | For teknisk interesserte, ikke hovedvei |

**Eksempel på Telegram-flyt:** `/strategier` → [Fallen kjempe] → [Endre P/E] → «Skriv ny grense» → `12` → «Oppdatert: P/E < 12».

**Senke terskelen for installasjon:**

- Ferdige Docker-images på ghcr.io, slik at brukeren laster ned én fil og kjører én kommando.
- Oppsettsveiviser i webappen ved første oppstart: lag Telegram-bot via BotFather og lim inn token, deretter API-nøkkel (valgfritt).
- Ferdige strategimaler som «Fallen kjempe», slik at brukeren slipper å bygge fra null.
- README med tydelige steg, og et klart skille mellom «for testing» og «for daglig bruk».

## Datakilder, juridisk og sikkerhet

Den største uavklarte risikoen er kursdata og nøkkeltall for Oslo Børs, fordi børsdata er strengt lisensiert. Nyheter er løst ved at brukerens egen AI-modell søker selv.

**Datakilder:**

- **Kurser og nøkkeltall:** ikke valgt. Uoffisielle kilder som Yahoo Finance-biblioteker brytes ofte og har uklare vilkår. Velg kilder som tillater personlig bruk, og la brukeren legge inn egen nøkkel.
- **Nyheter:** via modellens web search (BYOK). De fleste gratis nyhets-API-er forbyr kommersiell bruk eller produksjon, for eksempel NewsAPI og GNews. Finnhubs gratisnivå dekker bare USA.
- **Børsmeldinger (Newsweb):** gratis å lese, men den offisielle maskinlesbare strømmen (Oslo Børs News Feed) er et betalt bestillingsprodukt. Ikke bygg inn skraping som bryter vilkår.

**Juridisk (ikke juridisk rådgivning, må sjekkes før lansering):**

- Brukerdefinerte kriterier og varsler er uproblematisk. AI-tekst som «denne bør du kjøpe» kan derimot ligne investeringsrådgivning, som kan kreve konsesjon fra Finanstilsynet.
- BYOK fjerner ikke alt ansvar. Ha føringer i prompten og en tydelig ansvarsfraskrivelse i grensesnittet.
- Self-hosting med brukerens egne nøkler gjør bruken til brukerens private bruk. En eventuell hostet betalversjon vil kreve kommersielle lisenser.
- GitHub Actions kan ikke brukes som «gratis server» for screeningen. GitHubs vilkår begrenser Actions til utvikling og testing av prosjektet.

**Sikkerhet:**

- Aldri legg nøkler i repoet. Bruk `.env` og en `.env.example`.
- Krypter lagrede API-nøkler (Data Protection API i .NET eller key vault), logg dem aldri, og la brukeren slette dem.
- Telegram-boten svarer kun på hvitelistede chat-ID-er.
- Webappen bruker innlogging, også på hjemmenettet. Den er obligatorisk hvis den eksponeres via Tailscale Funnel.

## Beslutninger og veikart

Hovedlinjene er bestemt: Breakout, self-hosted fra GitHub, BYOK-AI og Telegram for mobil, uten betalt domene og uten VPN. Kursdatakilde og lisens er de viktigste åpne punktene.

**Tatt:**

| Beslutning | Valg |
| --- | --- |
| Navn | Breakout |
| AI | Brukerens egen API-nøkkel (BYOK), ingen AI-abonnement fra Breakout |
| Distribusjon | Open source på GitHub, self-hosted med Docker Compose |
| Mobiltilgang og varsler | Telegram-bot |
| Oppsett | Webapp på hjemmenettet |
| Nettverk | Ingen VPN, ingen betalt domene |

**Avvist, med begrunnelse:**

| Alternativ | Hvorfor ikke |
| --- | --- |
| Native mobilapp | Screeningen må kjøre på en server uansett, og self-hosting passer dårlig med App Store |
| VPN hjem | Valgt bort av brukeren, og gir problemer med HTTPS for push |
| Betalt domene / Cloudflare Tunnel | Brukeren vil ikke betale for domene |
| GitHub Pages som vert | Kun statiske filer, kan ikke kjøre API, worker eller database |
| GitHub Actions som server | I strid med GitHubs vilkår |
| Breakout henter nyheter selv | Gratis nyhets-API-er forbyr kommersiell bruk, og det gir lisensansvar |
| Egen AI-plan | Erstattet av BYOK |

**Åpne spørsmål:**

- [ ] Hvilken kilde for kurser og nøkkeltall for Oslo Børs, og hva tillater vilkårene?
- [ ] Lisens for repoet: AGPL-3.0 (beskytter en eventuell hostet versjon) eller MIT?
- [ ] Screening-logikken i .NET, eller Python som egen tjeneste?
- [ ] Hvor ofte skal screeningen kjøre: daglig etter børsslutt eller intradag?
- [ ] Skal flere markeder enn Oslo Børs støttes senere?

**Veikart:**

1. **MVP:** én kursdatakilde, strategier i databasen, daglig screening, Telegram-varsler, enkel webapp for strategier.
2. **Brukervennlighet:** Telegram-knapper for redigering, oppsettsveiviser, strategimaler, ferdige Docker-images, god README.
3. **AI-agent:** BYOK med Claude først, planlagte jobber, kostnadstak, føringer mot rådgivning.
4. **Utvidelser:** flere AI-leverandører, YAML-import og -eksport, eventuelt Tailscale Funnel og PWA med web push.
5. **Eventuelt senere:** hostet versjon for brukere uten IT-kompetanse, med kommersielle datalisenser.

## Instruksjoner til Claude i prosjektet

Denne seksjonen kan limes inn som prosjektinstruksjoner.

- Svar på norsk bokmål. Kode, kommentarer i kode og commit-meldinger kan være på engelsk.
- Hold deg til korrekte svar, også når jeg sier noe annet. Forklar hvorfor når vi er uenige.
- Oppgi alltid hvor kode skal kjøres: miljø (terminal på server, lokal PC, Docker-container) og nøyaktig mappe, med `cd`-steg. Anta aldri gjeldende mappe.
- Foretrukket stack: C#/.NET (Web API og BackgroundService), Entity Framework Core, PostgreSQL, React + TypeScript, Docker Compose.
- Respekter beslutningene i dette dokumentet: BYOK, self-hosted, Telegram, ingen VPN, ingen betalt domene. Foreslå endringer eksplisitt i stedet for å gli bort fra dem.
- Screening skal være deterministisk og regelbasert. AI brukes aldri til å avgjøre om et signal utløses.
- Flagg lisens-, vilkårs- og sikkerhetsrisiko når en datakilde eller tjeneste foreslås, og sjekk gjeldende vilkår i stedet for å svare fra hukommelsen.
- AI-funksjoner skal aldri formuleres som investeringsråd.
