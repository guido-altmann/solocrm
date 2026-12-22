# SoloCRM

[![Build & Test](https://github.com/guido-altmann/solocrm/actions/workflows/build-test.yml/badge.svg)](https://github.com/guido-altmann/solocrm/actions/workflows/build-test.yml)
[![Docker](https://github.com/guido-altmann/solocrm/actions/workflows/docker.yml/badge.svg)](https://github.com/guido-altmann/solocrm/actions/workflows/docker.yml)

Schlankes, selbst gehostetes CRM für Freelancer und Einzelunternehmer: Kontakte, Organisationen (Endkunden & Vermittler), Projektanfragen-Pipeline, Timeline und Follow-ups. Entstanden für den Eigenbedarf und als Lern- und Referenzprojekt für eine saubere .NET-Architektur (Vertical Slices, EF-Core-Interceptors, Outbox).

**Stack:** .NET 11 · Blazor (Interactive Server) · MudBlazor · PostgreSQL · EF Core · Docker/Coolify

![Pipeline mit Drag & Drop, Preismodellen und Summen je Phase](docs/images/pipeline.png)

## Funktionen
- **Kontakte und Organisationen** mit Typ (Endkunde, Vermittler, Partner), Anschrift, Telefon, E-Mail, Tags, Archivierung und CSV-Import (Vorlagen für HubSpot-Exporte); beim Anlegen eines Kontakts lässt sich die Organisation aus der E-Mail-Domain erzeugen
- **Eigene Felder** für Kontakte, Organisationen und Anfragen: typisiert (Text, mehrzeiliger Text, Zahl, Datum, Checkbox, Auswahl, URL), in den Einstellungen definiert, in der Detailansicht bearbeitet, als Filter in den Listen, durchsuchbar und über die REST-API verfügbar
- **Projektanfragen** mit Preismodell (Stunden-/Tagessatz, optional mit eigenem Vor-Ort-Satz, Festpreis, Retainer), Laufzeit, live berechnetem Wert und Eingangsdatum für nachträglich erfasste Anfragen; **Pipeline** per Drag & Drop mit Summen je Phase
- **Timeline** je Kontakt, Organisation und Anfrage: Notizen, Anrufe, Meetings, E-Mails, Bewerbungen, Aufgaben und lesbare Änderungen; Ansicht **Heute** mit fälligen Aufgaben und eingeschlafenen Anfragen
- **KI-Zusammenfassung** der Aktivitäten oberhalb der Timeline, zur Vorbereitung auf ein Gespräch; wird neu erzeugt, sobald Aktivitäten dazugekommen sind (Modell-Deployment in Azure AI Foundry, Germany West Central, ohne Tools und ohne Speicherung beim Dienst)
- **Kennzahlen:** Dashboard mit Win-Rate, durchschnittlichem Stundensatz, Pipeline-Wert und MRR laufender Retainer sowie verlorenen Anfragen nach Absagegrund
- **E-Mail-Logging:** Mails mit bekannten Kontakten oder Organisationen landen über Microsoft Graph (nur lesend) automatisch in der Timeline, Zitate und Signaturen werden entfernt
- **Datenanreicherung:** Organisationen werden per Knopfdruck mit öffentlichen Daten ergänzt (Adresse, Rechtsform, Register, Geschäftsführung, Firmenprofil). Die Ergebnisse kommen als Vorschläge mit Quelle und werden feldweise übernommen oder verworfen
- **Kalender und Nextcloud:** abonnierbarer ICS-Feed der Aufgaben, Synchronisation der Kontakte (CardDAV) und Aufgaben (CalDAV) mit Nextcloud, abgehakte Aufgaben kommen zurück
- **Command Palette** (`Ctrl/Cmd + K`) mit tippfehlertoleranter Suche, Tastenkürzel, Inline-Bearbeitung
- **Integration:** REST-API mit API-Keys, signierte Webhooks über eine transaktionale Outbox, Beispiel-Workflows für n8n
- **Datenschutz und Sicherheit:** DSGVO-Auskunft als JSON (inklusive Herkunft angereicherter Daten) und endgültige Löschung mit anonymisiertem Änderungsprotokoll; Zwei-Faktor-Anmeldung per Authenticator-App und Passkeys, Kontosperre, Security-Header und Rate-Limits

## Stand
Das **MVP (Iterationen 1–6)** ist abgeschlossen: Walking Skeleton mit Login, CI und Deployment auf Coolify, Kerndomäne mit Pipeline und Audit, Timeline und Aufgaben, Suche und Komfortfunktionen, Integration über REST-API, Webhooks und CSV-Import sowie DSGVO und Zwei-Faktor-Anmeldung. Details je Iteration: [docs/iterations/](docs/iterations/).

Seitdem wird in Jira (Projekt `SOL`, Kanban) weitergearbeitet. Umgesetzt sind bisher:
- **E-Mail-Logging** über Microsoft Graph, auch mit Zuordnung über die Adresse der Organisation ([ADR-013](docs/adr/0013-email-logging-microsoft-graph.md), [Einrichtung](docs/email-logging-einrichtung.md))
- **Kalender-Feed und Nextcloud-Sync** für Aufgaben und Kontakte ([ADR-014](docs/adr/0014-nextcloud-sync-carddav-caldav.md))
- **Datenanreicherung** von Organisationen über einen Foundry-Agenten, inklusive Organisation aus der E-Mail-Domain und Herkunftsnachweis in der DSGVO-Auskunft ([ADR-016](docs/adr/0016-datenanreicherung-in-der-app.md), [Einrichtung](docs/foundry-einrichtung.md))
- **Dashboard „Kennzahlen“**
- **KI-Zusammenfassung** der Aktivitäten in den Detailansichten ([ADR-017](docs/adr/0017-ki-zusammenfassung-von-aktivitaeten.md), [Einrichtung](docs/foundry-einrichtung.md#ki-zusammenfassung-der-aktivitäten-adr-017))
- **Eigene Felder** mit Definitionen und typisierten Werten, inklusive Listenfiltern, Suche, REST-API und DSGVO-Auskunft ([ADR-018](docs/adr/0018-eigene-felder-definitionen-und-jsonb.md))
- **Vor-Ort-Satz** neben dem Remote-Satz bei Anfragen; Wert und Kennzahlen rechnen mit dem nach Remote-Anteil gewichteten Mischsatz
- **Einstellungen** in Tabs gegliedert
- **Härtung** (Kontosperre, Passwortregeln, Cookies, Security-Header, Limits) und die Versionsanzeige im Drawer ([ADR-015](docs/adr/0015-versionierung-gitversion.md)); das Upgrade auf .NET 11

Offene Ideen (z. B. Anreicherung von Kontakten, Pflichtfelder und Mehrfachauswahl bei eigenen Feldern) stehen im [Backlog](https://guido-altmann-team.atlassian.net/browse/SOL) und in der [Spezifikation](docs/SPEC.md#8-iterationsplan).

![Endgültig löschen (DSGVO): der Dialog nennt die Folgen und verlangt den Namen des Kontakts](docs/images/contact-erasure.png)

![Konto: Zwei-Faktor-Anmeldung aktiv, Wiederherstellungscodes und Authenticator-App verwalten](docs/images/account-2fa.png)

![Webhooks in den Einstellungen: Ereignisse, Test senden und Versandprotokoll mit Fehlversuch](docs/images/webhooks.png)

![Command Palette: „schmitt“ findet Schmitz, Schmidt und Schmid samt Firma, Organisation und Anfrage](docs/images/command-palette.png)

![Heute: überfällige und fällige Aufgaben, eingeschlafene Anfragen, zuletzt bearbeitet](docs/images/today.png)

<details>
<summary>Detailansicht einer Anfrage mit Timeline (Iteration 3)</summary>

![Detailansicht einer Anfrage mit Timeline, offenen Aufgaben und Eingabe für Activities](docs/images/opportunity-detail.png)
</details>

<details>
<summary>Kontaktliste mit Quick-Add (Iteration 1)</summary>

![Kontaktliste mit Quick-Add](docs/images/contacts.png)
</details>

## Quickstart (lokal)
Voraussetzungen: .NET SDK 11 (siehe `global.json`), Docker.

```bash
# 1. Postgres starten
docker compose -f deploy/docker-compose.dev.yml up -d

# 2. Tools wiederherstellen (dotnet-ef ist als lokales Tool gepinnt).
#    Die Datenbank migriert die App im Development-Modus beim Start selbst.
dotnet tool restore

# 3. Admin-Zugang festlegen (wird beim ersten Start angelegt)
dotnet user-secrets set "Admin:Email" "you@example.com" --project src/SoloCrm.Web
dotnet user-secrets set "Admin:InitialPassword" "<secure>" --project src/SoloCrm.Web

# 4. App starten → http://localhost:5045
dotnet watch --project src/SoloCrm.Web
```

## Versionierung
Die Version wird beim Build von [GitVersion](https://gitversion.net) aus den Git-Tags (`1.11.0`, ohne Präfix) berechnet und im Drawer angezeigt. Jeder Merge auf `main`, der CI besteht, erhöht die Minor-Version: Der Workflow *Docker* setzt den Tag auf den getesteten Commit und baut das Image mit genau dieser Version. Für die Berechnung braucht der Checkout die volle Historie mit Tags (`git fetch --tags`). Der Docker-Build hat kein `.git`; CI übergibt die Version als `--build-arg APP_VERSION=…` (ohne Argument: `dev`). Konfiguration: `GitVersion.yml`.

## Tests
```bash
dotnet test                                            # alle Tests (Integrationstests brauchen Docker)
dotnet test --filter-not-trait "Category=Integration"  # schnell, ohne Docker
dotnet test --filter-trait "Category=E2E"              # nur die Browser-Tests (Playwright, ADR-019)

# Testabdeckung von Domain und Application (Cobertura je Testprojekt, zusammengefasst als Tabelle)
dotnet test --coverage --coverage-output-format cobertura --coverage-settings tests/coverage.config --results-directory TestResults
python3 tests/coverage-summary.py TestResults/*.cobertura.xml
```

Die E2E-Tests brauchen einmalig Chromium: `pwsh tests/SoloCrm.E2ETests/bin/Debug/net11.0/playwright.ps1 install chromium` (nach dem ersten Build). Ohne PowerShell geht es über den mitgelieferten Treiber: `tests/SoloCrm.E2ETests/bin/Debug/net11.0/.playwright/node/darwin-arm64/node tests/SoloCrm.E2ETests/bin/Debug/net11.0/.playwright/package/cli.js install chromium` (auf Intel-Macs `darwin-x64`, unter Linux `linux-x64`). `npx playwright install` taugt nur mit gepinnter Version (`npx playwright@1.66.1 …`), sonst passt die Chromium-Revision nicht zum NuGet-Paket. Schlägt ein E2E-Test fehl, liegt sein Trace unter `TestResults/playwright/` (ansehen mit `pwsh …/playwright.ps1 show-trace <datei>.zip` oder auf [trace.playwright.dev](https://trace.playwright.dev)); in CI hängt er als Artifact `playwright-traces` am Workflow-Lauf.

**Testabdeckung (Stand MVP, Zeilen):** Domain 99,6 %, Application 98,5 %. Die CI misst sie bei jedem Lauf und zeigt sie in der Zusammenfassung des Workflows *Build & Test*; ein Mindestwert wird noch nicht erzwungen.

## Container
```bash
docker build -t solocrm:local .
```
Das Image führt beim Start zuerst die Migrationen aus (`efbundle`) und startet dann die App auf Port 8080. Betrieb auf Coolify: [deploy/coolify.md](deploy/coolify.md).

## Dokumentation
- [Spezifikation](docs/SPEC.md)
- [Architekturentscheidungen (ADRs)](docs/adr/README.md)
- [Iterationen des MVP](docs/iterations/) (abgeschlossen); Backlog seitdem in Jira (Projekt `SOL`)
- [Deployment auf Coolify](deploy/coolify.md)
- [n8n-Integration (Webhooks, REST-API)](docs/n8n-integration.md)
- [Datenschutz (Auskunft, Löschung, Aufbewahrung)](docs/datenschutz.md)
- [Hinweise für Claude Code](CLAUDE.md)

## Lizenz
Copyright (C) 2026 Guido Altmann

SoloCRM steht unter der [GNU Affero General Public License v3.0 oder später](LICENSE) (`AGPL-3.0-or-later`). Wer modifizierte Versionen als Netzwerkdienst betreibt, muss den Quelltext seiner Version den Nutzern zur Verfügung stellen. Begründung: [ADR-012](docs/adr/0012-lizenz-agpl-3.md).
