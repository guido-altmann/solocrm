# SoloCRM – Spezifikation

> **Arbeitstitel:** SoloCRM (frei umbenennbar; Namespace-Präfix `SoloCrm`)
> **Status:** v1.32 · **Stand:** 2026-12-22 · **Owner:** Guido Altmann

Dieses Dokument ist die fachliche und technische Referenz für die Entwicklung. Architekturentscheidungen stehen ausführlich in `docs/adr/`, Arbeitsanweisungen für Claude Code in `/CLAUDE.md`, die abgeschlossenen MVP-Iterationen in `docs/iterations/`; der Backlog nach dem MVP liegt im Jira-Projekt `SOL` (siehe Kap. 8).

---

## 1. Vision & Scope

### 1.1 Vision
Ein schlankes, selbst gehostetes CRM für Einzelunternehmer und Freelancer. Es bündelt alle Kontakte, Projektanfragen und Follow-ups an einem Ort und ist ohne Schulung bedienbar.

### 1.2 Zweck des Projekts
1. **Eigenbedarf:** Das CRM ersetzt die bisherige Lösung (HubSpot Free / Notizen) im Tagesgeschäft.
2. **Lernprojekt:** Die zentralen CRM-Mechaniken (Timeline, Audit, Suche, Outbox/Webhooks) werden bewusst selbst implementiert und verstanden.
3. **Referenzprojekt:** Das Repository ist öffentlich zeigbar. Dazu gehören saubere Architektur, ADRs, Tests, CI/CD und README.

### 1.3 Ziele
- **Z1:** Kein Follow-up geht verloren. Die Ansicht „Heute“ zeigt täglich alles Fällige.
- **Z2:** Die Pipeline mit offenen Anfragen, Phasen und Potenzial ist auf einen Blick sichtbar.
- **Z3:** Pro Kontakt, Organisation und Anfrage gibt es eine vollständige, chronologische Historie.
- **Z4:** Das System ist über REST-API und Webhooks automatisierbar, z. B. mit n8n.
- **Z5:** Die Bedienung ist maximal einfach: Quick-Add, Command Palette, Inline-Editing.

### 1.4 Nicht-Ziele (bewusst ausgeschlossen)
- Multi-Tenancy, Teams, Rollen- und Rechtemodell
- Marketing-Automation, Newsletter, Kampagnen
- Rechnungsstellung und Buchhaltung
- Native Mobile App (responsive Web reicht)
- Frei konfigurierbare Objekttypen oder mehrere Pipelines
- Mehrsprachige UI (die UI ist Deutsch; Code und Bezeichner sind Englisch)

### 1.5 Erfolgskriterien
- Ein neuer Kontakt mit Notiz ist in **< 30 Sekunden** erfasst.
- Typische Listen- und Suchabfragen dauern **< 200 ms** bei 10.000 Kontakten.
- Das CRM ist **im täglichen Einsatz**, und die bisherige Lösung ist abgelöst.
- Das Repo enthält README, ADRs, grüne CI mit Unit- und Integrationstests und ein reproduzierbares Deployment.

---

## 2. Fachliches Domänenmodell

### 2.1 Überblick

```mermaid
erDiagram
    ORGANIZATION ||--o{ CONTACT : "beschäftigt"
    ORGANIZATION ||--o{ OPPORTUNITY : "Endkunde"
    ORGANIZATION ||--o{ OPPORTUNITY : "Vermittler"
    CONTACT ||--o{ OPPORTUNITY : "Ansprechpartner"
    STAGE ||--o{ OPPORTUNITY : "Phase"
    CONTACT ||--o{ ACTIVITY : ""
    ORGANIZATION ||--o{ ACTIVITY : ""
    OPPORTUNITY ||--o{ ACTIVITY : ""
    CONTACT ||--o{ TASK : ""
    ORGANIZATION ||--o{ TASK : ""
    OPPORTUNITY ||--o{ TASK : ""
    TAG }o--o{ CONTACT : ""
    TAG }o--o{ ORGANIZATION : ""
    TAG }o--o{ OPPORTUNITY : ""
```

**Kernidee:** Die Domäne bildet den Freelancer-Alltag ab. Es gibt **Endkunden** und **Vermittler** (Agenturen, Personaldienstleister). Ein „Deal“ ist eine **Projektanfrage oder ein Angebot** mit flexiblem Preismodell (Stundensatz, Tagessatz, Festpreis oder monatlicher Retainer), Laufzeit und Remote-Anteil. Beziehungen sind **typisiert** und nicht generisch (siehe ADR-005).

### 2.2 Gemeinsame Konventionen für alle Entitäten
| Feld | Typ | Regel |
|---|---|---|
| `Id` | `Guid` | UUIDv7 (`Guid.CreateVersion7()`), zeitlich sortierbar |
| `CreatedAt`, `UpdatedAt` | `DateTimeOffset` | UTC, gesetzt durch EF-Interceptor |
| `IsArchived` | `bool` | Weiches Ausblenden (kein Löschen); nur bei Contact, Organization, Opportunity |
| `CustomProperties` | `jsonb` | Eigene Felder (Key → typisierter Wert) nach den `PropertyDefinition`s des Entitätstyps; nur bei Contact, Organization, Opportunity (2.7, SOL-11; bis dahin `ExtraFields`) |

**Löschen:** Archivieren ist der Normalfall. Hartes Löschen gibt es nur explizit, z. B. bei einem DSGVO-Löschwunsch (siehe US-20).

### 2.3 Entitäten

#### Organization
| Feld | Typ | Pflicht | Hinweis |
|---|---|---|---|
| Name | string(200) | ✅ | |
| Type | enum `OrganizationType` | ✅ | `Client`, `Agency`, `Partner`, `Other`; Default: `Other` |
| Website | string(500) | | URL-Validierung |
| Phone | string(50) | | zentrale Telefonnummer (SOL-49) |
| Email | citext(320) | | allgemeine E-Mail-Adresse, z. B. `info@…`; Formatprüfung wie beim Kontakt, aber **nicht** eindeutig (SOL-49); Rückfallebene beim Mail-Abgleich (SOL-50) |
| Address | Value Object `Address`? | | Anschrift, siehe unten; `Address.City` ersetzt das frühere Feld `City` (Spalte `city`) |
| Notes | text | | Freitext-Stammnotiz (Verlauf läuft über Activities); höchstens 100.000 Zeichen |

#### Contact
| Feld | Typ | Pflicht | Hinweis |
|---|---|---|---|
| FirstName | string(100) | | |
| LastName | string(100) | ✅* | *mindestens FirstName **oder** LastName |
| Email | string(320) | | eindeutig (case-insensitive), falls gesetzt |
| Phone | string(50) | | |
| JobTitle | string(150) | | Rolle, z. B. „Recruiterin“, „CTO“ |
| LinkedInUrl | string(500) | | |
| OrganizationId | Guid? | | Kontakt ohne Organisation erlaubt |
| Source | enum `LeadSource` | | `LinkedIn`, `ProjectPortal`, `Referral`, `Website`, `Event`, `Other` |
| Address | Value Object `Address`? | | Anschrift, siehe unten |

**Value Object `Address`** (EF Core Complex Type wie `Pricing`, ADR-011; `null`, wenn alle Felder leer sind)
| Feld | Typ | Hinweis |
|---|---|---|
| Street | string(200)? | Straße inkl. Hausnummer |
| Street2 | string(200)? | Adresszusatz (c/o, Gebäude, Postfach) |
| PostalCode | string(20)? | ohne Formatprüfung (international) |
| City | string(100)? | |
| Region | string(100)? | Bundesland, Kanton, State |
| CountryCode | string(2)? | ISO 3166-1 Alpha-2 (`DE`, `AT`, `CH` …); Anzeige und Auswahl mit deutschem Namen aus fester Liste |

#### Opportunity (Projektanfrage / Angebot)
| Feld | Typ | Pflicht | Hinweis |
|---|---|---|---|
| Title | string(200) | ✅ | z. B. „.NET-Architekt Migration Azure“ |
| StageId | Guid | ✅ | Default: erste offene Stage |
| ClientOrganizationId | Guid? | | Endkunde (kann anfangs unbekannt sein) |
| AgencyOrganizationId | Guid? | | Vermittler (optional) |
| PrimaryContactId | Guid? | | Ansprechpartner |
| ReceivedOn | DateOnly | ✅ | Eingangsdatum („Eingegangen am“); Default heute in `App__TimeZone`, nicht in der Zukunft, nachträglich änderbar. Fachliche Auswertungen (Sortierung, „eingeschlafen“) nutzen dieses Datum, `CreatedAt` bleibt der technische Erfassungszeitpunkt |
| **Pricing** | Value Object `Pricing`? | | Preismodell + Betrag, siehe unten |
| StartDate | DateOnly? | | |
| **Duration** | Value Object `Duration`? | | Laufzeit mit Einheit, siehe unten |
| Utilization | int? | | Auslastung in % (0–100); nur relevant für Stunden-/Tagessatz |
| RemotePercentage | int? | | 0–100; gewichtet bei zwei Sätzen Remote- und Vor-Ort-Satz (SOL-17) |
| Source | enum `LeadSource` | | |
| LostReason | enum `LostReason`? | | nur bei Stage-Status `Lost`: `Price`, `Timing`, `OtherCandidate`, `ProjectCancelled`, `NoResponse`, `DeclinedByMe`, `Other` |
| ClosedAt | DateTimeOffset? | | gesetzt beim Wechsel auf `Won` / `Lost`; beim Wiedereröffnen (Wechsel zurück auf eine offene Stage) werden `ClosedAt` und `LostReason` geleert |

**Value Object `Pricing`** (EF Core Complex Type, siehe ADR-011)
| Feld | Typ | Hinweis |
|---|---|---|
| Model | enum `PricingModel` | `Hourly` (**Default**), `Daily`, `FixedPrice`, `Retainer` |
| Amount | decimal(12,2) | Bedeutung abhängig vom Modell (siehe Tabelle); mit `OnSiteAmount` der Remote-Satz |
| Currency | string(3) | ISO 4217, Default `EUR` |
| OnSiteAmount | decimal(12,2)? | optionaler Vor-Ort-Satz (SOL-17), nur bei `Hourly` und `Daily`; `null` = ein Satz für alles |

**Satz-Varianten (SOL-17):** Stunden- und Tagessätze können neben dem Remote-Satz (`Amount`) einen Vor-Ort-Satz (`OnSiteAmount`) tragen. Bewertet wird dann mit dem **Mischsatz** = `Amount` × `RemotePercentage`/100 + `OnSiteAmount` × (100 − `RemotePercentage`)/100; fehlt `RemotePercentage`, zählt die Anfrage als 100 % remote (nur `Amount`). Ohne `OnSiteAmount` ist der Mischsatz `Amount`, bestehende Anfragen behalten ihren Wert. Bei Festpreis und Retainer gibt es keinen Vor-Ort-Satz; beim Wechsel auf diese Modelle wird er verworfen (wie die Auslastung). Anzeige: „95 €/h remote · 110 €/h vor Ort“. Ein Vor-Ort-Satz ohne Betrag ist ein Validierungsfehler; Leeren des Betrags leert auch den Vor-Ort-Satz.

| PricingModel | Bedeutung von `Amount` | Anzeige (Beispiel) |
|---|---|---|
| `Hourly` | Stundensatz | 95 €/h |
| `Daily` | Tagessatz | 760 €/Tag |
| `FixedPrice` | Gesamtpreis | 8.000 € fix |
| `Retainer` | Monatlicher Betrag | 2.500 €/Monat |

**Value Object `Duration`** (EF Core Complex Type)
| Feld | Typ | Hinweis |
|---|---|---|
| Value | int | > 0 |
| Unit | enum `DurationUnit` | `Days`, `Weeks`, `Months` |

`Duration = null` bedeutet „offen / unbefristet“.

**Abgeleiteter Wert `EstimatedValue`** (nur berechnet, nicht gespeichert; Domain-Methode, vollständig unit-getestet):

Umrechnung der Laufzeit in Arbeitstage bzw. Monate:
- `Days` → *Value* Arbeitstage
- `Weeks` → *Value* × 5 Arbeitstage
- `Months` → *Value* × 20 Arbeitstage bzw. *Value* Monate
- Für Retainer bei Angabe in Tagen/Wochen: Monate = Arbeitstage / 20, auf ganze Monate aufgerundet.

| PricingModel | Formel | Fehlende Angaben |
|---|---|---|
| `Hourly` | Mischsatz × `HoursPerDay` × Arbeitstage × Utilization/100 | Utilization fehlt → 100 %; Duration fehlt → `null` |
| `Daily` | Mischsatz × Arbeitstage × Utilization/100 | wie Hourly |
| `FixedPrice` | Amount | unabhängig von der Laufzeit |
| `Retainer` | Amount × Monate | Duration fehlt → Amount × `RetainerValuationMonths` |

Einstellungen (Settings, mit Defaults): `HoursPerDay` = 8, `RetainerValuationMonths` = 12, `DefaultCurrency` = EUR, `DefaultPricingModel` = Hourly.
Zusätzlich wird für Retainer der **monatlich wiederkehrende Umsatz (MRR)** separat ausgewiesen (Pipeline-Summen, Kennzahlen S7).

#### Stage
| Feld | Typ | Hinweis |
|---|---|---|
| Name | string(100) | |
| SortOrder | int | |
| Status | enum `StageStatus` | `Open`, `Won`, `Lost` |

**Seed-Daten:** Neu (Open) → Beworben (Open) → Im Gespräch (Open) → Angebot (Open) → Gewonnen (Won) → Verloren (Lost).
Es muss immer mindestens je eine Stage mit `Won` und mit `Lost` existieren, außerdem mindestens eine offene Stage (sonst lassen sich keine Anfragen anlegen).
Beim Löschen einer Stage mit zugeordneten Anfragen muss die Ziel-Stage denselben Status haben; die Anfragen werden einzeln über den Stage-Wechsel umgehängt (Audit und Event je Anfrage).

