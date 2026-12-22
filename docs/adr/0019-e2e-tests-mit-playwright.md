# ADR-019: End-to-End-Tests mit Playwright für .NET

**Status:** Accepted
**Datum:** 2026-12-21
**Entscheider:** Guido Altmann

## Kontext
Die Oberfläche wird heute auf zwei Wegen geprüft:
- **bUnit** (`SoloCrm.Web.Tests`) testet Komponenten mit Logik im Speicher, ohne Browser, ohne JavaScript und ohne Circuit.
- **Integrationstests mit `WebApplicationFactory`** (`SoloCrm.IntegrationTests/Web`) prüfen Endpunkte, Login, Security-Header und Ähnliches über HTTP, aber ohne Browser.

Was das Zusammenspiel im echten Browser betrifft, ist bisher nicht automatisiert abgesichert. Dazu gehören der Übergang vom Prerendering zum interaktiven Circuit, MudBlazor-Popovers, Dialoge und Selects (JS-abhängig), Auth-Redirects mit Cookies, Passkey-Login, Datei-Downloads und Layout. Lokal wird das bisher nur ad hoc mit Playwright-Skripten aus dem npx-Cache gegen eine Wegwerf-Datenbank geprüft. Diese Skripte sind nicht versioniert und laufen nicht in CI.

Randbedingungen: Es gibt einen Nutzer, CI läuft auf GitHub Actions mit Docker (Testcontainers), und der schnelle Testlauf ohne Docker (`--filter-not-trait "Category=Integration"`) soll schnell bleiben. Außerdem gilt das Login-Rate-Limit von 5 POSTs pro Minute und IP.

## Entscheidung
1. **Neues Testprojekt `tests/SoloCrm.E2ETests`** mit dem NuGet-Paket `Microsoft.Playwright` (über `Directory.Packages.props`), xunit.v3 und AwesomeAssertions. Die Tests werden in C# geschrieben. Ein Node-Projekt kommt nicht ins Repo.
2. **Die App läuft in-process auf echtem Kestrel**, über `WebApplicationFactory<Program>` mit `UseKestrel()` auf einem freien Port (`http://127.0.0.1:0`). Konfiguration und Datenbankanlage übernehmen wir von `CrmWebApplicationFactory` (Testcontainers-Postgres, eigene Datenbank je Testklasse, Outbox, Nextcloud und KI aus). Die Factory und `PostgresFixture` wandern dafür in ein kleines gemeinsames Projekt `tests/SoloCrm.Testing`. Das ist der Teil, der beim Umsetzen am meisten Arbeit macht.
3. **Browser:** nur Chromium, headless. Firefox und WebKit bringen für ein Ein-Personen-Tool keinen Mehrwert.
4. **Kennzeichnung:** Jeder E2E-Test trägt `[Trait("Category","Integration")]` **und** `[Trait("Category","E2E")]`. Damit schließt der bestehende schnelle Filter E2E-Tests automatisch aus. Über `--filter-trait "Category=E2E"` lassen sie sich gezielt starten oder ausschließen.
5. **Bewusst wenige Tests, nur für die wichtigsten Abläufe** (Startumfang 5 bis 8, Obergrenze etwa 15). Alles, was sich mit bUnit oder `WebApplicationFactory` ohne Browser prüfen lässt, bleibt dort.
6. **Stabile Selektoren:** Selektiert wird über Rolle und Name (`GetByRole`) oder `data-testid`, nie über MudBlazor-CSS-Klassen. Fehlende `data-testid` werden in den betroffenen Komponenten ergänzt.
7. **Warten auf Interaktivität:** `MainLayout` setzt in `OnAfterRenderAsync(firstRender)` das Attribut `data-interactive="true"` auf ein Wurzelelement. Ein Helfer `GotoInteractiveAsync(url)` navigiert und wartet auf dieses Attribut. Feste `Wait`-Zeiten sind verboten.
8. **Login einmal pro Testlauf:** Eine Fixture meldet den Admin einmal über die UI an und speichert den `StorageState` (Cookies). Alle anderen Tests starten mit diesem Zustand. So bleibt der Lauf unter dem Rate-Limit, und nur der Login-Test selbst prüft das Formular.
9. **Diagnose:** Playwright-Tracing läuft immer mit. Bei einem Fehlschlag wird der Trace (`trace.zip` mit Screenshots, DOM und Netzwerk) nach `TestResults/playwright` geschrieben und in CI als Artifact hochgeladen.
10. **CI:** Im bestehenden Job `build-test` wird vor dem Test-Schritt Chromium installiert (`pwsh tests/SoloCrm.E2ETests/bin/Release/net11.0/playwright.ps1 install --with-deps chromium`, mit Cache auf `~/.cache/ms-playwright`). Laufen die E2E-Tests zu lange, kommen sie später in einen eigenen Job.

