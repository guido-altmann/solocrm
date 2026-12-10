# ADR-018: Eigene Felder (Custom Properties) als Definitionen mit typisierten Werten in jsonb

**Status:** Accepted
**Datum:** 2026-12-09
**Entscheider:** Guido Altmann

## Kontext
SOL-11: Ich möchte für Kontakte, Organisationen und Anfragen eigene, typisierte Felder definieren und pflegen. Vorstufe ist `ExtraFields` (SPEC 2.2): eine jsonb-Spalte mit `Dictionary<string, string>` auf allen drei Entitäten, die nirgends in der Oberfläche oder der REST-API sichtbar ist. Geschrieben wird sie nur von der Anreicherung (fünf Impressum-Felder bei Organisationen, SPEC 9.3) und vom CSV-Import (`HubSpotRecordId` als Schlüssel für wiederholte Importe).

Randbedingungen: ein Nutzer, < 100k Datensätze; Werte sollen über Audit, Suche, Listenfilter, REST-API und DSGVO-Auskunft erreichbar sein; Anreicherung und Import müssen ihre festen Felder weiter beschreiben können.

## Entscheidung
1. **Definitionen als eigene Entität `PropertyDefinition`**: Entitätstyp (`Contact`, `Organization`, `Opportunity`), Key, Bezeichnung, Typ, Auswahloptionen, Reihenfolge, `IsSystem`. Key und Typ sind nach dem Anlegen unveränderlich, weil API-Nutzer und gespeicherte Werte daran hängen.
2. **Werte bleiben in der jsonb-Spalte der Entität**, umbenannt von `extra_fields` in `custom_properties`. Das JSON-Objekt bildet den Key auf einen typisierten JSON-Wert ab (String, Zahl, `true`, Datum als `YYYY-MM-DD`). Leere Werte werden nicht gespeichert. Im Domänenmodell ist das ein `IReadOnlyDictionary<string, PropertyValue>`; `PropertyValue` ist ein unveränderlicher Wert in **JSON-Form**: Text, Zahl (`decimal`) oder `true`. Ein Datum ist Text `YYYY-MM-DD`, weil sich gespeichertes JSON ohne Definition nicht von Text unterscheiden lässt; die Bedeutung legt erst die Definition fest. Die Konvertierung nach jsonb liegt in der Infrastruktur (`JsonColumn`); andere JSON-Werte (`false`, `null`, Objekte, Listen) werden beim Lesen ignoriert.
3. **Validierung gegen das Format der Eigenschaft** (`PropertyFormat`: Typ und Optionen) mit `TryNormalize(value, out normalized, out PropertyValueError)`, nach dem `Try`-Muster der Domäne (`Result<T>` gehört zur Application). Der Handler prüft damit und bildet den Fehler auf einen fachlichen Fehler ab. Die Entität setzt Werte nur über `SetCustomProperty(property, value)` und wirft bei einem unpassenden Wert eine `ArgumentException`, wie andere Domänen-Guards. Die Datenbank prüft die Werte nicht. Der Change Tracker erkennt die Änderung über ein neues Dictionary, und der `AuditInterceptor` schreibt den Diff der Spalte als JSON mit sortierten Keys.
4. **Systemfelder** (`SystemProperties` in der Domäne, als `SystemProperty` mit festem Key, Label und Typ) für die Keys, die Code beschreibt: `LegalForm`, `RegisterCourt`, `RegisterNumber`, `ManagingDirectors`, `VatId` (Organisation) und `HubSpotRecordId` (Kontakt und Organisation). Sie werden per Migration angelegt, lassen sich umbenennen und umsortieren, aber nicht löschen; ihr Typ steht fest. Anreicherung und Import schreiben über die `SystemProperty` und brauchen dafür keine Definition aus der Datenbank; `PropertyDefinition` und `SystemProperty` teilen sich die Schnittstelle `ICustomProperty`.
5. **Struktur-Änderungen schreiben über die Entitäten**, nicht per SQL: Löschen einer Definition entfernt ihre Werte, Umbenennen einer Auswahloption schreibt die betroffenen Werte um. Beides lädt die betroffenen Datensätze und speichert sie in derselben Transaktion, damit Audit und Timestamps wie bei jeder Änderung entstehen. Bei der Datenmenge ist das unkritisch.
6. **Suche und Filter in Postgres:** Die generierte `search_vector`-Spalte nimmt die String- und Zahlwerte per `jsonb_to_tsvector('simple', custom_properties, '["string","numeric"]')` mit Gewicht C auf (unveränderlich und damit in einer generierten Spalte erlaubt). Listenfilter fragen per jsonb-Containment (`@>`) bzw. Key-Existenz (`?`) ab; ein GIN-Index je Tabelle mit der Standard-Operatorklasse `jsonb_ops` stützt beides (`jsonb_path_ops` kann `?` nicht).