#### Activity
| Feld | Typ | Hinweis |
|---|---|---|
| Type | enum `ActivityType` | `Note`, `Call`, `Meeting`, `Email`, `ApplicationSent` |
| OccurredAt | DateTimeOffset | Default: jetzt; rückdatierbar, nicht in der Zukunft (5 min Toleranz) |
| Subject | string(200)? | |
| Body | text | Pflicht, höchstens 100.000 Zeichen; Markdown erlaubt (gerendert mit Markdig, ohne Roh-HTML; Links nur http(s)/mailto; Bilder werden nicht geladen, sondern als Link mit Alt-Text angezeigt; sieht eine Link-Beschriftung wie eine andere URL aus, wird das Ziel dahinter angezeigt). Importierte E-Mails werden vor der Bereinigung auf 1 Mio. Zeichen und danach auf diese Länge gekürzt |
| ContactId / OrganizationId / OpportunityId | Guid? | **mindestens einer** gesetzt |
| Origin | enum `ActivityOrigin` | `Manual` (Default), `Mail` (aus dem verbundenen Postfach importiert, ADR-013) oder `Enrichment` (übernommenes Firmenprofil aus der Anreicherung, ADR-016; Typ `Note`) |
| Direction | enum `ActivityDirection`? | `Inbound` / `Outbound`; nur bei `Origin = Mail` gesetzt (Check-Constraint) |

Bei importierten E-Mails (`Origin = Mail`) werden Betreff und Text nicht in den `AuditEntry` übernommen, da sie bereits an der Activity stehen (ADR-013).

Activities lassen sich bearbeiten (Art, Zeitpunkt, Betreff, Text; die Bezüge bleiben unverändert) und hart löschen (das Löschen wird als AuditEntry `Deleted` protokolliert); ein Archivieren gibt es nicht. Wird ein Bezugsobjekt hart gelöscht, werden seine Activities mitgelöscht (`ON DELETE CASCADE`, Vorbereitung für US-20).

#### TaskItem
(Der Name vermeidet die Kollision mit `System.Threading.Tasks.Task`.)
| Feld | Typ | Hinweis |
|---|---|---|
| Title | string(200) | ✅ |
| DueDate | DateOnly? | |
| CompletedAt | DateTimeOffset? | `null` = offen |
| ContactId / OrganizationId / OpportunityId | Guid? | optional (freie Tasks erlaubt) |

Titel und Fälligkeit sind bearbeitbar; Tasks lassen sich hart löschen (AuditEntry `Deleted`). Beim harten Löschen eines Kontakts werden seine Tasks mitgelöscht (US-20); bei Organisation und Anfrage wird der Bezug geleert.

#### Tag
| Feld | Typ | Hinweis |
|---|---|---|
| Name | citext(50) | ✅ eindeutig (case-insensitive); Leerraum wird normalisiert („ Kunde   A “ → „Kunde A“) |
| Color | string(7) | Hex aus einer festen Palette von 12 Farben; weiße Schrift hat auf jeder Farbe einen Kontrast ≥ 4,5:1 (hell und dunkel); neue Tags bekommen reihum die Farbe nach der des zuletzt angelegten Tags |
| Sequence | long | fortlaufende Nummer, von der Datenbank vergeben (Identity); bestimmt „zuletzt angelegt“, weil `CreatedAt` und UUIDv7 bei Tags derselben Millisekunde nicht ordnen. Der Import speichert neue Tags einzeln, damit die Nummer der Anlagereihenfolge folgt |

n:m-Beziehungen zu Contact, Organization und Opportunity über drei typisierte Join-Tabellen (`contact_tags`, `organization_tags`, `opportunity_tags`, `ON DELETE CASCADE`). Neue Tags entstehen inline in der Chip-Eingabe („Neu anlegen: …“); ein Name, der sich nur in Groß-/Kleinschreibung unterscheidet, verwendet den bestehenden Tag. Zuordnungen werden als `Updated` des Datensatzes mit dem Feld `Tags` auditiert (alter bzw. neuer Wert = Tag-Name), erscheinen aber nicht in der Timeline (2.5). Beim Löschen eines Tags werden seine Zuordnungen einzeln entfernt, sodass jeder betroffene Datensatz seinen AuditEntry erhält.

### 2.4 Technische / unterstützende Entitäten
| Entität | Zweck | Felder (Kern) |
|---|---|---|
| **AuditEntry** | Änderungshistorie → Timeline | EntityType, EntityId, Action (`Created`/`Updated`/`Deleted`/`Archived`), Changes (jsonb: `[{field, old, new}]`), OccurredAt |
| **OutboxMessage** | Zuverlässiger Event-Versand (Webhooks) | Type, Payload (jsonb), OccurredAt, ProcessedAt?, Attempts, NextAttemptAt, LastError |
| **WebhookSubscription** | Ziel-URLs für Events | Name, Url, Events (text[]), ProtectedSecret (per Data Protection verschlüsselt), IsActive |
| **WebhookDelivery** | Versandprotokoll (30 Tage) | SubscriptionId, EventId (= Outbox-Id bzw. Id des Test-Pings, kein FK), EventType, Attempt, StatusCode?, DurationMs, Error?, AttemptedAt, Succeeded |
| **AppSetting** | Anwenderseitige Einstellungen (Key/Value, typisiert gelesen über `IAppSettings`) | Key, Value (jsonb), UpdatedAt – z. B. `HoursPerDay`, `RetainerValuationMonths`, `DefaultPricingModel`, `DefaultCurrency`, `StaleOpportunityDays`, `UpcomingTaskDays` |
| **MailMessage** | Verknüpft eine importierte E-Mail mit ihrer Activity und verhindert Dubletten (ADR-013); ohne Inhalt | ActivityId (FK, `ON DELETE CASCADE`), Provider, ExternalId, InternetMessageId (eindeutig je Provider), Folder (`Inbox`/`Sent`) |
| **MailSyncState** | Fortsetzungspunkt des Mail-Abgleichs je Provider und Ordner | Provider, Folder, DeltaToken?, LastSyncedAt? |
| **MailConnection** | Das verbundene Postfach (ADR-013): Provider (eindeutig), Account, `ProtectedRefreshToken` (per Data Protection verschlüsselt), ConnectedAt, LastSyncedAt?, LastError?, IsReconnectRequired | Provider, Account, ProtectedRefreshToken, ConnectedAt, LastSyncedAt?, LastError?, IsReconnectRequired (Anmeldung abgelehnt; Abgleich pausiert bis zum erneuten Verbinden, SOL-34) |
| **ActivitySummary** | KI-Zusammenfassung der Activities eines Datensatzes (SOL-14, ADR-017; 3.5); abgeleitet, nicht auditiert, nicht in der Auskunft | ContactId? / OrganizationId? / OpportunityId? (genau einer, je höchstens eine Zusammenfassung, `ON DELETE CASCADE`), Text (Markdown), SourceFingerprint (SHA-256 über Id und `UpdatedAt` aller Activities im Umfang), ActivityCount, Model, InputTokens?, OutputTokens? |
| **CalendarFeed** | Geheimes Token des abonnierbaren ICS-Feeds der Tasks (SOL-6); höchstens ein Eintrag, Neuerzeugen ersetzt ihn | TokenHash (SHA-256, eindeutig), LastUsedAt? (höchstens minütlich aktualisiert) |
| **NextcloudConnection** | Die verbundene Nextcloud (ADR-014), höchstens ein Eintrag | ServerUrl, UserName, ProtectedAppPassword (per Data Protection verschlüsselt), AddressBookHref?, TaskListHref?, TaskSyncToken? (RFC 6578, Fortsetzungspunkt der Eingangsphase), ConnectedAt, LastSyncedAt?, LastError?, IsCredentialRejected (nach `401` pausiert, bis neue Zugangsdaten gespeichert werden) |
| **NextcloudSyncItem** | Zuordnung eines Datensatzes zu seiner Kopie in Nextcloud (ADR-014); **ohne** FK, damit die Zeile ein hartes Löschen überdauert, bis die Kopie entfernt ist | EntityType (`Contact`/`Task`), EntityId (eindeutig je Typ), Href, ETag?, ContentHash (SHA-256 der zuletzt gesendeten Payload) |
| **PropertyDefinition** | Definition eines eigenen Feldes (2.7, SOL-11, ADR-018) | EntityType (`Contact`/`Organization`/`Opportunity`), Key (unveränderlich, eindeutig je Typ), Label (eindeutig je Typ, case-insensitive), Type (unveränderlich), Options (`text[]`, nur bei `Select`), SortOrder, IsSystem |
| **ApiKey** | Zugriff auf die REST-API | Name, Prefix (8 zufällige Zeichen, Key-Format `scrm_<prefix>_<64 hex>`), KeyHash (SHA-256), CreatedAt, LastUsedAt? (höchstens minütlich aktualisiert), RevokedAt? |

### 2.5 Timeline-Regeln
Die Timeline eines Objekts ist ein chronologischer Strom, absteigend sortiert, aus:
1. Activities, die direkt auf das Objekt verweisen,
2. Tasks (angelegt / erledigt),
3. relevanten AuditEntries (Anlage, Stage-Wechsel, Änderung von Schlüsselfeldern). Die Anlage erscheint als „Angelegt“; in der aggregierten Organisations-Timeline nur für Anfragen, nicht für die Kontakte der Organisation.

Aus dem Postfach importierte E-Mails (`Origin = Mail`) erscheinen als „E-Mail eingegangen“ bzw. „E-Mail gesendet“ mit dem Hinweis „aus dem Postfach“; sie lassen sich nicht bearbeiten, aber löschen (ADR-013). Passt keine Adresse einer Mail auf einen Kontakt, aber genau eine auf die E-Mail-Adresse einer nicht archivierten Organisation, bezieht sich die Mail auf diese Organisation und erscheint direkt in deren Timeline (SOL-50, Nachtrag zu ADR-013).

Aus der Anreicherung übernommene Felder (ADR-016, SOL-45) erscheinen in der Timeline der Organisation als eigener Eintrag „Angereichert aus <Quelle>“ (Host der Quellen, z. B. „beispiel.de“) mit „Feld: alt → neu“ zum Zeitpunkt der Übernahme. Der Eintrag stammt aus der angenommenen `EnrichmentSuggestion`, nicht aus dem Audit-Log; der Altwert ist der Wert zum Zeitpunkt des Vorschlags. Das Audit-Log schreibt die Änderung unabhängig davon wie jede andere. Das Firmenprofil erscheint als Notiz (`Origin = Enrichment`) mit dem Hinweis „aus der Anreicherung“; sie bleibt bearbeitbar und löschbar. Kontakte und Chancen haben keine solchen Einträge.

**Aggregation:**
- **Organization-Timeline** enthält zusätzlich die Einträge ihrer Contacts und Opportunities (Kennzeichnung „via Max Mustermann“).
- **Opportunity-Timeline** enthält nur Einträge mit direktem Bezug.
- **Contact-Timeline** enthält direkte Einträge plus Einträge von Opportunities, bei denen der Kontakt `PrimaryContact` ist.
- Maßgeblich ist die **aktuelle** Zuordnung (z. B. heutige Kontakte einer Organisation). Ein Eintrag, der direkt und über das Umfeld verknüpft ist, erscheint nur einmal (ohne „via“).
- Die Timeline wird per Cursor geladen („Mehr laden“); Umsetzung und Konfiguration der sichtbaren Felder siehe ADR-006.

**Audit-Felder, die in der Timeline erscheinen:** Stage, Pricing (Modell/Betrag/Vor-Ort-Satz), Duration, OrganizationId (Kontakt wechselt Firma), IsArchived. Alle übrigen Änderungen werden auditiert, aber in der Timeline nicht angezeigt.

### 2.6 Domain Events
| Event | Auslöser | Konsumenten |
|---|---|---|
| `ContactCreated` | Anlage Contact | Outbox (Webhook) |
| `ContactDeleted` | DSGVO-Löschung eines Contacts (US-20); nur die Id | Outbox (z. B. Löschung in HubSpot über n8n) |
| `OrganizationCreated` | Anlage Organization | Outbox |
| `OpportunityCreated` | Anlage Opportunity | Outbox |
| `OpportunityStageChanged` | Stage-Wechsel | Outbox; setzt `ClosedAt` bei Won/Lost |
| `TaskCompleted` | Task erledigt | Outbox |
| `TaskReopened` | Erledigter Task wieder geöffnet (z. B. Undo) | Outbox |
| `ActivityLogged` | Activity erfasst | Outbox |

Events werden in der Entität gesammelt (`AddDomainEvent`) und **innerhalb derselben Transaktion** in die Outbox geschrieben (ADR-006, ADR-010).

### 2.7 Eigene Felder (Custom Properties, SOL-11, ADR-018)
Kontakte, Organisationen und Anfragen haben neben den festen Feldern **eigene Felder**, die ich in den Einstellungen je Entitätstyp definiere. Die Definition steht in `PropertyDefinition` (2.4), die Werte stehen als JSON-Objekt in der Spalte `custom_properties` des Datensatzes (Key → Wert). Leere Werte werden nicht gespeichert.

**Typen**
| Typ | UI | Wert in jsonb | Regeln |
|---|---|---|---|
| `Text` | einzeiliges Feld | String | höchstens 500 Zeichen, getrimmt |
| `LongText` | mehrzeiliges Feld | String | höchstens 10.000 Zeichen, getrimmt, ohne Markdown |
| `Number` | Zahlenfeld | Zahl | Dezimalzahl, höchstens 4 Nachkommastellen, Betrag < 10^12 |
| `Date` | Datumsauswahl | String `YYYY-MM-DD` | Datum ohne Uhrzeit |
| `Boolean` | Checkbox | `true` | nicht angehakt = Key fehlt |
| `Select` | Auswahlliste | String | genau eine der Optionen (Groß-/Kleinschreibung egal, gespeichert in der Schreibweise der Option) |
| `Url` | Feld mit Link | String | absolute `http`/`https`-URL, höchstens 500 Zeichen |

**Definitionen**
- **Label** 1–100 Zeichen, eindeutig je Entitätstyp (case-insensitive). **Key** wird beim Anlegen aus dem Label abgeleitet (ASCII, camelCase, Umlaute transkribiert: „Branche“ → `branche`, „Größe (MA)“ → `groesseMa`; belegt → `…2`, auch durch gespeicherte Werte ohne Definition, damit diese nicht unter dem neuen Feld wieder auftauchen) und ist danach unveränderlich; Muster `^[a-zA-Z][a-zA-Z0-9]{0,49}$`. Der Key ist die Adresse in der REST-API und wird in den Einstellungen angezeigt.
- **Typ** ist nach dem Anlegen unveränderlich (stattdessen neues Feld anlegen).
- **Optionen** (`Select`): 1–50, je 1–100 Zeichen, eindeutig (case-insensitive). Beim Ändern nennt jede Option ihre bisherige Schreibweise (neu: keine); eine umbenannte Option schreibt die Werte der Datensätze um (auch vertauschte Namen); eine Option, die noch verwendet wird, lässt sich nicht entfernen (Meldung mit Anzahl).
- **Reihenfolge** frei wählbar, gilt für Detailansicht, API-Ausgabe und Auskunft. Höchstens 50 Definitionen je Entitätstyp.
- **Löschen** entfernt das Feld und seine Werte aus allen Datensätzen (auch archivierten); der Dialog nennt die Anzahl betroffener Datensätze. Die Werte werden über die Entitäten entfernt, also mit Audit-Eintrag je Datensatz.
- **Systemfelder** (`IsSystem`) werden per Migration angelegt, weil Code sie beschreibt. Label und Reihenfolge sind änderbar, Löschen nicht; Werte sind wie bei jedem Feld bearbeitbar.

