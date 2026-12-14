# ADR-015: Versionierung mit GitVersion

**Status:** Accepted · **Datum:** 2026-10-29 · **Entscheider:** Guido Altmann

## Kontext
Die laufende App soll ihre Version anzeigen (Drawer, SOL-39), ohne dass die Version von Hand in Projektdateien gepflegt wird. Releases werden als Git-Tags ohne Präfix gesetzt (`1.11.0`, `1.12.0`). Der Docker-Build hat bewusst kein `.git` (`.dockerignore`), und `dotnet ef migrations bundle` baut das Projekt im Image ein weiteres Mal.

## Entscheidung
- `GitVersion.MsBuild` (Central Package Management, nur im Projekt `SoloCrm.Web`, `PrivateAssets=all`) berechnet die Version aus den Git-Tags und schreibt sie als `AssemblyInformationalVersion`. Konfiguration: `GitVersion.yml` (`ContinuousDelivery`, Tags ohne Präfix).
- `AppVersion` (Web) liest die Version zur Laufzeit, schneidet die Build-Metadaten nach `+` ab und fällt auf `dev` zurück.
- Im Docker-Build ist die GitVersion-Task abgeschaltet (`ENV DisableGitVersionTask=true`, gilt auch für den Build durch `dotnet ef`). Die Version kommt als Build-Arg `APP_VERSION`, den `docker.yml` aus GitVersion berechnet (`dotnet msbuild -t:GetVersion -getProperty:GitVersion_FullSemVer`). Ohne Argument zeigt die App `dev`.
- Alle CI-Jobs, die GitVersion brauchen, checken mit `fetch-depth: 0` aus.

## Betrachtete Optionen
### Option A: Version von Hand in `Directory.Build.props`
**Pro:** keine Abhängigkeit, kein Git nötig · **Contra:** wird vergessen, weicht von den Tags ab
### Option B: GitVersion.MsBuild + Build-Arg für Docker (gewählt)
**Pro:** Tag ist die einzige Quelle, `main` zählt automatisch hoch · **Contra:** volle Historie in CI nötig, Sonderweg für Docker
### Option C: `.git` ins Docker-Build-Context kopieren
**Pro:** ein einheitlicher Weg · **Contra:** größerer Context, Cache-Invalidierung bei jedem Commit, shallow Clone in CI müsste vertieft werden

## Konsequenzen
- Leichter: Release = Tag setzen; die Anzeige in der UI stimmt mit dem Tag überein.
- Schwerer: Lokal und in CI braucht der Checkout alle Tags (`git fetch --tags`); ein flacher Clone bricht den Build.
- Später prüfen: Builds auf `main` zeigen Zwischenstände wie `1.12.1-3`; falls Releases nur noch exakt getaggt angezeigt werden sollen, `GitVersion.yml` anpassen.

## Nachtrag 2026-12-07: Minor-Version pro Merge auf `main`
**Kontext:** Jeder Stand auf `main` soll eine eigene, getaggte Minor-Version bekommen (`1.26.0` → `1.27.0` → `1.28.0`), statt Zwischenstände wie `1.26.1-3` zu zeigen. GitVersion rechnet immer ab dem letzten Tag; ohne neuen Tag würden zwei Merges beide `1.27.0-N` ergeben.

**Entscheidung:**
- `GitVersion.yml`: `calculation.branches.main.increment: Minor` (Konfigurationsformat v7, seit `GitVersion.MsBuild` 7.x).
- `docker.yml` hat einen vorgeschalteten Job `tag`: Nach grünem „Build & Test“ auf `main` berechnet er `GitVersion_MajorMinorPatch` und setzt den Tag ohne Präfix auf den getesteten Commit (`contents: write`, nur dieser Job). Ist der Commit schon getaggt, tut er nichts (idempotent bei Re-Run und `workflow_dispatch`). Der Job `image` läuft danach (`needs: tag`) und baut mit der exakten Version als `APP_VERSION`.
- Bewusst im selben Workflow statt in einem eigenen: Zwei Workflows auf dasselbe `workflow_run`-Ereignis liefen parallel, und das Image könnte vor dem Tag mit einer Zwischenversion gebaut werden. Die `concurrency`-Gruppe `docker-main` serialisiert aufeinanderfolgende Merges, sodass jeder Commit nacheinander seine Version bekommt.

**Konsequenzen:**
- Jeder Merge nach `main`, der CI besteht, erhöht die Minor-Version, auch Dependabot-Updates. Die Minor-Nummer wird dadurch schnell hochgezählt; Patch bleibt 0. Eine Major-Erhöhung oder ein gezielter Sprung geschieht weiterhin per Hand-Tag bzw. `+semver: major` in der Commit-Message.
- Tags entstehen nur nach grünem CI; Commits mit rotem CI bekommen keinen Tag, die Nummer der nächsten Version ist dieselbe.
- Der Tag-Push mit `GITHUB_TOKEN` löst keine weiteren Workflows aus. Sollen Tags später Releases auslösen, braucht es ein PAT oder `workflow_dispatch`.
- Schlägt der Tag-Job fehl, wird kein Image gebaut (`needs: tag`); der Fehler ist damit sichtbar statt eine falsche Version auszuliefern.
- Der Punkt „Später prüfen“ oben ist damit entschieden.