## Betrachtete Optionen
### A: Definitionen + typisierte Werte in jsonb (gewählt)
**Pro:** Baut auf der vorhandenen Spalte auf; kein Join beim Laden eines Datensatzes; Audit, Timestamps und Change Tracking funktionieren unverändert; Migration der Bestandswerte ist trivial (alle sind heute Strings). **Contra:** Keine referenzielle Integrität zwischen Wert und Definition; Typprüfung nur in der Anwendung; Struktur-Änderungen müssen Datensätze einzeln umschreiben.
### B: EAV-Tabelle `property_values` (EntityId, DefinitionId, typisierte Spalten)
**Pro:** Fremdschlüssel und Datenbanktypen je Wert; Löschen einer Definition per Kaskade. **Contra:** Polymorphe EntityId ohne FK oder drei Tabellen; Joins beim Laden, in Suche und Filtern; Audit-Interceptor sieht Wertänderungen als eigene Entitäten und müsste sie dem Datensatz zuordnen; deutlich mehr Aufwand ohne Nutzen bei einem Nutzer.
### C: Echte Spalten je Feld (DDL zur Laufzeit)
**Contra:** Schema-Änderungen aus der Anwendung, Konflikt mit EF-Migrationen; ausgeschlossen.

## Konsequenzen
- Leichter: neue Feldtypen sind eine Erweiterung von `PropertyType`/`PropertyValue`; angereicherte Zusatzfelder landen ohne Schemaänderung in Systemfeldern.
- Schwerer: Werte ohne passende Definition sind möglich, wenn jemand an der Anwendung vorbei schreibt; sie werden beim Lesen ignoriert. Sortieren nach eigenen Feldern ist nicht vorgesehen.
- Später prüfen: Pflichtfelder, Mehrfachauswahl, Zuordnung eigener Felder im CSV-Import, Bereichsfilter für Zahl und Datum.

## Umsetzung (SOL-51 bis SOL-55, 2026-12-09)
- **Migrationen:** `RenameExtraFieldsToCustomProperties` benennt nur die Spalte um. `AddPropertyDefinitions` legt die Tabelle an, sät die Systemfelder per `HasData` mit festen Ids (wie die Standard-Stages), definiert übrige Bestands-Keys per SQL als `Text` und erweitert Suche und Indizes. PostgreSQL 17 hat kein `uuidv7()`, die Ids dieser Definitionen entstehen deshalb per SQL-Ausdruck. Auf einer Kopie der Entwicklungsdatenbank entstanden nur die Systemfelder.
- **jsonb-Abfragen** stellt `ICrmDbContext.RecordIdsWithCustomProperty` als zusammensetzbare `IQueryable<Guid>` bereit (Raw-SQL mit `?`, `@>` bzw. `lower(->>)`), nach dem Muster von `AuditedRecordIds`. Handler bleiben ohne SQL.
- **Ein Normalisierungsweg:** `CustomPropertyRules.NormalizeAsync` prüft Werte gegen die Definitionen. Ihn nutzen `SetCustomProperties` (Detailansicht) und die sechs Create-/Update-Commands (optionales `CustomProperties`), sodass feste und eigene Felder in einer Transaktion und mit einem Audit-Eintrag gespeichert werden (REST-API).
- **Systemfelder schreiben ohne Datenbankzugriff** über `SystemProperty` (`ICustomProperty`), weil Key und Typ feststehen; das umbenennbare Label lesen Anreicherung und Timeline aus der Tabelle.
- **Werte ohne Definition** ignorieren Oberfläche, API und Listenfilter; die DSGVO-Auskunft (`formatVersion` 2) führt sie trotzdem auf, weil sie gespeicherte Daten sind.