| Key | Label | Typ | Entität | Geschrieben von |
|---|---|---|---|---|
| `LegalForm` | Rechtsform | `Text` | Organization | Anreicherung (9.3) |
| `RegisterCourt` | Registergericht | `Text` | Organization | Anreicherung |
| `RegisterNumber` | Registernummer | `Text` | Organization | Anreicherung |
| `ManagingDirectors` | Geschäftsführung | `LongText` | Organization | Anreicherung |
| `VatId` | USt-IdNr. | `Text` | Organization | Anreicherung |
| `HubSpotRecordId` | HubSpot-ID | `Text` | Contact, Organization | CSV-Import (Wiedererkennung) |

**Migration der `ExtraFields`:** Die Spalte `extra_fields` wird in `custom_properties` umbenannt; die Systemfelder werden angelegt. Für jeden weiteren Key, der in Bestandsdaten vorkommt, entsteht eine `Text`-Definition mit dem Key als Label, einsortiert nach den Systemfeldern. Keys, die nicht dem Key-Muster entsprechen oder sich nur in Groß-/Kleinschreibung von einem anderen Key oder Label unterscheiden, bekommen keine Definition; ihre Werte bleiben gespeichert, werden aber ignoriert. Alle Bestandswerte sind Strings und bleiben unverändert gültig (Werte über 500 Zeichen in `Text`-Feldern bleiben stehen, bis sie bearbeitet werden).

**Pflege und Anzeige:** In der Detailansicht (S5) stehen alle Definitionen des Typs in ihrer Reihenfolge in der Karte „Weitere Felder“ direkt unter den festen Stammdaten, inline editierbar wie diese (Zahl mit deutschem Dezimalkomma, Datum als Datumsfeld, Auswahlliste mit „leeren“, URL als Link in neuem Tab, Ja/Nein als Checkbox, die sofort speichert); leere Felder sind sichtbar. Ohne Definitionen fehlt die Karte. Nach einer übernommenen Anreicherung lädt die Karte neu. In den Anlege-Dialogen gibt es keine eigenen Felder. Werte ohne Definition (nur bei Schreibzugriffen an der Anwendung vorbei oder nach der Migration möglich) werden ignoriert; nur die DSGVO-Auskunft führt sie mit dem Key als Bezeichnung auf, weil sie gespeicherte Daten sind, und die Volltextsuche findet sie, weil sie die ganze Spalte indexiert.

**Audit und Timeline:** Änderungen erscheinen im Audit-Log als Diff der Spalte `CustomProperties` (alter und neuer JSON-Wert); in der Timeline erscheinen sie nicht (2.5).

**Suche:** String- und Zahlwerte gehen mit Gewicht C in `search_vector` ein (`jsonb_to_tsvector`, 7.4), d. h. Palette, Listen und API-Suche finden z. B. eine USt-IdNr. oder eine Branche. Das gilt auch für Werte ohne Definition; der Treffer zeigt dann keinen sichtbaren Wert, was als selten (nur Altdaten) hingenommen wird.

**Listenfilter** (S3, S4; Anfragen nur in der REST-API, weil die Oberfläche keine Anfragenliste hat): Filter „Feld“ mit einer Definition und einer Bedingung (je Feld eine; eine neue Bedingung ersetzt die alte), aktive Filter als Chips: bei `Select` eine Option, bei `Boolean` „ja“/„nein“, bei allen Typen „ausgefüllt“/„leer“. Mehrere Feld-Filter sind UND-verknüpft. Archivierte Datensätze zählen bei „leer“ wie alle anderen; ob sie in der Liste erscheinen, regelt weiter „Archivierte anzeigen“. Ein Filter mit unbekanntem Feld oder ungültigem Wert ist ein Validierungsfehler.

**REST-API** siehe 5, **DSGVO-Auskunft** siehe US-19: Abschnitt `customProperties` mit Key, Label und Wert je ausgefülltem Feld (ersetzt `extraFields`).

---

## 3. UI & UX

### 3.1 Prinzipien
1. **Quick-Add überall:** Shortcut `N` oder Button → minimaler Dialog; nur der Name ist Pflicht.
2. **Command Palette** (`Ctrl/Cmd + K`): globale Suche + Aktionen („Neuer Kontakt“, „Gehe zu Pipeline“).
3. **Inline-Editing** in Detailansichten (Klick auf Feld → Bearbeiten → Enter/Blur speichert).
4. **Wenige Pflichtfelder:** optionale Felder sind eingeklappt bzw. erst nach Anlage sichtbar.
5. **Eine Timeline pro Objekt**, oben ein Eingabefeld „Notiz hinzufügen…“ mit Typ-Auswahl.
6. **Tastaturbedienbarkeit** für alle Kernaktionen.
7. **Konsistenz:** MudBlazor-Standardkomponenten, ein Theme, Hell-/Dunkelmodus.

### 3.2 Tastenkürzel
| Kürzel | Aktion |
|---|---|
| `Ctrl/Cmd + K` | Command Palette (auch in Eingabefeldern und Dialogen) |
| `N` | Quick-Add (kontextabhängig: Kontakt / Organisation / Anfrage / Notiz) |
| `G` dann `H` / `P` / `K` / `O` | Gehe zu Heute / Pipeline / Kontakte / Organisationen (zweite Taste innerhalb von 1 s) |
| `?` | Übersicht der Tastenkürzel (statischer Dialog) |
| `Esc` | Dialog oder Palette schließen / Inline-Edit abbrechen |
| `Enter` / `F2` | Stammdatenfeld in der Detailansicht bearbeiten; `Enter` (mehrzeilig `Ctrl/Cmd + Enter`) speichert |

Außer `Ctrl/Cmd + K` wirken die Kürzel nur außerhalb von Eingabefeldern und Dialogen. In der Command Palette wählen `↑`/`↓` einen Eintrag, `Enter` öffnet ihn.

### 3.3 Screens (MVP)
| # | Screen | Route | Inhalt |
|---|---|---|---|
| S1 | **Heute** | `/` | Überfällige Tasks (rot), heute fällige Tasks, demnächst fällige Tasks (offen, fällig von morgen bis heute + N Tage, nach Fälligkeit sortiert; N = `UpcomingTaskDays`, Default 3, 0–30, bei 0 entfällt der Abschnitt; SOL-65), „eingeschlafene“ Anfragen (offen, nicht archiviert, seit mindestens N Kalendertagen keine direkte Activity bzw. ohne Activity seit dem Eingangsdatum `ReceivedOn`, Default 7), zuletzt bearbeitet (max. 10, ohne Archivierte); eingeklappt: Tasks ohne Termin. „Heute“ und alle Tagesgrenzen gelten in der konfigurierten Zeitzone (`App__TimeZone`, Default `Europe/Berlin`) |
| S2 | **Pipeline** | `/pipeline` | Kanban je offener Stage; Karten mit Titel, Endkunde/Vermittler, Preis im Modellformat (z. B. „95 €/h“, „2.500 €/Monat“), Tags, Tage seit letzter Activity (Definition wie S1); Klick öffnet die Detailansicht; Drag & Drop; je Spalte Summe `EstimatedValue` und – falls Retainer enthalten – Summe MRR; Won/Lost als Drop-Zonen |
| S3 | **Kontakte** | `/contacts` | Tabelle mit Suche (dieselbe tippfehlertolerante Suche wie die Command Palette), Filter (Organisation, Tags ODER-verknüpft, Quelle, eigene Felder nach 2.7), Sortierung, Paging (serverseitig) |
| S4 | **Organisationen** | `/organizations` | analog S3, Filter nach Typ |
| S5 | **Detailansicht** | `/contacts/{id}`, `/organizations/{id}`, `/opportunities/{id}` | Links Stammdaten mit dem Abschnitt „Weitere Felder“ (eigene Felder, 2.7) (inline editierbar ab It. 4; ersetzt dort den Bearbeiten-Dialog; bei Anfragen Preis und Laufzeit als Gruppe mit Live-Wert, Wechsel auf „Verloren“ fragt den Absagegrund ab; Archivieren im Kopf; bei Kontakten im Menü ⋮ „Daten exportieren (DSGVO)“ und „Endgültig löschen (DSGVO)“, getrennt vom Archivieren), Tags als Chip-Eingabe, verknüpfte Objekte, offene Tasks, bei Organisationen die Karte „Anreicherung“ (9.3); rechts die Karte „Zusammenfassung“ (3.5) und darunter die Timeline mit Eingabe; `N` fokussiert die Eingabe |
| S6 | **Einstellungen** | `/settings`, `/settings/{tab}` | In Tabs gegliedert (SOL-48); der aktive Tab steht im Pfad (`/settings` öffnet den ersten, ein unbekannter Tab liefert „Seite nicht gefunden“), ein Tab wird beim ersten Öffnen geladen und bleibt danach erhalten (Eingaben und ein laufender Import gehen beim Wechsel nicht verloren). Der Hinweis zur Microsoft-Anmeldung (`?mail=…`) wird nach dem Anzeigen aus der URL entfernt. Ab Breakpoint `lg` stehen die Karten in zwei Spalten, lange Karten über die volle Breite. **Pipeline** (`pipeline`): Stages (Reihenfolge, Name), Tags, Preis-Defaults (Modell, Währung, Stunden/Tag, Retainer-Bewertungszeitraum), Heute (Schwellwert „eingeschlafen“, Vorschau „demnächst fällig“ in Tagen). **Verbindungen** (`integrations`): E-Mail (Microsoft-365-Postfach verbinden und trennen, Status und „Jetzt abgleichen“; bei abgelaufener Anmeldung Hinweis „pausiert“ und „Neu verbinden“; die Anmeldung kehrt nach `/settings/integrations?mail=…` zurück, ADR-013), Nextcloud (Server-Adresse, Benutzername und App-Passwort; Status mit Anzahl der Kontakte im Adressbuch und der Aufgaben in der Liste, „Jetzt abgleichen“, „Zugangsdaten ändern“, „Verbindung trennen“ mit Hinweis, dass die Sammlungen in Nextcloud bleiben, ADR-014), Kalender-Feed (ICS-Abo der Tasks, SOL-6). **Schnittstellen** (`api`): API-Keys, Webhooks. **Daten** (`data`): Import. **Felder** (`fields`, zwischen Daten und Konto): eigene Felder je Entitätstyp (Karten Kontakte, Organisationen, Anfragen) mit Label, Key, Typ, Optionen, Kennzeichen „System“, Reihenfolge (Pfeile), Anlegen und Bearbeiten im Dialog (Typ nur beim Anlegen; Optionen mit Anzahl ihrer Verwendung, verwendete nicht entfernbar) und Löschen mit Bestätigung samt Anzahl ausgefüllter Datensätze (2.7). **Konto** (`account`): Links zu Passwort, 2FA und Passkeys unter `/Account/Manage`, statisch gerendert |
| S7 | **Kennzahlen** | `/dashboard` | Dashboard (SOL-10) mit vier Kennzahlen; Zeitraum wählbar (letzte 3, 6 oder 12 Monate, gesamt; Default 12 Monate, gerechnet ab heute in `App__TimeZone`). **Win-Rate** = gewonnen / (gewonnen + verloren) der im Zeitraum abgeschlossenen Anfragen (nach `ClosedAt`); Absagen mit `LostReason = DeclinedByMe` zählen nicht als verloren und werden separat genannt. **Ø Stundensatz** der im Zeitraum eingegangenen Anfragen (nach `ReceivedOn`) mit Stunden- oder Tagessatz, Tagessatz ÷ `HoursPerDay` = €/h, bei Vor-Ort-Satz der Mischsatz (SOL-17); zwei Werte: gewonnene Anfragen und alle Anfragen. **Pipeline-Wert** = Summe `EstimatedValue` der offenen Anfragen (heute, unabhängig vom Zeitraum), mit Anzahl offener Anfragen und davon ohne Wert. **MRR** = Summe der Monatsbeträge gewonnener Retainer, die heute laufen: ab `StartDate` (ohne: ab dem Tag des Gewinns) für `Duration` in Monaten (Tage/Wochen wie bei `EstimatedValue` auf Monate aufgerundet), ohne `Duration` unbefristet. Darunter ein Balkendiagramm **verlorene Anfragen nach Absagegrund** (im Zeitraum nach `ClosedAt` verloren, inklusive „Von mir abgelehnt“, ohne Grund als „Ohne Angabe“; absteigend nach Anzahl, je Balken Anzahl und Anteil). Daneben der Block **Offene Anfragen** (SOL-66, unabhängig vom Zeitraum): Anzahl der heute offenen Anfragen mit gestapeltem Balken und Legende je offener Stage (Board-Reihenfolge, nur Stages mit Anfragen; Farbe nach Position der Stage, ab der neunten offenen Stage zusammengefasst als „Weitere“) und **Eingänge pro Woche**: Anzahl der Anfragen nach `ReceivedOn` in den letzten 8 Kalenderwochen (ISO-Wochen ab Montag in `App__TimeZone`, die laufende Woche zuletzt und hervorgehoben), unabhängig von der heutigen Stage, mit Summe. Archivierte Anfragen zählen nirgends; Beträge werden je Währung ausgewiesen, nicht umgerechnet; Durchschnitte kaufmännisch auf Cent gerundet |

### 3.4 Layout
- Linke Navigation (einklappbar): Heute, Pipeline, Kennzahlen, Kontakte, Organisationen, Einstellungen
- Obere Leiste: Suchfeld (öffnet per Klick oder `Enter` die Command Palette; bewusst nicht schon beim Fokus, damit Tab-Navigation keinen Dialog öffnet, WCAG 3.2.1), Quick-Add-Button, Theme-Toggle
- Fuß der Navigation: Versionsnummer der App (aus den Git-Tags, siehe 7.6) über dem Copyright-Link
- Responsive: Unter 960 px wird die Navigation zum Drawer und die Detailansicht einspaltig.