### Startumfang (Kandidaten)
| # | Ablauf | Warum im Browser |
|---|---|---|
| 1 | Login mit Passwort, danach Redirect aufs Dashboard; Logout | Cookies, Antiforgery, Redirect-Kette |
| 2 | Login per Passkey (CDP Virtual Authenticator) | WebAuthn läuft nur im Browser |
| 3 | Kontakt anlegen, über die globale Suche finden, Detailseite öffnen | Dialog, Suche, Navigation im Circuit |
| 4 | Organisation anlegen und Kontakt zuordnen | MudSelect/Autocomplete (Popover, JS) |
| 5 | Anfrage anlegen und Stage in der Pipeline wechseln | Zentraler fachlicher Ablauf, Pipeline-Interaktion |
| 6 | Eigenes Feld definieren und am Kontakt setzen; Wert erscheint in der Liste | Dynamisch gerenderte Formulare (ADR-018) |
| 7 | API-Key in den Einstellungen erzeugen; Key wird genau einmal angezeigt | Einmal-Anzeige, Clipboard |
| 8 | Aufgaben-Kalenderfeed (ICS) herunterladen | Download-Verhalten |

### Umsetzungshinweise (SOL-68)
- **Eine App, eine Datenbank und ein Login je Testlauf** (xunit-Assembly-Fixture `E2EApp`), nicht je Testklasse: Die gespeicherten Cookies gelten nur für die App-Instanz, deren Data-Protection-Schlüssel sie ausgestellt hat. Die Tests laufen nacheinander und legen Daten mit eigenen Namen an.
- **Basis-URL `http://localhost:<port>`** statt `127.0.0.1`: WebAuthn lehnt IP-Adressen als Relying Party ab.
- **Der Passkey-Test nutzt einen eigenen Benutzer**, weil das Hinzufügen eines Passkeys den Security-Stamp erneuert und damit die gemeinsame Admin-Sitzung beenden würde. Außerdem bekommt er per `X-Forwarded-For` ein eigenes Login-Budget (Loopback ist ein vertrauenswürdiger Proxy). Die Anmeldung läuft über das Passkey-Autofill der Login-Seite.
- Das gemeinsame Projekt `SoloCrm.Testing` referenziert `xunit.v3.extensibility.core` statt `xunit.v3`, weil es eine Bibliothek ist und kein Testprojekt.

## Betrachtete Optionen
### A: Playwright für .NET, in-process mit Kestrel (gewählt)
**Pro:** Gleiche Sprache und gleicher Test-Runner wie der Rest. Die Testcontainers-Infrastruktur wird wiederverwendet. Ein einziges `dotnet test`. Debuggen im selben Prozess, und Services sind über `factory.Services` erreichbar (z. B. für Testdaten). **Contra:** Ein zusätzliches Paket. Der Browser-Download (rund 150 MB) muss in CI gecacht werden. `UseKestrel()` bei `WebApplicationFactory` ist noch relativ neu.
### B: Playwright Test (Node/TypeScript) gegen die gestartete App
**Pro:** Der beste Playwright-Werkzeugkasten (UI-Mode, Codegen, Reporter), und die bestehenden Skripte lassen sich fast direkt übernehmen. **Contra:** Eine zweite Toolchain (`package.json`, npm-Abhängigkeiten, Dependabot) in einem reinen .NET-Repo. App und Datenbank müssen extern gestartet und orchestriert werden, und es gibt keinen Zugriff auf Services für Testdaten.
### C: Weiter nur ad-hoc-Smoke-Skripte
**Pro:** Kein Aufwand. **Contra:** Keine Absicherung gegen Regressionen, und das Wissen steckt in einzelnen Skripten.
### D: Nur bUnit ausbauen
**Contra:** Circuit, JS, Auth-Pipeline und Layout lassen sich damit grundsätzlich nicht testen.

## Konsequenzen
- Leichter: Refactorings an Layout, Auth und MudBlazor-Upgrades (Dependabot) werden im echten Browser abgesichert. Bei Fehlschlägen liefert der Trace sofort eine Diagnose.
- Leichter: README-Screenshots lassen sich später aus derselben Infrastruktur erzeugen.
- Schwerer: Der CI-Lauf wird länger (geschätzt 1 bis 2 Minuten mehr), und es kann flaky Tests geben. Für die gilt: sofort reparieren oder löschen, nicht mit Retries überdecken.
- Schwerer: Komponenten brauchen `data-testid` bzw. zugängliche Namen. Das hilft aber auch der Barrierefreiheit.
- Später prüfen: einen eigenen CI-Job für E2E-Tests, axe-Accessibility-Checks (`Deque.AxeCore.Playwright`) und visuelle Regressionstests per Screenshot-Vergleich.
