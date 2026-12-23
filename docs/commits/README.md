# Commit-meldinger

Ferdigskrevne commit-meldinger, én fil per commit, nummerert i rekkefølge.
Claude skriver meldingen, og du committer selv. Én fil per større arbeidsøkt.

## Slik committer du

Kjør fra `C:\GitHub\BreakOut`:

```powershell
git add -A
git status                                   # sjekk at .env ikke er med
git commit -F docs/commits/0003-telegram-menu.txt
```

`git add -A` tar også med selve meldingsfilen, så den havner i samme commit.
Bytt ut filnavnet med den nyeste filen i tabellen under.

## Indeks

| Nr   | Fil                                                  | Dato       | Status       |
|------|------------------------------------------------------|------------|--------------|
| 0001 | [0001-forste-versjon.txt](0001-forste-versjon.txt)   | 14.12.2026 | Committet    |
| 0002 | [0002-telegram-buttons-and-matches.txt](0002-telegram-buttons-and-matches.txt) | 18.12.2026 | Committet    |
| 0003 | [0003-telegram-menu.txt](0003-telegram-menu.txt)     | 22.12.2026 | Ikke committet |

Når du har committet, kan du endre status til «Committet» (eller la Claude gjøre det neste gang).

## Se tidligere commits

```powershell
git log --oneline          # kort liste
git log                    # hele meldingene
git show <hash>            # én commit med endringene
```