### 3.5 KI-Zusammenfassung (SOL-14, ADR-017)
- **Ort:** Karte „Zusammenfassung“ in der Detailansicht (S5) von Kontakt, Organisation und Anfrage, rechts oberhalb der Timeline. Ist kein Modell eingerichtet (`Ai__ProjectEndpoint` und `Ai__SummaryModel`), fehlt die Karte ganz; ebenso, solange es nichts zusammenzufassen gibt.
- **Umfang:** die Activities, die auch die Timeline zeigt (2.5): bei Organisationen auch die ihrer Kontakte und Anfragen, bei Kontakten auch die der Anfragen, bei denen sie Ansprechpartner sind. Tasks und Änderungen gehören nicht dazu. An das Modell gehen die Activities der letzten 12 Monate, höchstens 50, neueste zuerst; je Activity Datum (Tag in `App__TimeZone`), Art, bei E-Mails die Richtung, Betreff, Text (auf 2.000 Zeichen gekürzt) und bei aggregierten Einträgen der Bezug („Kontakt Max Mustermann“), dazu Art und Name des Datensatzes und das heutige Datum. Insgesamt höchstens rund 40.000 Zeichen. Keine Stammdaten wie E-Mail-Adressen, Telefonnummern oder Anschriften.
- **Aktualität:** Gespeichert wird je Datensatz eine Zusammenfassung mit Fingerabdruck über Id und letzte Änderung **aller** Activities im Umfang. Neue, geänderte und gelöschte Activities machen sie veraltet; Activities, die nur aus dem 12-Monats-Fenster fallen, nicht, solange noch eine im Fenster liegt. Liegt keine mehr darin, gilt sie als veraltet und wird beim nächsten Öffnen gelöscht.
- **Ablauf:** Beim Öffnen wird eine veraltete oder fehlende Zusammenfassung automatisch neu erzeugt; die Karte zeigt eine Laufanzeige, die Seite bleibt bedienbar. Das Ergebnis wird auch gespeichert, wenn die Seite vorher verlassen wird, aber verworfen, wenn eine der gesendeten Activities währenddessen geändert oder gelöscht wurde; während des Aufrufs neu erfasste Activities lassen die neue Zusammenfassung als veraltet erscheinen. Werden auf der Seite Activities erfasst, bearbeitet oder gelöscht, zeigt die Karte „Seit der Zusammenfassung gibt es neue oder geänderte Aktivitäten.“ (ohne bisherige Zusammenfassung: „Noch keine Zusammenfassung …“), erzeugt aber erst beim nächsten Öffnen neu. „Aktualisieren“ (Symbol in der Karte) erzeugt sofort neu, auch wenn nichts geändert wurde. Liegen keine Activities im Fenster, wird eine vorhandene Zusammenfassung gelöscht.
- **Anzeige:** Markdown wie bei Activities (ohne Roh-HTML), darunter „KI-Zusammenfassung aus N Aktivitäten, Stand <Datum, Uhrzeit>“. Schlägt die Erzeugung fehl, bleibt die alte Zusammenfassung sichtbar und die Karte nennt den Grund.
- **Inhalt:** Das Modell schreibt auf Deutsch höchstens rund 200 Wörter mit „Stand“, „Wichtig“ (Absprachen, Zusagen, Konditionen, Termine, offene Fragen) und, falls erkennbar, „Nächste Schritte“. Die Instructions stehen im Code (`FoundryActivitySummarizer`).
- **Datenschutz:** Modell-Deployment vom Typ `Standard` in Germany West Central im Foundry-Projekt der Anreicherung, ohne Tools und ohne Speicherung beim Dienst (`store: false`); die Verarbeitung fällt vollständig unter den Auftragsverarbeitungsvertrag von Microsoft. Logs enthalten nur Ids, Anzahl, Dauer und Tokenzahlen. Bei der DSGVO-Löschung eines Kontakts (US-20) werden alle Zusammenfassungen gelöscht, weil seine Inhalte auch in denen von Organisationen und Anfragen stehen können.

---

## 4. User Stories (MVP)

Format: **US-xx** · Story · Akzeptanzkriterien (AK) · Iteration

### Kontakte & Organisationen
**US-01 · Kontakt per Quick-Add anlegen** · It. 1
- AK1: Pflicht ist nur Vor- oder Nachname.
- AK2: Nach dem Speichern ist der Kontakt sofort in Liste und Suche auffindbar.
- AK3 (It. 2): Ein AuditEntry `Created` wird geschrieben (setzt den `AuditInterceptor` voraus).

**US-02 · Kontakt einer Organisation zuordnen** · It. 2
- AK1: Autocomplete auf bestehende Organisationen.
- AK2: „Neu anlegen: <Eingabe>“ erstellt die Organisation inline (Typ `Other`).

**US-03 · Organisation klassifizieren** · It. 2
- AK1: Typ ist wählbar (Endkunde / Vermittler / Partner / Sonstige).
- AK2: Die Liste ist nach Typ filterbar.

**US-04 · Kontakte und Organisationen durchsuchen, filtern, sortieren** · It. 2
- AK1: Serverseitiges Paging (Default 50).
- AK2: Filter nach Tag (mehrere, ODER-verknüpft), Quelle bzw. Typ.

**US-05 · Archivieren** · It. 2
- AK1: Archivierte Objekte verschwinden aus Listen und Suche; ein Filter „Archivierte anzeigen“ holt sie zurück.
- AK2: Wiederherstellen ist möglich.

### Anfragen & Pipeline
**US-06 · Projektanfrage erfassen** · It. 2
- AK1: Pflicht ist nur der Titel; Stage-Default ist die erste offene Stage.
- AK2: Endkunde und Vermittler werden getrennt gewählt; nur Organisationen passenden Typs werden vorgeschlagen, alle anderen bleiben auswählbar.
- AK3: Das Preismodell ist wählbar (Default: Stundensatz). Das Betragsfeld passt Label und Einheit dynamisch an („€/h“, „€/Tag“, „€ fix“, „€/Monat“); die Felder Auslastung und Vor-Ort-Satz (SOL-17) erscheinen nur bei Stunden- und Tagessatz.
- AK4: Die Laufzeit wird als Zahl + Einheit (Tage/Wochen/Monate) erfasst oder bleibt leer („offen“).
- AK5: Der geschätzte Wert (`EstimatedValue`) wird live angezeigt, sobald er berechenbar ist; bei Retainern zusätzlich der MRR.
- AK6: Das Eingangsdatum ist beim Anlegen (Default heute) und später änderbar, damit nachträglich erfasste Anfragen richtig einsortiert werden; die Timeline zeigt es am Eintrag „Angelegt“, wenn es vom Erfassungstag abweicht (It. 6).

**US-07 · Pipeline per Drag & Drop** · It. 2
- AK1: Ein Drop in eine andere Spalte ändert die Stage und schreibt einen AuditEntry sowie `OpportunityStageChanged`.
- AK2: Die Timeline zeigt „Phase: Beworben → Im Gespräch“.

**US-08 · Anfrage gewinnen oder verlieren** · It. 2
- AK1: Beim Wechsel auf `Lost` ist ein Absagegrund Pflicht (Dialog).
- AK2: `ClosedAt` wird gesetzt, und die Karte verlässt das aktive Board.
- AK3: Ein Filter „Abgeschlossene“ zeigt Won und Lost.

**US-09 · Stages verwalten** · It. 2
- AK1: Umbenennen und Umsortieren sind möglich.
- AK2: Eine Stage mit zugeordneten Anfragen lässt sich nur löschen, wenn eine Ziel-Stage für die Umverteilung gewählt wird.

### Timeline & Tasks
**US-10 · Activity erfassen** · It. 3
- AK1: Der Typ ist wählbar und `OccurredAt` rückdatierbar.
- AK2: Die Activity erscheint in allen Timelines gemäß 2.5.

**US-11 · Follow-up-Task anlegen und erledigen** · It. 3
- AK1: Anlage aus Detailansicht oder „Heute“.
- AK2: Erledigen per Checkbox; ein Undo-Snackbar erscheint für 5 s. Das Erledigen wird sofort gespeichert, „Rückgängig“ öffnet den Task wieder.

**US-12 · Heute-Ansicht** · It. 3
- AK1: Abschnitte: Überfällig, Heute, Eingeschlafene Anfragen, Zuletzt bearbeitet.
- AK2: Der Schwellwert für „eingeschlafen“ ist in den Einstellungen änderbar.
- AK3: Ein Abschnitt „Demnächst fällig“ zeigt die in den nächsten N Tagen fälligen Aufgaben; N ist in den Einstellungen änderbar, 0 blendet den Abschnitt aus (SOL-65).

### Suche & Komfort
**US-13 · Command Palette** · It. 4
- AK1: `Ctrl/Cmd+K` öffnet sie; Treffer erscheinen nach ≤ 2 Zeichen.
- AK2: Die Suche umfasst Kontakte (Name, E-Mail, Firma), Organisationen und Anfragen (Titel).
- AK3: Tippfehlertoleranz über Trigram-Ähnlichkeit („Schmitt“ findet „Schmidt“).
- AK4: Pfeiltasten und Enter navigieren.

**US-14 · Inline-Editing** · It. 4
- AK1: Alle Stammdatenfelder der Detailansicht sind inline editierbar, mit Validierung und Fehlermeldung am Feld.

**US-15 · Tags** · It. 4
- AK1: Tags lassen sich bei Kontakten, Organisationen und Anfragen per Chip-Eingabe vergeben; neue Tags werden inline angelegt.

### Integration
**US-16 · CSV-Import** · It. 5
- AK1: Upload → Vorschau der ersten 10 Zeilen → Spalten-Mapping → Import.
- AK2: Dubletten werden per E-Mail erkannt (Optionen: überspringen / aktualisieren).
- AK3: Ein Ergebnisbericht zeigt angelegt, aktualisiert, übersprungen und fehlerhaft (mit Zeile und Grund).
- AK4: Eine Mapping-Vorlage für den HubSpot-Kontaktexport ist enthalten.
- AK5: Organisationen lassen sich ebenso importieren (Vorlage für den HubSpot-Firmenexport, inkl. „Phone Number“; Telefon und E-Mail auch bei generischen Dateien); beim anschließenden Kontakt-Import werden Kontakte über die HubSpot-Firmen-ID mit ihren Organisationen verknüpft.

**US-17 · REST-API mit API-Key** · It. 5
- AK1: Der Key wird in den Einstellungen erzeugt und nur einmal im Klartext angezeigt; gespeichert wird der Hash.
- AK2: Header `X-Api-Key`; Rate-Limit 60 Requests/Minute (je Key; zusätzlich 300 je Client-IP, SOL-34).
- AK3: OpenAPI-Dokument unter `/openapi/v1.json`, UI via Scalar.

**US-18 · Webhooks** · It. 5
- AK1: URL und Events sind wählbar; ein Secret wird generiert.
- AK2: Versand über die Outbox mit HMAC-SHA256-Signatur im Header `X-SoloCrm-Signature` (signiert wird `<timestamp>.<body>`, Zeitstempel im Header `X-SoloCrm-Timestamp`).
- AK3: Retry mit Exponential Backoff (max. 6 Versuche); das Protokoll ist in den Einstellungen sichtbar.

### Datenschutz & Konto
**US-19 · DSGVO-Auskunft** · It. 6
- AK1: Export eines Kontakts inklusive aller Activities, Tasks und AuditEntries als JSON.
- Umsetzung: Download in der Detailansicht (`kontakt-<name>-<datum>.json`, ohne Zwischenspeicherung auf dem Server) und `GET /api/v1/contacts/{id}/export`; Format `formatVersion: 1` mit Stammdaten, Activities und Tasks mit direktem Bezug, Anfragen mit dem Kontakt als Ansprechpartner (Titel, Phase, Rolle) und AuditEntries des Kontakts sowie seiner (auch gelöschten) Activities und Tasks. Zusätzlich `enrichments` (SOL-5): die angenommenen Anreicherungsvorschläge der Organisation des Kontakts mit Feld, Wert, Quell-URLs, Konfidenz, Anbieter, Anfragezeitpunkt und Annahmezeitpunkt als Herkunftsnachweis nach Art. 14 DSGVO (9.4); offene, verworfene und überholte Vorschläge sind nicht dabei, weil sie nie übernommen wurden. Der Abschnitt ist eine additive Erweiterung, `formatVersion` bleibt 1. Mit SOL-11 ersetzt `customProperties` (Liste aus Key, Label und Wert je ausgefülltem eigenen Feld, in der Reihenfolge der Definitionen; Werte ohne Definition dahinter mit dem Key als Label; der Wert behält seine JSON-Form) das bisherige Objekt `extraFields`; da das ein Feld umbenennt, steigt `formatVersion` auf 2. Archivierte Kontakte sind exportierbar. Ablauf und Format: `docs/datenschutz.md`.

**US-20 · DSGVO-Löschung** · It. 6
- AK1: Hartes Löschen des Kontakts inklusive Activities und Tasks mit direktem Bezug (nach Bestätigungsdialog).
- AK2: AuditEntries zum Kontakt werden anonymisiert (Changes geleert, Aktion `Deleted` bleibt).
- Umsetzung: Bestätigung durch Eingabe des Namens (auch im Handler geprüft); mitgelöscht werden auch Activities und Tasks, die zusätzlich auf Organisation oder Anfrage verweisen; Anfragen bleiben ohne Ansprechpartner. Anonymisiert werden die Einträge des Kontakts und aller mitgelöschten bzw. früher gelöschten Activities und Tasks (ADR-006); Einträge anderer Datensätze mit der bloßen Id bleiben. Event `ContactDeleted` (nur Id). Nur in der Oberfläche, nicht per API.

**US-21 · Login & 2FA** · It. 1 (Login) / It. 6 (2FA)
- AK1: Ein einziger User, angelegt per Seed aus Umgebungsvariablen; keine Selbstregistrierung.
- AK2: TOTP-2FA ist optional aktivierbar.
- Umsetzung: Einrichtung mit QR-Code (serverseitig als SVG) und Schlüssel als Text, Wiederherstellungscodes, Deaktivieren und Zurücksetzen; Passkeys als Alternative; Login-Rate-Limit gilt auch für Code und Wiederherstellungscode, die Passkey-Optionen haben ein eigenes Limit (20 pro Minute und IP, SOL-37); nach 10 Fehlversuchen ist das Konto für 15 Minuten gesperrt; Passwörter mindestens 12 Zeichen (SOL-30, ADR-004). Passkeys, Authenticator-App, 2FA-Deaktivierung und Wiederherstellungscodes nur nach Passwortbestätigung (gilt 10 Minuten); danach neuer Security-Stamp und Security-Event (SOL-34, ADR-004). Kontoseiten deutsch im App-Theme; E-Mail ändern, „Personal Data“ und die auf E-Mail-Versand angewiesenen Seiten sind entfernt (ADR-004).

---

## 5. REST-API

Basis: `/api/v1` · Auth: `X-Api-Key` · Format: JSON (camelCase, Enums als Namen wie `LinkedIn`, `Won`) · Fehler: RFC 9457 Problem Details · Referenz: OpenAPI unter `/openapi/v1.json`, Scalar unter `/scalar/v1` (beides nur mit Login)

| Methode | Pfad | Zweck |
|---|---|---|
| GET | `/contacts?search=&tag=&page=&pageSize=` | Liste |
| GET | `/contacts/{id}` | Detail (inkl. Tags) |
| GET | `/contacts/{id}/export` | DSGVO-Auskunft als JSON (US-19, dasselbe Format wie der Download); eine Löschung per API gibt es bewusst nicht |
| POST | `/contacts` | Anlegen (typischer n8n-Lead-Eingang); `organizationName` nutzt eine bestehende Organisation gleichen Namens (case-insensitive) oder legt sie an; `organizationFromEmailDomain: true` ordnet ohne `organizationId`/`organizationName` die Organisation der E-Mail-Domain zu oder legt sie an und reichert sie an (9.6), die Antwort enthält dann zusätzlich `domainOrganization` (`id`, `name`, `created`, `isArchived`, `enrichment`: `NotRequested`, `Requested`, `NotConfigured`, `DailyLimitReached`) |
| PATCH | `/contacts/{id}` | Teil-Update (JSON Merge Patch, RFC 7396: fehlendes Feld = unverändert, `null` = leeren) |
| GET/POST/PATCH | `/organizations…` | analog |
| GET/POST/PATCH | `/opportunities…` | analog, Liste zusätzlich mit `stageId`, sortiert nach `receivedOn`; `PATCH` mit `stageId` löst den Stage-Wechsel aus (Wechsel auf `Lost` verlangt `lostReason`); `receivedOn` (ISO-Datum) ist beim `POST` optional (Default heute) und im `PATCH` nicht leerbar; `onSiteAmount` ist der optionale Vor-Ort-Satz (SOL-17), `amount: null` im `PATCH` leert ihn mit |
| POST | `/activities` | Activity erfassen (`type` Default `Note`, mindestens ein Bezug) |
| GET/POST/PATCH | `/tasks` (`GET`/`PATCH` mit `/{id}`) | Tasks; `PATCH` mit `completed: true/false` erledigt bzw. öffnet wieder |
| GET | `/stages` | Stages lesen |
| GET | `/property-definitions?entityType=` | Definitionen der eigenen Felder lesen (2.7; `entityType` optional, `Contact`/`Organization`/`Opportunity`, Groß-/Kleinschreibung egal); Pflege nur in der Oberfläche |

**Eigene Felder (2.7):** Kontakte, Organisationen und Anfragen tragen `customProperties` als Objekt Key → Wert (String, Zahl, `true`, Datum als `YYYY-MM-DD`; leere Felder und Werte ohne Definition fehlen; Reihenfolge der Definitionen), in Liste und Detail. `POST` nimmt das Objekt an, `PATCH` mit Merge-Patch je Key (`null` leert, `false` ebenso; `"customProperties": null` leert alle). Feste und eigene Felder werden in einer Transaktion gespeichert: Bei einem Fehler ändert sich nichts. Unbekannte Keys und unpassende Werte sind `400` mit `errors` unter `customProperties.<key>` (Key unverändert, z. B. `customProperties.HubSpotRecordId`). Listen filtern mit `customProperty=<key>:<wert>` (Gleichheit, bei `Text`/`LongText`/`Url` case-insensitive, Zahlen mit Punkt als Dezimaltrennzeichen, `Boolean` mit `true`/`false`; mehrfach angebbar, UND-verknüpft) und `customProperty=<key>:*` (ausgefüllt); ungültige Filter sind `400` unter `customProperty`.

**Anschrift:** Kontakte und Organisationen tragen die Adresse als flache Felder `street`, `street2`, `postalCode`, `city`, `region`, `countryCode` (ISO 3166-1 Alpha-2); im `PATCH` gilt Merge-Patch je Feld.

**Listen:** `page` 1–10.000 (beginnt bei 1), `pageSize` 1–200 (Default 50); Antwort `{ items, page, pageSize, totalCount }`. `search` ist dieselbe tippfehlertolerante Suche wie in der UI. `tag` (Name oder Id, mehrfach angebbar) filtert ODER-verknüpft; existiert keiner der Tags, ist die Liste leer. Archivierte Datensätze erscheinen nicht.

**Statuscodes:** `200`/`201` (mit `Location` und dem angelegten Datensatz), `400` Validierung (`errors` je Feld in camelCase; unbekannte Felder im `PATCH` sind ein Fehler), `401` ohne, mit ungültigem oder widerrufenem Key, `404` unbekannte Id oder unbekannter Endpunkt, `409` Konflikt (z. B. `Contact.DuplicateEmail`, `Opportunity.LostReasonRequired`), `422` übrige fachliche Fehler, `429` über 60 Anfragen pro Minute und Key bzw. 300 pro Client-IP (mit `Retry-After`). Fachliche Fehler tragen ihren Code in `code`.

Die Endpoints rufen dieselben Handler wie die UI; Validierung, Audit und Domain Events sind identisch. Beispiel-Workflows für n8n: `docs/n8n-integration.md`.

**Webhook-Payload (Beispiel):**
```json
{
  "id": "0192f6a0-...",
  "type": "opportunity.stage_changed",
  "occurredAt": "2026-10-01T09:12:44Z",
  "data": { "opportunityId": "…", "fromStageId": "…", "toStageId": "…", "toStageStatus": "Open" }
}
```

`data` enthält nur Ids und Status wie das Domain Event, keine personenbezogenen Inhalte; Details holt der Empfänger per REST-API. „Test senden“ schickt `webhook.ping` mit `data.subscriptionId`. Header: `X-SoloCrm-Event` (Typ), `X-SoloCrm-Timestamp` (Unix-Sekunden) und `X-SoloCrm-Signature: sha256=<hex>` = HMAC-SHA256 mit dem Subscription-Secret über `<timestamp>.<body>`. Empfänger prüfen Signatur und Alter (< 5 min) und deduplizieren über `id` (at-least-once). Eine Subscription erhält nur Events, die nach ihrer Anlage aufgetreten sind. `http`-Ziele nur für konfigurierte Hosts (`Webhooks__AllowedHttpHosts`), sonst `https`. OpenAPI-Dokument und Scalar-UI sind nur für den angemeldeten Nutzer erreichbar.

---

## 6. Nicht-funktionale Anforderungen

| Kategorie | Anforderung |
|---|---|
| Performance | Listen und Suche < 200 ms bei 10k Kontakten und 50k Activities; UI-Interaktion ohne spürbare Latenz |
| Verfügbarkeit | Single-Instance; Ausfallzeiten beim Deployment < 1 min tolerierbar |
| Backup | Tägliches Postgres-Backup über Coolify nach S3-kompatiblem Storage, 30 Tage Aufbewahrung; Restore einmal getestet und dokumentiert |
| Sicherheit | HTTPS only (HSTS); Security-Header (CSP nur mit eigenen Ressourcen, Inline-Skripte per Nonce, `frame-ancestors 'none'`; `nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy`), Scalar mit eigener CSP für sein Inline-Skript; Cookies Secure/HttpOnly/SameSite=Lax; API-Keys nur gehasht gespeichert; Rate-Limiting auf API und Login; Kontosperre nach 10 Fehlversuchen für 15 Minuten; Passwörter mindestens 12 Zeichen; Antiforgery; optionale 2FA; Secrets ausschließlich über Umgebungsvariablen |
| Datenschutz | Hosting in der EU; Auskunft und Löschung (US-19/20); keine externen Tracker; Logs ohne personenbezogene Inhalte (keine Bodies, E-Mails nur maskiert) |
| Beobachtbarkeit | Strukturierte Logs (Serilog, JSON auf stdout); `/health/live` und `/health/ready` (inkl. DB-Check). Tokens in URLs (Kalender-Feed, OAuth-Code) erscheinen nicht im App-Log: Das Request-Log enthält nur den Pfad ohne Query, den Feed-Pfad maskiert (`/calendar/{token}.ics`), und der Filter `CalendarFeedEndpoints.ContainsToken` verwirft unabhängig vom Log-Level jedes andere Event mit dem unmaskierten Feed-Pfad. Er gilt für alle Sinks der Pipeline; ein neuer Sink, der außerhalb davon angebunden wird, muss den Filter selbst bekommen (Audit F-24). Access-Logs des Reverse Proxys liegen außerhalb der App (`deploy/coolify.md`) |
| Wartbarkeit | Warnings as Errors; Nullable aktiviert; Analyzer; Testabdeckung der Domain- und Application-Schicht ≥ 80 % (gemessen in der CI, Stand MVP: Domain 99,6 %, Application 98,5 % Zeilenabdeckung; noch kein hartes Gate) |
| Barrierearmut | Tastaturbedienbarkeit der Kernflüsse; ausreichende Kontraste (MudBlazor-Theme prüfen) |

---

## 7. Technische Architektur

### 7.1 Stack
| Bereich | Wahl |
|---|---|
| Runtime | .NET 11 |
| UI | Blazor Web App, Render-Modus **Interactive Server** + MudBlazor |
| API | ASP.NET Core Minimal APIs, OpenAPI (`Microsoft.AspNetCore.OpenApi`) + Scalar |
| Persistenz | PostgreSQL 17 (oder aktuell), EF Core 11 + Npgsql, Extension `pg_trgm` |
| Auth | ASP.NET Core Identity (Cookie) für UI; API-Key-Handler für API |
| Background Jobs | eigener `BackgroundService` (Outbox, ADR-008); Hangfire erst bei weiteren Jobarten |
| Validierung | FluentValidation |
| Logging | Serilog (Console-JSON), optional Seq |
| CSV | CsvHelper |
| Markdown | Markdig (Activity-Body) |
| Tests | xUnit, AwesomeAssertions (oder Shouldly), Testcontainers.PostgreSql, bUnit, NSubstitute, Playwright für .NET (E2E, ADR-019) |
| CI/CD | GitHub Actions (Build, Test, Secret-Scan mit gitleaks, Image-Build → GHCR; Actions per SHA gepinnt), Dependabot für NuGet, Actions und Basis-Images, Deployment über Coolify (ADR-009) |

### 7.2 Solution-Struktur
```
SoloCrm.sln
├─ src/
│  ├─ SoloCrm.Domain/            # Entitäten, Enums, Value Objects, Domain Events – keine Abhängigkeiten
│  ├─ SoloCrm.Application/       # Feature-Slices (Use Cases), Validierung, Abstraktionen (Interfaces)
│  │  └─ Features/
│  │     ├─ Contacts/            # CreateContact.cs, UpdateContact.cs, GetContacts.cs, …
│  │     ├─ Organizations/
│  │     ├─ Opportunities/
│  │     ├─ Pipeline/
│  │     ├─ Activities/
│  │     ├─ Tasks/
│  │     ├─ Timeline/
│  │     ├─ Search/
│  │     ├─ Import/
│  │     ├─ Webhooks/
│  │     └─ Privacy/
│  ├─ SoloCrm.Infrastructure/    # EF Core DbContext, Configurations, Migrations, Interceptors,
│  │                             # Outbox-Processor, Webhook-Sender, Suche
│  └─ SoloCrm.Web/               # Composition Root: Blazor-Komponenten, Minimal-API-Endpoints, Auth
│     ├─ Components/ (Layout, Pages, Shared)
│     └─ Endpoints/
├─ tests/
│  ├─ SoloCrm.Domain.Tests/
│  ├─ SoloCrm.Application.Tests/
│  ├─ SoloCrm.IntegrationTests/  # Testcontainers-Postgres, WebApplicationFactory
│  ├─ SoloCrm.E2ETests/          # Playwright, App auf Kestrel (ADR-019)
│  ├─ SoloCrm.Testing/           # gemeinsam: PostgresFixture, CrmWebApplicationFactory
│  └─ SoloCrm.Web.Tests/         # bUnit
├─ docs/ (SPEC.md, adr/, iterations/)
├─ deploy/ (docker-compose.dev.yml, coolify.md)
├─ Dockerfile
├─ Directory.Build.props         # gemeinsame Build-Settings
├─ Directory.Packages.props      # Central Package Management
└─ CLAUDE.md
```

**Abhängigkeitsregel:** `Web → Application → Domain` und `Infrastructure → Application → Domain`. `Web` referenziert `Infrastructure` nur zur DI-Registrierung. Durchgesetzt wird die Regel durch einen Architekturtest (NetArchTest oder ArchUnitNET).

### 7.3 Use-Case-Muster (Vertical Slice, ohne MediatR)
Jeder Use Case liegt in **einer Datei**: Request/Response-Records, Validator und Handler. Die UI und die API-Endpoints rufen denselben Handler.

```csharp
namespace SoloCrm.Application.Features.Contacts;

public static class CreateContact
{
    public sealed record Command(string? FirstName, string? LastName, string? Email, Guid? OrganizationId);
    public sealed record Result(Guid Id);

    public sealed class Validator : AbstractValidator<Command> { /* … */ }

    public sealed class Handler(ICrmDbContextFactory dbFactory, IValidator<Command> validator)
        : ICommandHandler<Command, Result>
    {
        public async Task<Result<Result>> Handle(Command cmd, CancellationToken ct)
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            /* … */
        }
    }
}
```

- Registrierung per Assembly-Scan (Scrutor oder eigenes Reflection-Snippet).
- Rückgabe als `Result<T>` (eigener, kleiner Typ) statt Exceptions für fachliche Fehler.
- `ICrmDbContext` ist ein Interface in Application und wird in Infrastructure implementiert. Handler arbeiten direkt mit EF Core; bewusst **kein** Repository-Layer.
- Handler erhalten den Kontext über `ICrmDbContextFactory` (Application-Abstraktion über EFs `IDbContextFactory<CrmDbContext>`) und erzeugen pro Aufruf einen kurzlebigen Kontext, weil Scoped-Lifetimes in Blazor Server pro Circuit gelten (7.5).

### 7.4 Persistenz-Mechaniken (Lernkern)
| Mechanik | Umsetzung |
|---|---|
| Timestamps | `SaveChangesInterceptor` setzt `CreatedAt`/`UpdatedAt` |
| Audit | `AuditInterceptor` liest den ChangeTracker vor dem Speichern und schreibt `AuditEntry` (Feld-Diffs) in derselben Transaktion; das Löschen einer `IErasable`-Entität (Contact) schreibt `Deleted` ohne Feldwerte und anonymisiert die Historie des Kontakts und seiner kaskadierend gelöschten Activities/Tasks (ADR-006) |
| Domain Events → Outbox | `OutboxInterceptor` sammelt Events aus Entitäten und serialisiert sie als `OutboxMessage` in derselben Transaktion |
| Outbox-Verarbeitung | `BackgroundService` mit `PeriodicTimer` (alle 10 s, `Outbox__PollingInterval`); Blöcke per `FOR UPDATE SKIP LOCKED` mit Lease (5 min) beansprucht, keine offene Transaktion während HTTP; Versand an alle aktiven Subscriptions mit passendem Event, die bei Auftreten schon existierten; Wiederholung nur an fehlgeschlagene Ziele, Backoff 1 min/5 min/30 min/2 h/12 h, max. 6 Versuche; verarbeitete Nachrichten und Versandprotokoll 30 Tage aufbewahrt (ADR-008, ADR-010) |
| Suche | generierte `tsvector`-Spalte (Konfiguration `simple`, Shadow Property; eigene Felder per `jsonb_to_tsvector` mit Gewicht C, 2.7) + GIN-Index; zusätzlich `pg_trgm` GIN-Index auf Namen/Titel; Treffer bei Präfix-Volltext **oder** Wortähnlichkeit ≥ 0,6 (`<%`); Ranking = Wortähnlichkeit + `ts_rank`; Command Palette, Listen und Autocompletes nutzen dieselbe Suche ab 2 Zeichen (Palette) bzw. 1 Zeichen (Listen); Details siehe ADR-007 |
| JSONB | `CustomProperties` als `IReadOnlyDictionary<string, PropertyValue>` → jsonb per Value Converter; GIN-Index (`jsonb_ops`) für Listenfilter; Definitionen in `property_definitions` (2.7, ADR-018) |
| Value Objects | `Pricing` und `Duration` als unveränderliche Records, gemappt als EF Core **Complex Types** (`ComplexProperty`, nullable) – Spalten direkt in `opportunities` (ADR-011) |
| IDs | UUIDv7, im Konstruktor der Entität gesetzt (nicht durch die DB) |

### 7.5 Blazor-Spezifika
- Globaler Render-Modus `InteractiveServer`; Login- und Identity-Seiten statisch (SSR), wie im Template.
- Kein `DbContext` direkt in Komponenten. Komponenten rufen Handler auf, und Handler nutzen `IDbContextFactory`, weil Scoped-Lifetimes in Blazor Server pro Circuit gelten.
- Tastenkürzel über ein kleines JS-Interop-Modul (`keyboard.js`), das Events an einen .NET-Service meldet.
- Drag & Drop der Pipeline über `MudDropContainer`.

### 7.6 Deployment (Coolify)
- **Image:** Multi-Stage-Dockerfile (`sdk` → `aspnet`, non-root, Port 8080), gebaut in GitHub Actions (nur nach grünem CI auf `main`) und nach GHCR gepusht; Coolify zieht das Image, ausgelöst per Deploy-Webhook.
- **Versionierung:** `GitVersion.MsBuild` berechnet die Version aus den Git-Tags (Format `1.12.0`, ohne Präfix; `GitVersion.yml`). Auf `main` erhöht jeder Merge die Minor-Version: `docker.yml` setzt nach grünem CI einen Tag auf den Commit (Job `tag`, danach `image`). Der Docker-Build hat kein `.git`: `docker.yml` berechnet die Version und übergibt sie als Build-Arg `APP_VERSION` (ohne Argument: `dev`); die GitVersion-Task ist im Image abgeschaltet. CI-Jobs mit GitVersion checken mit `fetch-depth: 0` aus (ADR-015).
- **Datenbank:** Postgres als Coolify-Ressource mit aktivierten, geplanten S3-Backups.
- **Persistente Volumes:** `/app/keys` für ASP.NET Data-Protection-Keys (kritisch: sonst Logout bei jedem Deploy).
- **Reverse Proxy:** Traefik (Coolify); `UseForwardedHeaders` mit `KnownNetworks` bzw. `KnownProxies` passend konfiguriert (Liste auch kommagetrennt; ohne Angabe die privaten Netze), `ForwardLimit = 1`; WebSockets für SignalR aktiv. In Produktion `AllowedHosts` = eigene Domain und `localhost` (Healthcheck); `X-Forwarded-Host` wird nur für diese Hosts übernommen, bei `*` warnt die App beim Start (SOL-34).
- **Migrationen:** `efbundle` im Image; Ausführung vor dem App-Start durch `deploy/entrypoint.sh` (siehe ADR-009).
- **Health Checks:** Coolify-Healthcheck auf `/health/ready`.
- **Konfiguration (Env):** `ConnectionStrings__Crm`, `Admin__Email`, `Admin__InitialPassword`, `Serilog__MinimumLevel__Default`, `App__BaseUrl`, `App__TimeZone` (Default `Europe/Berlin`). Anleitung: `deploy/coolify.md`.

---

## 8. Iterationsplan

| It. | Ziel | Stories | Definition of Done |
|---|---|---|---|
| **1** | Walking Skeleton | US-01 (AK1–AK2), US-21 (Login) | Solution-Struktur, CI grün, Contact-CRUD minimal, Deployment auf Coolify mit HTTPS, Backup eingerichtet, Data-Protection-Keys persistent, Migration beim Deploy |
| **2** | Kerndomäne | US-01 (AK3), US-02 – US-09 | Organization, Opportunity inkl. `Pricing`/`Duration` (Berechnung `EstimatedValue` für alle vier Preismodelle vollständig unit-getestet), Stages, Pipeline-Board, Archivierung; Audit-Interceptor aktiv (inkl. AuditEntry `Created` für Kontakte); Outbox-Interceptor schreibt Domain Events |
| **3** | Timeline & Tasks | US-10 – US-12 | Activities, Tasks, Timeline-Aggregation, Heute-Ansicht; Einstellungen für Preis-Defaults und Schwellwert „eingeschlafen“ |
| **4** | Suche & Komfort | US-13 – US-15 | Command Palette, Inline-Editing, Tags, Tastenkürzel |
| **5** | Integration | US-16 – US-18 | CSV-Import, REST-API + API-Keys, Outbox-Verarbeitung + Webhooks |
| **6** | DSGVO & Politur | US-19 – US-21 (2FA), Eingangsdatum für Anfragen | Export/Löschung, 2FA, README, Screenshots, ADRs final |

**Backlog nach MVP:** Die Iterationen sind mit dem MVP abgeschlossen. Offene Punkte werden seitdem im Jira-Projekt **SoloCRM** (Key `SOL`) auf einem Kanban-Board gepflegt: <https://guido-altmann-team.atlassian.net/browse/SOL>. Die Tickets verweisen auf die Abschnitte dieser Spec; fachliche Konzepte bleiben hier, Priorisierung und Status liegen im Board.

**Konzeptentwurf Nextcloud-Synchronisation** (Epic SOL-2) über die Standardschnittstellen (nicht über die AppAPI, die für in Nextcloud eingebettete ExApps gedacht ist). Vorstufe ist ein ICS-Export der Tasks (abonnierbarer Feed, nur lesend; umgesetzt mit SOL-6, siehe unten).
  - **Einweg SoloCRM → Nextcloud:** alle nicht archivierten Kontakte per CardDAV (vCard 3.0) in ein Adressbuch „SoloCRM“, Tasks per CalDAV (`VTODO`) in eine Aufgabenliste „SoloCRM“; beide Sammlungen legt SoloCRM selbst an. SoloCRM ist Master. Synchronisiert werden alle offenen Tasks (auch ohne Fälligkeit) und die in den letzten 30 Tagen erledigten; archivierte bzw. gelöschte Kontakte und ältere erledigte bzw. gelöschte Tasks werden remote gelöscht. Feldzuordnung vCard: Name, `EMAIL`, `TEL`, `ORG`, `TITLE`, `URL` (LinkedIn), `ADR` (Anschrift); `VTODO`: Titel, Fälligkeit, Status, Link zum Bezugsobjekt in der Beschreibung.
  - **Rückkanal nur für Tasks:** in Nextcloud bzw. auf dem Handy (z. B. DAVx5) abgehakte oder wieder geöffnete Aufgaben werden in SoloCRM erledigt bzw. geöffnet (über `CompleteTask`/`ReopenTask`, also mit Audit und Events); andere Änderungen an synchronisierten Einträgen werden beim nächsten Abgleich überschrieben, in Nextcloud gelöschte Einträge neu angelegt.
  - **Technik (ADR-014, SOL-7):** DAV-Requests direkt über `HttpClient`; vCard mit `FolkerKinzel.VCards`, `VTODO` mit `Ical.Net`. Zuordnungstabelle (Entitätstyp, Id ↔ Remote-Href, ETag, Hash der gesendeten Payload, ohne Fremdschlüssel). Ausgehende Änderungen werden über den Hash erkannt, nicht über `UpdatedAt`, damit auch abgeleitete Änderungen wie ein neuer Organisationsname ankommen. Eingehende Task-Änderungen kommen über `sync-token` (RFC 6578) mit Fallback auf ETag-Vergleich. Jede Runde läuft erst eingehend, dann ausgehend; der Abgleich läuft periodisch im Hintergrunddienst (ADR-008) und per „Jetzt abgleichen“. Zugang per Nextcloud-App-Passwort (nur `https`), verschlüsselt per Data Protection.
  - **Kontakte umgesetzt (SOL-8):** Die Verbindung wird in den Einstellungen („Nextcloud“) eingetragen und beim Speichern geprüft: Discovery über `current-user-principal`, versucht unter der eingegebenen Adresse, unter `/remote.php/dav/` und unter `/.well-known/carddav`. Das Adressbuch wird über den Anzeigenamen „SoloCRM“ gefunden oder unter `solocrm/` angelegt (ist der Pfad belegt: `solocrm-2/` usw.). Nach dem Verbinden läuft sofort der erste Abgleich. Wechselt das Konto oder das Adressbuch, wird die Zuordnung verworfen und alles neu geschrieben. Ein in Nextcloud geänderter Kontakt (`412` beim `PUT`) wird ohne Bedingung überschrieben; ein in Nextcloud gelöschter Kontakt wird erst wieder angelegt, wenn er sich in SoloCRM ändert (für Kontakte gibt es keinen Rückkanal). `http` ist nur für die Hosts in `Nextcloud__AllowedHttpHosts` erlaubt (lokale Testserver). Intervall: `Nextcloud__SyncInterval` (Default 15 Minuten, mindestens 1 Minute).
  - **Tasks umgesetzt (SOL-9):** Die Aufgabenliste (Kalender nur für `VTODO`) wird beim Verbinden mit dem Adressbuch gefunden oder angelegt; bei bestehenden Verbindungen beim nächsten Abgleich. `VTODO`: `UID`, `SUMMARY`, `DUE;VALUE=DATE`, `STATUS` (`NEEDS-ACTION`/`COMPLETED`), bei erledigten `COMPLETED` und `PERCENT-COMPLETE:100`, `DTSTAMP`/`LAST-MODIFIED` = `UpdatedAt` des Tasks, `URL`/`DESCRIPTION` = Link zum Bezugsobjekt wie im ICS-Feed. Basis des Links ist `App__BaseUrl`, weil der Abgleich ohne Request im Hintergrund läuft; ohne die Variable fehlt der Link. Eingangsphase: geänderte Einträge mit fremdem ETag werden gelesen; `STATUS:COMPLETED` (oder ein `COMPLETED`-Datum ohne Status) erledigt den Task, `NEEDS-ACTION`/`IN-PROCESS` öffnet ihn wieder, `CANCELLED` und Unlesbares werden ignoriert. Erledigt wird mit dem Zeitpunkt des Abgleichs, nicht mit dem `COMPLETED` aus Nextcloud. Danach wird der Eintrag ohnehin neu geschrieben, sodass andere Änderungen (Titel, Fälligkeit) überschrieben werden. Ein in Nextcloud gelöschter Eintrag wird in derselben Runde neu angelegt. Einträge ohne Zuordnung (fremde Aufgaben in der Liste) werden weder übernommen noch verändert.
  - **Bewusst nicht im ersten Entwurf:** Zwei-Wege-Sync von Kontakten, Notizen/Activities (passen schlecht zum Modell der Nextcloud-Notes-App).

**ICS-Feed der Tasks (SOL-6):** `GET /calendar/{token}.ics`, ohne Login, nur lesend. Das Token (32 Zufallsbytes, base64url) wird in den Einstellungen („Kalender-Feed“) erzeugt, der Link nur einmal im Klartext angezeigt; gespeichert wird der SHA-256-Hash. Es gibt höchstens einen Feed: „Neuen Link erzeugen“ macht den alten Link ungültig, „Deaktivieren“ schaltet den Feed ab. Unbekannte, ersetzte und fehlerhafte Tokens liefern dasselbe `404`; Rate-Limit 30 Anfragen/Minute und IP; `Cache-Control: no-store`. Inhalt: alle offenen Tasks mit Fälligkeit und die in den letzten 30 Tagen erledigten als ganztägige Termine (`VEVENT`, `TRANSP:TRANSPARENT`) am Fälligkeitstag, weil Apple und Google Kalender `VTODO` in abonnierten Kalendern nicht anzeigen (`UID` = `<Task-Id>@solocrm`, `SUMMARY` = Titel, bei erledigten mit Präfix „✓“, `URL`/`DESCRIPTION` = Link zur Anfrage, sonst zum Kontakt, sonst zur Organisation); Tasks ohne Fälligkeit fehlen im Feed; erzeugt mit Ical.Net. Da das Token Teil des Pfades ist, wird der Pfad in den Request-Logs maskiert (`/calendar/{token}.ics`); Access-Logs des Reverse Proxys (Traefik) sind davon nicht betroffen und sollten den Pfad nicht ausgeben.

---

## 9. Datenanreicherung (SOL-4, ADR-016)

**Ziel:** Organisationen per Knopfdruck mit öffentlich verfügbaren Daten ergänzen: Adresse, Telefon, E-Mail, Rechtsform, Register, Geschäftsführung, USt-IdNr. und ein Firmenprofil. **Umgesetzt** ist die Anreicherung von Organisationen (SOL-40 bis SOL-46) und das Anlegen und Anreichern der Organisation aus der E-Mail-Domain eines neuen Kontakts (SOL-47, 9.6). Später: Anreicherung von Kontakten.

### 9.1 Grundprinzipien
1. **Vorschlag statt Überschreiben:** Ergebnisse landen als *Vorschläge* und werden vom Nutzer feldweise übernommen oder verworfen. Es gibt keine stillen Änderungen.
2. **Herkunft je Feld:** Jeder übernommene Wert speichert Quelle (URL/Provider), Zeitpunkt und Konfidenz.
3. **Organisation vor Person:** Firmendaten sind der Schwerpunkt. Personendaten werden nur mit geschäftlichem, öffentlichem Bezug angereichert (Rolle, Firmenzugehörigkeit), keine privaten Profile.
4. **Austauschbare Provider** über eine Abstraktion `IEnrichmentProvider`.

### 9.2 Mögliche Provider
| Provider | Vorgehen | Bemerkung |
|---|---|---|
| Website/Impressum | Website abrufen, Impressum-Seite finden, strukturiert extrahieren (LLM) | Im DACH-Raum sehr ergiebig: Adresse, Rechtsform, Registernummer, Geschäftsführung |
| Foundry-Agent mit Websuche | Agent im Foundry Agent Service sucht per Web-Search-Tool und antwortet strukturiert | Kein eigener Website-Abruf in der App; Websuche außerhalb des Auftragsverarbeitungsvertrags |
| LLM mit Web-Suche | z. B. Claude API mit Web-Search-Tool; strukturierte JSON-Antwort gegen ein Schema | Flexibel; Halluzinationen per genannter Quelle, Konfidenz und Zustimmung je Feld begrenzen |
| n8n-Workflow | CRM sendet Webhook `enrichment.requested`, n8n reichert an und schreibt Vorschläge über die REST-API zurück | Nutzt die vorhandene Integrationsarchitektur (Outbox/Webhooks) und hält KI-Logik außerhalb der App |
| Kommerzielle APIs | Firmen-Datenbanken, Handelsregister-Dienste | Kosten- und Lizenzprüfung nötig |

**Entscheidung (ADR-016, überarbeitet 2026-11-26):** Die Anreicherung läuft in der App. Erster und vorerst einziger Provider ist ein Agent im Foundry Agent Service (Germany West Central, Modell-Deployment `Standard`) mit Web-Search-Tool (Web IQ). Modell, Instructions und Tools sind im Agent konfiguriert; die App gibt nur Firmenname und Domain mit, besitzt das Antwortschema, validiert die Antwort und speichert nur Vorschläge, zu denen der Agent mindestens eine Quell-URL nennt (nicht technisch geprüft: der Dienst liefert URL-Zitate nur bei freiem Text; die Quelle wird als Link angezeigt und der Nutzer entscheidet je Feld). Die App ruft selbst keine fremden Websites ab. Website/Impressum und ein separater Provider „LLM mit Web-Suche“ entfallen; n8n und kommerzielle APIs bleiben mögliche spätere `IEnrichmentProvider`.

Bewusst **nicht** vorgesehen: Scraping von LinkedIn-Profilen, da das gegen die Nutzungsbedingungen verstößt und rechtlich heikel ist. Die LinkedIn-URL wird weiterhin manuell gepflegt.

### 9.3 Datenmodell und Ablauf (umgesetzt in SOL-40 bis SOL-46)
- `EnrichmentRequest`: Zielobjekt (Typ/Id, ohne Fremdschlüssel), Provider, Status (`Pending`, `Running`, `Completed`, `Failed`), angefordert am, Lease-Ende, Versuche, abgeschlossen am, Fehler. Höchstens eine aktive Anfrage (`Pending`/`Running`) je Zielobjekt (partieller Unique-Index). Statuswechsel: `Claim` (auch nach abgelaufener Lease), `Complete`, `ScheduleRetry` (zurück auf `Pending`), `Fail`
- `EnrichmentSuggestion`: RequestId, Feldname, vorgeschlagener Wert, aktueller Wert, Quelle (URL), Konfidenz (0–1), Entscheidungszeitpunkt, Status (`Open`, `Accepted`, `Rejected`, `Superseded`); die Quelle sind 1–10 absolute `http`/`https`-URLs (`text[]`), die Adresse als Ganzes ein JSON-Wert; offene Vorschläge älterer Anfragen werden beim Abschluss einer neuen Anfrage `Superseded`
- Vorschläge je Feld: offizieller Firmenname (`Name`, ersetzt bei Übernahme den Namen der Organisation; SOL-47), Adresse (als Ganzes), Telefon und E-Mail (feste Felder der Organisation, SOL-49), Rechtsform, Registergericht und -nummer, Geschäftsführung, USt-IdNr. (Systemfelder der eigenen Felder, 2.7; bis SOL-11 in `ExtraFields`) sowie ein Firmenprofil mit allgemeinen Informationen (Branche, Größe, Leistungen, Kurzbeschreibung …) als Markdown mit Quellen.
- Übernahme (`AcceptSuggestion`, SOL-45) schreibt den Wert über die regulären Felder der Organisation, d. h. mit Audit-Eintrag, und die Timeline zeigt „Angereichert aus <Quelle>“ (2.5). Sie ist nur für offene Vorschläge möglich und scheitert bei bereits entschiedenen, überholten (`Superseded`) oder unlesbaren Werten sowie bei archivierter Organisation, ohne etwas zu ändern. Der Vorschlag bleibt als `Accepted` mit Zeitpunkt, Quelle und Konfidenz der Herkunftsnachweis. `RejectSuggestion` lässt die Organisation unverändert. `GetEnrichmentSuggestions` liefert die offenen Vorschläge mit dem aktuellen Wert der Organisation (Adresse als eine Zeile) und den Status der letzten Anfrage. Das Firmenprofil wird als Activity vom Typ `Note` mit Herkunft `Enrichment` angelegt (neuer Wert von `ActivityOrigin`, SOL-45) und erscheint dadurch selbst in der Timeline.
- Verarbeitung: `EnrichmentRequest` mit Status `Pending` dient als Queue; ein eigener `EnrichmentProcessor` beansprucht Anfragen per Claim mit Lease wie die Outbox (ADR-008, ADR-016). Nach einem wiederholbaren Fehler (Timeout, Überlastung, Netzwerk) folgt ein neuer Versuch, höchstens `Enrichment__MaxAttempts` (Default 3); sonst steht die Anfrage auf `Failed` mit Fehlertext. Beim Abschluss werden die Vorschläge samt aktuellem Wert gespeichert und ältere offene Vorschläge der Organisation `Superseded`.
- `RequestEnrichment` (SOL-44) legt die Anfrage an und lehnt ab, wenn die Anreicherung nicht eingerichtet ist, die Organisation archiviert ist, schon eine Anfrage läuft oder das Tageslimit `Enrichment__MaxRequestsPerDay` (Default 20, zählt auch fehlgeschlagene Anfragen) erreicht ist. Eine Website ist nicht nötig.
- Bedienung (S5, Organisation): Karte „Anreicherung“ mit Button „Anreichern“, Laufanzeige (aktualisiert sich selbst), Fehlermeldung und Vorschlagsliste mit aktuellem Wert, Vorschlag, Quelle (Link, nur `http`/`https`), Konfidenz und „Übernehmen“/„Verwerfen“ je Feld. Das Firmenprofil zeigt eine Markdown-Vorschau und den Hinweis, dass es als Notiz angelegt wird. Ist der Agent nicht konfiguriert (`Ai__*`), ist der Button deaktiviert und die Karte verweist auf `docs/foundry-einrichtung.md`.

### 9.4 Datenschutz
- Rechtsgrundlage für Personendaten ist in der Regel berechtigtes Interesse (Art. 6 Abs. 1 lit. f DSGVO); die Informationspflicht bei Dritterhebung (Art. 14) ist zu beachten.
- Die Herkunft der Daten muss für DSGVO-Auskünfte nachvollziehbar sein (umgesetzt in SOL-5: Abschnitt `enrichments` der DSGVO-Auskunft, US-19).
- Bei LLM-Providern: Auftragsverarbeitung/Datenübermittlung prüfen und nur minimale Daten senden (z. B. Firmenname + Domain, keine Notizen).
- Die Websuche des Agents (Web IQ) fällt nicht unter den Microsoft-Auftragsverarbeitungsvertrag und kann die EU verlassen; Microsoft ist dafür eigener Verantwortlicher. Als Restrisiko akzeptiert, da nur Firmenname und Domain in die Suche eingehen (ADR-016).

### 9.5 Vorbereitung im MVP (ohne Mehraufwand)
- `Organization.Website` sauber normalisiert speichern (Domain ist der wichtigste Enrichment-Schlüssel).
- `ExtraFields` (jsonb) nimmt angereicherte Zusatzfelder auf, bis Custom Properties existieren (umgesetzt mit SOL-11: Systemfelder, 2.7).
- Outbox/Webhooks (It. 5) so bauen, dass neue Event-Typen wie `enrichment.requested` trivial ergänzbar sind.

### 9.6 Organisation aus der E-Mail-Domain (SOL-47)
- **Auslöser:** nur auf ausdrücklichen Wunsch beim Anlegen eines Kontakts: im Kontakt-Dialog als vorausgewählte Checkbox, in der REST-API über `organizationFromEmailDomain` (5). Der CSV-Import nutzt das nicht (eigene Firmenspalten, Tagesdeckel). Beim Bearbeiten eines Kontakts passiert nichts.
- **Voraussetzung:** keine Organisation ausgewählt bzw. angegeben, und die E-Mail-Adresse hat eine Firmen-Domain. Freemail-Domains (gmail.com, gmx.de, web.de, outlook.com, t-online.de …) stehen als feste Liste im Code (`EmailDomain`) und werden ignoriert.
- **Abgleich:** Eine bestehende Organisation passt, wenn der Host ihrer Website (ohne `www.`) gleich der E-Mail-Domain ist oder eine übergeordnete Domain davon (`anna@mail.acme.de` passt zu `https://acme.de`). Aktive vor archivierten, der genauere Host zuerst, dann die älteste. Eine passende Organisation wird nur zugeordnet, nicht erneut angereichert; ist nur eine archivierte passend, wird sie zugeordnet und das gemeldet.
- **Neue Organisation:** Typ `Other`, Website `https://<domain>` ohne Subdomain (`anna@de.acme.com` → `https://acme.com`, damit spätere Adressen der Hauptdomain passen), Name aus der Domain abgeleitet (Label vor der Endung, Bindestriche als Leerzeichen, Wortanfänge groß: `acme-consulting.de` → „Acme Consulting“). Den offiziellen Namen liefert die Anreicherung als Vorschlag `Name` (9.3).
- **Anreicherung:** Die neue Organisation und ihr `EnrichmentRequest` werden mit dem Kontakt in einer Transaktion gespeichert. Ist die Anreicherung nicht eingerichtet oder der Tagesdeckel erreicht, wird die Organisation trotzdem angelegt, nur ohne Anfrage. Der Dialog meldet das Ergebnis per Snackbar, die API im Feld `domainOrganization`.
- **Dialog:** Die Checkbox erscheint, sobald die E-Mail eine Firmen-Domain hat (Abfrage nach kurzer Tipp-Pause) und solange keine Organisation gewählt ist; wurde die E-Mail nach der letzten Abfrage noch geändert, wird nichts angelegt: „Organisation „Acme“ aus acme.de anlegen und anreichern“ (ohne Agent: „… anlegen“) bzw. „Organisation „ACME GmbH“ zuordnen (acme.de)“.

## 10. Offene Fragen
- [x] Finaler Projektname / Domain? → Name bleibt **SoloCRM**; die Produktivdomain wird nicht im öffentlichen Repo dokumentiert (Doku nutzt `crm.example.de`)
- [x] Image-Build in GitHub Actions (GHCR) oder direkt durch Coolify? → GitHub Actions → GHCR (ADR-009)
- [x] Migrations-Strategie beim Deploy (siehe 7.6) → `efbundle` im Entrypoint (ADR-009)
- [x] Welche HubSpot-Felder werden beim Import tatsächlich benötigt? → Vorlage siehe `docs/iterations/05-integration.md`, Entscheidung 9 (Name, E-Mail, Telefon, Rolle, LinkedIn, Firma, Quelle, Record ID)
- [x] Repo öffentlich ab Iteration 1 oder erst ab MVP? → öffentlich ab Iteration 1
- [x] Datenanreicherung: in der App (Hintergrundjob + LLM-API) oder ausgelagert in n8n? → in der App, erster Provider ein Foundry-Agent mit Websuche, Agent und Modell in Azure AI Foundry (EU) (SOL-3, ADR-016)
- [x] KI-Zusammenfassung (SOL-14): welcher Provider? → ein Modell-Deployment (`Standard`, Germany West Central) im vorhandenen Foundry-Projekt, direkt aufgerufen ohne Agent und ohne Tools (ADR-017)
- [x] Brauche ich Stundensatz-Varianten (z. B. Remote- vs. Vor-Ort-Satz) oder reicht ein Satz pro Anfrage? → im MVP ein Satz pro Anfrage; seit SOL-17 optional ein Vor-Ort-Satz neben dem Remote-Satz, bewertet nach `RemotePercentage` (2.3)

## 11. Glossar
| Begriff | Bedeutung |
|---|---|
| Opportunity / Anfrage | Projektanfrage bzw. Angebot (Deal), bewegt sich durch die Pipeline |
| Preismodell | Stundensatz, Tagessatz, Festpreis oder Retainer (monatlich) |
| Retainer | Wiederkehrende monatliche Vereinbarung zu festem Betrag |
| MRR | Monthly Recurring Revenue – monatlich wiederkehrender Umsatz aus Retainern |
| EstimatedValue | Berechneter Gesamtwert einer Anfrage gemäß Preismodell und Laufzeit |
| Enrichment | Automatische Anreicherung von Stammdaten aus externen Quellen |
| Endkunde (Client) | Organisation, für die das Projekt tatsächlich durchgeführt wird |
| Vermittler (Agency) | Agentur bzw. Personaldienstleister zwischen Freelancer und Endkunde |
| Stage | Phase in der Pipeline, mit Status Open / Won / Lost |
| Timeline | Chronologischer Verlauf aller Ereignisse zu einem Objekt |
| Outbox | Tabelle, die Events transaktionssicher für den asynchronen Versand zwischenspeichert |

---

## Änderungshistorie
| Version | Datum | Änderung |
|---|---|---|
| 0.1 | 2026-09-25 | Erstentwurf |
| 0.2 | 2026-09-25 | Opportunity: Preismodelle (Stunden-/Tagessatz, Festpreis, Retainer) als Value Object `Pricing`, Laufzeit mit Einheit als `Duration`, MRR; Ausblick Datenanreicherung (Kap. 9) |
| 0.3 | 2026-09-25 | 7.3: Handler nutzen `ICrmDbContextFactory` statt eines injizierten `ICrmDbContext` |
| 0.4 | 2026-09-25 | US-01 AK3 (AuditEntry `Created`) nach Iteration 2 verschoben, da der `AuditInterceptor` erst dort entsteht |
| 0.5 | 2026-09-28 | 7.6/Kap. 10: Image-Build via GitHub Actions → GHCR, Migrationen per Entrypoint, Repo öffentlich; Env-Variable `Serilog__MinimumLevel__Default` |
| 0.6 | 2026-09-28 | Kap. 10: Projektname entschieden (SoloCRM), Domain bleibt privat; Abschluss Iteration 1 (ADR-009 Accepted) |
| 0.7 | 2026-09-28 | Planung It. 2: Outbox-Schreiben nach It. 2 vorgezogen (Verarbeitung bleibt It. 5); Wiedereröffnen abgeschlossener Anfragen geregelt; Oberfläche für Preis-Defaults in It. 3 |
| 0.8 | 2026-09-29 | Abschluss It. 2: mindestens eine offene Stage bleibt erhalten; Ziel-Stage beim Löschen mit gleichem Status (2.3); Umsetzungsentscheidungen in `docs/iterations/02-kerndomaene.md` |
| 0.9 | 2026-09-29 | Planung It. 3: Markdown per Markdig; Activities bearbeitbar/löschbar; Undo beim Erledigen per Wiederöffnen mit Event `TaskReopened` (2.6); Tasks ohne Termin auf „Heute“; Zeitzone `App__TimeZone`; „Angelegt“ in der Timeline |
| 0.10 | 2026-09-29 | Abschluss It. 3: Activity-Body Pflicht, keine Zeitpunkte in der Zukunft, Bezüge beim Bearbeiten fest; Löschverhalten von Activities/Tasks (2.3); Präzisierung der Aggregation (2.5); Definition „eingeschlafen“ und „zuletzt bearbeitet“ (S1); Pipeline-Karte öffnet die Detailansicht (S2/S5); Umsetzungsentscheidungen in `docs/iterations/03-timeline-und-tasks.md` |
| 0.11 | 2026-09-29 | Planung It. 4: einheitliche Suche in Palette, Listen und Autocompletes; Inline-Editing ersetzt den Dialog in der Detailansicht; Tag-Regeln (Palette, case-insensitive, Audit ohne Timeline); Tag-Filter ODER-verknüpft; Kürzel `?` |
| 0.12 | 2026-09-30 | Abschluss It. 4: Tag-Felder und -Regeln (2.3); Tastenkürzel präzisiert (3.2, u. a. `Enter`/`F2` für Inline-Edit, 1-s-Fenster für `G`); Suchfeld öffnet die Palette per Klick statt Fokus (3.4); Tags auf Pipeline-Karten, Archivieren der Anfrage im Detailkopf (S2/S5); Such-Mechanik (7.4, ADR-007) |
| 0.13 | 2026-09-30 | Planung It. 5: Outbox per eigenem `BackgroundService` (ADR-008); schlanke Webhook-Payloads, Zeitstempel in der Signatur, Aufbewahrung 30 Tage (5, 7.4); PATCH als JSON Merge Patch; OpenAPI/Scalar nur angemeldet; Umsetzungsentscheidungen in `docs/iterations/05-integration.md` |
| 0.14 | 2026-10-01 | Backlog: Nextcloud-Synchronisation (Einweg für Kontakte und Tasks, Rückkanal für erledigte Tasks); ICS-Export als Vorstufe |
| 0.15 | 2026-10-01 | Umsetzung It. 5: REST-API final (5: Listenparameter, Statuscodes, `organizationName`, Tasks per `PATCH` erledigen); Webhook-Header `X-SoloCrm-Event` und `webhook.ping`; `WebhookDelivery` mit `EventId`/`EventType` statt FK, `ProtectedSecret`, Key-Format `scrm_<prefix>_<secret>` (2.4); Outbox mit Lease (7.4) |
| 0.16 | 2026-10-01 | Erweiterung It. 5: Anschrift (`Address`) für Kontakte und Organisationen (2.3), Organisationsimport mit HubSpot-Vorlage und Verknüpfung per HubSpot-Firmen-ID (US-16) |
| 1.0 | 2026-10-02 | Abschluss It. 6 (MVP): DSGVO-Auskunft und -Löschung mit Umsetzungsdetails (US-19/20, 2.6 `ContactDeleted`, 5 Export-Endpunkt), 2FA und Kontoseiten (US-21), Eingangsdatum `ReceivedOn` für Anfragen (2.3, US-06 AK6, S1, 5), Konto-Abschnitt in S6, Kontakt-Menü in S5, Testabdeckung gemessen (6); offene Fragen aus Kap. 10 in den Backlog verschoben; Datenschutz-Doku `docs/datenschutz.md` |
| 1.1 | 2026-10-02 | Backlog nach MVP ins Jira-Projekt `SOL` verlagert (8); Nextcloud-Entwurf bleibt als Konzept in Kap. 8; Verweise in Kap. 10 auf Tickets umgestellt |
| 1.2 | 2026-10-14 | E-Mail-Logging (SOL-13, ADR-013): `Origin`/`Direction` an Activity, `MailMessage`, `MailSyncState`, `MailConnection` (2.3, 2.4); Timeline-Darstellung importierter Mails (2.5); Einstellungsabschnitt „E-Mail“ (S6); Anleitung `docs/email-logging-einrichtung.md` |
| 1.3 | 2026-10-15 | ICS-Feed der Tasks (SOL-6): `CalendarFeed` (2.4), Einstellungsabschnitt „Kalender-Feed“ (S6), Endpoint und Regeln in Kap. 8 |
| 1.4 | 2026-10-16 | Nextcloud-Synchronisation (SOL-7, ADR-014): Umfang (alle nicht archivierten Kontakte; offene und kürzlich erledigte Tasks), `ADR` in der vCard, Sammlungen automatisch angelegt, Änderungserkennung per Hash statt `UpdatedAt`, Pakete festgelegt (8) |
| 1.5 | 2026-10-16 | Kontakt-Sync nach Nextcloud umgesetzt (SOL-8): `NextcloudConnection`, `NextcloudSyncItem` (2.4), Einstellungsabschnitt „Nextcloud“ (S6), Umsetzungsdetails in Kap. 8 |
| 1.6 | 2026-10-16 | Task-Sync mit Rückkanal (SOL-9): `TaskListHref`, `TaskSyncToken` an `NextcloudConnection` (2.4), Aufgabenzähler im Abschnitt „Nextcloud“ (S6), Umsetzungsdetails in Kap. 8 |
| 1.7 | 2026-10-26 | Eingabegrenzen nach externem Audit (SOL-31): `Activity.Body` und `Organization.Notes` höchstens 100.000 Zeichen (2.3), Mail-Text vor der Bereinigung auf 1 Mio. Zeichen begrenzt, `page` höchstens 10.000 (5) |
| 1.8 | 2026-10-26 | Auth-Härtung nach externem Audit (SOL-30): Kontosperre, Passwortregeln, Rate-Limit für Passkey-Optionen (US-21, 6) |
| 1.9 | 2026-10-27 | Darstellung und Header nach externem Audit (SOL-32): Bilder im Activity-Body als Link statt `<img>`, Ziel-URL bei irreführender Link-Beschriftung (2.3); Security-Header mit CSP (6) |
| 1.10 | 2026-10-28 | Eigenes Rate-Limit für die Passkey-Optionen, damit das Autofill der Login-Seite das Login-Budget nicht verbraucht (SOL-37, US-21) |
| 1.11 | 2026-10-28 | CI-Lieferkette nach externem Audit (SOL-33): Actions per SHA gepinnt, Dependabot, Secret-Scan (7.1) |
| 1.12 | 2026-10-29 | Versionierung mit GitVersion (SOL-39, ADR-015): Version aus Git-Tags, Anzeige im Navigations-Drawer (3.4), Build-Arg `APP_VERSION` für den Docker-Build (7.6) |
| 1.13 | 2026-10-29 | Tag-Farbe „reihum“ deterministisch (SOL-36): `Sequence` am Tag (2.3), Import speichert neue Tags einzeln |
| 1.14 | 2026-11-02 | Backlog-Härtung nach externem Audit (SOL-34): Passwortbestätigung vor Faktoränderungen (US-21), API-Limit zusätzlich pro Client-IP (US-17, 5), `MailConnection.IsReconnectRequired` (2.4, S6), `AllowedHosts` und Proxy-Netze (7.6) |
| 1.15 | 2026-11-03 | Akzeptierte Risiken nach externem Audit (SOL-35): Log-Redaction und Proxy-Access-Logs (6); Begründungen in ADR-004, -009, -010, -013 und -014 |
| 1.16 | 2026-11-24 | Datenanreicherung entschieden (SOL-3, ADR-016): in der App mit eigenem `EnrichmentProcessor`, erster Provider Website/Impressum, Inferenz über Azure AI Foundry in der EU (9.2, 9.3, 10) |
| 1.17 | 2026-11-26 | Datenanreicherung überarbeitet (SOL-4, ADR-016): erster Provider ist ein Foundry-Agent mit Websuche statt Website/Impressum mit eigenem Abruf; Websuche außerhalb des Auftragsverarbeitungsvertrags als Restrisiko akzeptiert; Vorschläge je Feld, Status `Superseded` und Firmenprofil als Notiz (9.2, 9.3, 9.4, 10) |
| 1.18 | 2026-11-26 | Telefon und E-Mail als feste Felder der Organisation (SOL-49): Organization (2.3), Import (US-16 AK5), REST-API analog zum Kontakt (5) |
| 1.19 | 2026-11-26 | Mail-Abgleich ordnet Mails ohne passenden Kontakt der Organisation mit passender E-Mail-Adresse zu (SOL-50, Nachtrag ADR-013): `Organization.Email` als `citext` (2.3), Timeline (2.5) |
| 1.20 | 2026-11-27 | Anreicherung von Organisationen umgesetzt (SOL-4, ADR-016): Kap. 9 vom Ausblick zur Umsetzung mit Ablauf, Tageslimit und Bedienung (9.3); `ActivityOrigin.Enrichment` (2.3); Timeline-Eintrag „Angereichert aus <Quelle>“ (2.5); Karte „Anreicherung“ in der Detailansicht (S5); Einrichtung `docs/foundry-einrichtung.md`, Datenschutz `docs/datenschutz.md` |
| 1.21 | 2026-12-01 | Dashboard „Kennzahlen“ (SOL-10): Screen S7 mit Win-Rate, Ø Stundensatz, Pipeline-Wert und MRR laufender Retainer, Diagramm verlorene Anfragen nach Absagegrund samt Definitionen (3.3), Navigation (3.4), Verweis in 2.3 |
| 1.22 | 2026-12-07 | Organisation aus der E-Mail-Domain beim Anlegen eines Kontakts zuordnen oder anlegen und anreichern (SOL-47, Nachtrag ADR-016): neuer Abschnitt 9.6, Vorschlag `Name` (9.3), `organizationFromEmailDomain` und `domainOrganization` bei `POST /contacts` (5) |
| 1.23 | 2026-12-07 | Umstellung auf .NET 11 und EF Core 11 + Npgsql 11 (7.1) |
| 1.24 | 2026-12-07 | DSGVO-Auskunft um die Herkunft angereicherter Daten erweitert (SOL-5): Abschnitt `enrichments` (US-19, 9.4) |
| 1.25 | 2026-12-07 | Minor-Version steigt mit jedem Merge nach `main`, automatischer Tag in `docker.yml` (ADR-015, Nachtrag; 7.6) |
| 1.26 | 2026-12-08 | KI-Zusammenfassung der Activities in der Detailansicht (SOL-14, ADR-017): neuer Abschnitt 3.5, Entität `ActivitySummary` (2.4), Karte in S5, Kap. 10 |
| 1.27 | 2026-12-09 | Satz-Varianten (SOL-17): optionaler Vor-Ort-Satz `Pricing.OnSiteAmount` bei Stunden-/Tagessatz, `EstimatedValue` und Ø Stundensatz mit Mischsatz nach `RemotePercentage` (2.3, S7, US-06 AK3, 2.5, 5, 10) |
| 1.28 | 2026-12-09 | Einstellungen in Tabs gegliedert (SOL-48): Pipeline, Verbindungen, Schnittstellen, Daten, Konto unter `/settings/{tab}`, Zwei-Spalten-Raster ab `lg` (S6) |
| 1.29 | 2026-12-09 | Eigene Felder (SOL-11, ADR-018): `ExtraFields` → `CustomProperties` mit `PropertyDefinition` (2.2, 2.4, neuer Abschnitt 2.7), Systemfelder für Anreicherung und Import, Tab „Felder“ (S6), Abschnitt „Weitere Felder“ (S5), Listenfilter (S3/S4), Suche (7.4), REST-API (5), DSGVO-Auskunft (US-19) |
| 1.30 | 2026-12-22 | Demnächst fällige Aufgaben auf „Heute“ (SOL-65): Abschnitt mit Vorschau `UpcomingTaskDays` (Default 3, 0–30) in S1, Einstellung in S6 und 2.4, US-12 AK3 |
| 1.31 | 2026-12-22 | Kennzahlen um Block „Offene Anfragen“ erweitert (SOL-66): Verteilung je Stage und Eingänge pro Woche der letzten 8 Kalenderwochen (S7) |
| 1.32 | 2026-12-22 | E2E-Tests mit Playwright (SOL-68, ADR-019): Testprojekte `SoloCrm.E2ETests` und `SoloCrm.Testing` in der Projektstruktur (7), Playwright im Stack |
