# Datenschutz

Welche personenbezogenen Daten SoloCRM wo speichert, wie lange, und wie Auskunfts- und Löschwünsche (Art. 15 und 17 DSGVO) erfüllt werden. Grundlage: `docs/SPEC.md` Kap. 6 und US-19/US-20, ADR-006 (Audit), ADR-009 (Betrieb), ADR-010 (Outbox).

SoloCRM ist ein Single-User-System: Verantwortlicher und einziger Nutzer ist der Betreiber. Rechtsgrundlage für die Kontaktdaten ist in der Regel das berechtigte Interesse (Art. 6 Abs. 1 lit. f DSGVO) bzw. die Vertragsanbahnung (lit. b).

## Wo liegen welche Daten?

| Ort | Inhalt | Personenbezug | Aufbewahrung |
|---|---|---|---|
| Postgres: `contacts` | Stammdaten (Name, E-Mail, Telefon, Rolle, LinkedIn, Anschrift, Quelle, Zusatzfelder wie `HubSpotRecordId`) | ja | bis zur Löschung (Archivieren blendet nur aus) |
| Postgres: `activities`, `tasks` | Notizen, Anrufe, Meetings, E-Mails, Aufgaben mit Bezug zu Kontakt, Organisation oder Anfrage | ja (Freitext) | bis zur Löschung |
| Postgres: `mail_messages`, `mail_sync_states` | Verknüpfung importierter E-Mails mit ihrer Activity (Provider-Id, Message-ID) bzw. Abgleich-Fortschritt; kein Mail-Inhalt (ADR-013, in Vorbereitung) | `mail_messages` über Message-ID | mit der Activity (`ON DELETE CASCADE`) |
| Postgres: `nextcloud_connections` | verbundene Nextcloud des Betreibers: Server-Adresse, Benutzername, App-Passwort verschlüsselt (Data Protection), Pfade von Adressbuch und Aufgabenliste, Sync-Token, Status des letzten Abgleichs (ADR-014) | Betreiber | bis zum Trennen |
| Postgres: `nextcloud_sync_items` | Zuordnung Kontakt- bzw. Task-Id ↔ Pfad der Kopie in Nextcloud, ETag und Hash der gesendeten Daten; keine Inhalte (ADR-014) | nur über die Id | bis die Kopie in Nextcloud gelöscht ist bzw. bis zum Trennen |
| Nextcloud: Adressbuch „SoloCRM“ | Kopie aller nicht archivierten Kontakte als vCard (Name, E-Mail, Telefon, Organisation, Rolle, LinkedIn, Anschrift); weiter auf Geräte, die das Adressbuch abonnieren (z. B. DAVx5) | ja | bis zum nächsten Abgleich nach Archivierung oder Löschung; nach dem Trennen unbegrenzt (manuell löschen) |
| Nextcloud: Aufgabenliste „SoloCRM“ | Kopie der offenen und der in den letzten 30 Tagen erledigten Aufgaben (Titel, Fälligkeit, Status, Link zum Datensatz in SoloCRM); Titel können Namen enthalten | ja (Freitext) | bis zum nächsten Abgleich nach Löschung bzw. 30 Tage nach Erledigung; nach dem Trennen unbegrenzt (manuell löschen) |
| Postgres: `mail_connections` | verbundenes Postfach des Betreibers: Adresse und verschlüsseltes Refresh-Token (Data Protection), Status des letzten Abgleichs (ADR-013, in Vorbereitung) | Betreiber | bis zum Trennen des Postfachs |
| Postgres: `opportunities` | Anfragen; `primary_contact_id` verweist auf den Ansprechpartner | nur über die Id | bis zur Löschung (Archivieren als Normalfall) |
| Postgres: `organizations` | Firmen (keine natürlichen Personen) | in der Regel nein | bis zur Löschung |
| Postgres: `enrichment_requests`, `enrichment_suggestions` | Anreicherung von Organisationen (ADR-016): Anfrage mit Status und Fehlertext; Vorschläge mit Wert, Quell-URLs, Konfidenz und Entscheidung. Angenommene Vorschläge bleiben als Herkunftsnachweis | in der Regel nein (Firmendaten; ein Geschäftsführer-Name kann personenbezogen sein) | keine automatische Löschung; die Tabellen haben keinen Fremdschlüssel zur Organisation |
| Postgres: `activity_summaries` | KI-Zusammenfassung der Activities je Kontakt, Organisation oder Anfrage (ADR-017) | ja (aus Freitext abgeleitet) | bis zur nächsten Neuerzeugung bzw. mit dem Datensatz (`ON DELETE CASCADE`); bei der DSGVO-Löschung eines Kontakts werden alle gelöscht |
| Postgres: `contact_tags` | Tag-Zuordnungen | über den Kontakt | mit dem Kontakt |
| Postgres: `audit_entries` | Änderungsprotokoll mit alten und neuen Feldwerten (ADR-006) | ja | unbegrenzt; bei der DSGVO-Löschung anonymisiert (siehe unten) |
| Postgres: `outbox_messages` | Domain Events für Webhooks | nur Ids und Status, keine Inhalte | 30 Tage nach der Verarbeitung |
| Postgres: `webhook_deliveries` | Versandprotokoll (Status, Dauer, Fehlertext) | nein | 30 Tage |
| Postgres: `AspNetUsers`, `AspNetUserTokens`, Passkeys | Konto des Betreibers: E-Mail, Passwort-Hash, Authenticator-Schlüssel, Wiederherstellungscodes, Passkeys | Betreiber | solange das Konto besteht |
| Postgres-Backups (S3) | tägliche `pg_dump`-Sicherung der gesamten Datenbank | ja | 30 Tage, danach automatisch gelöscht |
| Volume `/app/keys` und dessen Sicherung | Data-Protection-Schlüssel (Cookies, verschlüsselte Webhook-Secrets) | nein | dauerhaft; Sicherung verschlüsselt (`deploy/coolify.md` Abschnitt 8) |
| Container-Logs (stdout, Coolify) | strukturierte Logs mit Request-Pfaden und Ids | nur Ids (z. B. `/contacts/{id}`), keine Bodies, keine E-Mail-Adressen | bis der Container ersetzt wird (Deploy) bzw. nach den Docker-Log-Einstellungen des Servers |
| Browser | Login-Cookie, ggf. „Diesem Browser vertrauen“ (2FA) | Betreiber | bis zur Abmeldung bzw. zum Ablauf |

Die DSGVO-Auskunft wird direkt im Browser erzeugt und heruntergeladen; auf dem Server wird keine Datei abgelegt.

Externe Empfänger: die selbst konfigurierten Webhook-Ziele (z. B. n8n). Sie erhalten ausschließlich Ids und Status (SPEC 5); Details holt n8n bei Bedarf über die REST-API. Ist Nextcloud verbunden (ADR-014), erhält die eigene Nextcloud-Instanz die Kontaktdaten als vCard (siehe Tabelle).

## Anreicherung mit öffentlichen Daten (ADR-016)

Der Knopf „Anreichern“ an einer Organisation sendet **nur Firmenname und Domain** an einen Agent im Azure AI Foundry Agent Service. Keine Notizen, Kontakte oder sonstigen CRM-Daten verlassen das System. Dasselbe gilt, wenn beim Anlegen eines Kontakts die Organisation aus der E-Mail-Domain angelegt und angereichert wird (SOL-47): Gesendet werden der aus der Domain abgeleitete Firmenname und die Domain, nie die E-Mail-Adresse oder der Name des Kontakts. Freemail-Domains werden dafür nicht verwendet. Die Antwort sind Vorschläge mit Quellen; übernommen wird nur, was du bestätigst.

- **Dritterhebung (Art. 14):** Die Daten stammen aus öffentlichen Quellen, nicht von den Betroffenen. Es geht überwiegend um Firmendaten. Personenbezug entsteht vor allem bei Geschäftsführern im Impressum. Rechtsgrundlage ist das berechtigte Interesse (Art. 6 Abs. 1 lit. f); die Informationspflicht ist im Einzelfall zu beachten.
- **Auftragsverarbeitung:** Microsoft verarbeitet Agent und Modell als Auftragsverarbeiter. Der Standort (z. B. Germany West Central) hängt von der Konfiguration in Foundry ab und liegt in der Verantwortung des Betreibers.
- **Websuche:** Die Suche des Agents läuft über Web IQ und fällt **nicht** unter den Auftragsverarbeitungsvertrag; sie kann die EU verlassen, Microsoft ist dafür eigener Verantwortlicher. Als Restrisiko akzeptiert, weil nur Firmenname und Domain in die Suche eingehen.
- **Missbrauchsüberwachung:** Microsoft klassifiziert Prompts automatisch und speichert nur markierte Prompts und Antworten in der Region der Ressource. Firmennamen werden praktisch nie markiert.
- **Keine Speicherung bei Microsoft gewollt:** Jeder Aufruf setzt `store: false`. Das ist beim ersten Lauf gegen den echten Agent zu prüfen.
- **Herkunft:** Jeder angenommene Vorschlag hält Quelle, Zeitpunkt und Konfidenz fest. Die Auskunft (Abschnitt `enrichments`) gibt sie für die Organisation des Kontakts aus (SOL-5).
- **Logs:** Es werden nur Ids und Zahlen protokolliert, nie Firmennamen, Antworten oder Quellen.

## Auskunft (Art. 15, US-19)

1. Kontakt öffnen (auch archivierte Kontakte, Filter „Archivierte anzeigen“), Menü **⋮ → Daten exportieren (DSGVO)**.
2. Der Browser lädt `kontakt-<name>-<datum>.json` herunter. Alternativ per API: `GET /api/v1/contacts/{id}/export` (z. B. aus n8n).
3. Datei prüfen und der betroffenen Person auf sicherem Weg übermitteln.

Inhalt (Format `formatVersion: 2`, camelCase, Zeitstempel in UTC als ISO 8601 mit `Z`, Datumswerte als `JJJJ-MM-TT`, Aufzählungen als Namen):

| Abschnitt | Inhalt |
|---|---|
| `formatVersion`, `exportedAt` | Formatversion und Zeitpunkt des Exports |
| `contact` | Stammdaten inkl. Anschrift, Quelle, eigene Felder (`customProperties`: Key, Bezeichnung und Wert je ausgefülltem Feld in der Reihenfolge der Definitionen, Werte ohne Definition dahinter mit dem Key als Bezeichnung), Organisation (Id, Name, Typ), Tags, `createdAt`/`updatedAt` |
| `activities` | alle Activities mit direktem Bezug zum Kontakt (Typ, Herkunft `origin`, bei importierten E-Mails Richtung `direction`, Zeitpunkt, Betreff, Text, verknüpfte Organisation/Anfrage) |
| `tasks` | alle Aufgaben mit direktem Bezug (Titel, Fälligkeit, erledigt am) |
| `opportunities` | Anfragen mit dem Kontakt als Ansprechpartner: Titel, Phase, Status, Rolle (`primaryContact`) |
| `enrichments` | Herkunft angereicherter Daten der Organisation des Kontakts (Art. 14): nur angenommene Vorschläge mit Feld, Wert, Quell-URLs, Konfidenz, Anbieter, Anfragezeitpunkt und Annahmezeitpunkt; leer ohne Organisation |
| `auditEntries` | Änderungsprotokoll des Kontakts sowie seiner Activities und Tasks, auch bereits gelöschter |

`formatVersion` 2 (SOL-11) ersetzt das frühere Objekt `extraFields` durch die Liste `customProperties`; sonst ist das Format unverändert.

Activities einer Anfrage ohne direkten Bezug zum Kontakt gehören nicht dazu (`docs/iterations/06-dsgvo-und-politur.md`, Entscheidung 1; die folgenden Entscheidungen beziehen sich auf dieselbe Datei).

Ebenso nicht dabei sind importierte E-Mails, die über die allgemeine Adresse einer Organisation (z. B. `info@…`) zugeordnet wurden (SOL-50, Nachtrag zu ADR-013). Sie hängen an der Organisation, auch wenn eine namentlich bekannte Person sie geschrieben hat. Bei einer Auskunft deshalb zusätzlich die Timeline der Organisation auf Mails dieser Person durchsehen und sie bei einer Löschung dort einzeln löschen.

## KI-Zusammenfassung der Aktivitäten (ADR-017)

Ist `Ai__SummaryModel` gesetzt, fasst ein Modell-Deployment in Azure AI Foundry die Activities eines Kontakts, einer Organisation oder einer Anfrage zusammen (SPEC 3.5). Anders als bei der Anreicherung gehen hier **CRM-Inhalte** an Microsoft: Datum, Art, Betreff und Text der Activities der letzten 12 Monate (höchstens 50, Texte gekürzt) sowie Art und Name des Datensatzes und bei aggregierten Einträgen der Name des Kontakts bzw. der Anfrage. Keine Stammdaten wie E-Mail-Adressen, Telefonnummern oder Anschriften.

- **Auftragsverarbeitung:** Das Modell wird ohne Tools aufgerufen, also ohne Websuche. Die gesamte Verarbeitung fällt unter den Auftragsverarbeitungsvertrag von Microsoft. Der Standort hängt vom Deployment ab (vorgesehen: `Standard` in Germany West Central) und liegt in der Verantwortung des Betreibers.
- **Keine Speicherung bei Microsoft gewollt:** Jeder Aufruf setzt `store: false`; Prompts und Antworten werden nicht zum Training genutzt. Die Missbrauchsüberwachung (siehe oben) gilt auch hier; Notizen können eher markiert werden als Firmennamen.
- **Speicherung in SoloCRM:** Die Zusammenfassung liegt in `activity_summaries`, wird nicht auditiert und ist nicht Teil der Auskunft, weil sie nur aus den Activities abgeleitet ist, die die Auskunft bereits enthält.
- **Logs:** nur Ids, Anzahl der Activities, Dauer und Tokenzahlen, nie Inhalte.

## Löschung (Art. 17, US-20)

1. Kontakt öffnen, Menü **⋮ → Endgültig löschen (DSGVO)**.
2. Der Dialog nennt die Folgen (Anzahl Activities und Aufgaben, betroffene Anfragen). Zur Bestätigung den Namen des Kontakts eingeben.
3. Vorab werden alle KI-Zusammenfassungen gelöscht, weil Inhalte des Kontakts auch in denen von Organisationen und Anfragen stehen können; sie entstehen beim nächsten Öffnen neu (ADR-017).
4. In einer Transaktion werden gelöscht bzw. geändert:
   - der Kontakt mit Tag-Zuordnungen,
   - alle Activities und Aufgaben mit direktem Bezug, auch wenn sie zusätzlich auf eine Organisation oder Anfrage verweisen (Entscheidung 2),
   - bei Anfragen mit dem Kontakt als Ansprechpartner wird der Bezug geleert; die Anfrage bleibt,
   - im Änderungsprotokoll werden alle Einträge des Kontakts und seiner Activities und Aufgaben (auch früher gelöschter) **anonymisiert**: die Feldwerte werden entfernt, Objekttyp, Id, Aktion und Zeitpunkt bleiben. Für den Kontakt wird ein Eintrag `Deleted` ohne Feldwerte als Nachweis geschrieben (Entscheidung 3),
   - das Ereignis `contact.deleted` (nur die Id) wird in die Outbox geschrieben.
5. Einträge anderer Datensätze, die nur die Id des Kontakts enthalten (z. B. `PrimaryContactId` im Protokoll einer Anfrage), bleiben; ohne Datensatz ist die Id nicht mehr personenbeziehbar.

Nicht automatisch gelöscht wird:

- **Backups:** Die Person bleibt bis zu 30 Tage in den täglichen Postgres-Backups enthalten und verschwindet mit deren Ablauf. Bei einem Restore innerhalb dieser Frist ist die Löschung erneut auszuführen (Datum der Löschung notieren).
- **Quellsysteme:** Ist die Person auch in HubSpot oder in n8n-Workflows gespeichert, dort ebenfalls löschen. Ein Webhook mit dem Ereignis `contact.deleted` kann das in n8n anstoßen. Ein späterer HubSpot-Import würde den Kontakt sonst wieder anlegen; eine Sperrliste gibt es bewusst nicht, weil sie selbst ein personenbezogenes Datum wäre (Entscheidung 4).
- **Nextcloud:** Die Kopien im Adressbuch und in der Aufgabenliste „SoloCRM“ (Aufgaben des Kontakts werden mitgelöscht) werden erst beim nächsten Abgleich gelöscht (Standard: spätestens nach 15 Minuten; sofort über **Einstellungen → Nextcloud → Jetzt abgleichen**). Ist die Verbindung getrennt oder pausiert, geschieht das nicht: dann die Einträge in Nextcloud von Hand löschen. Geräte, die das Adressbuch abonnieren, übernehmen die Löschung bei ihrer nächsten Synchronisation.
- **Logs:** enthalten nur Ids; der Löschvorgang wird mit Id und Anzahl der gelöschten Activities und Aufgaben protokolliert.

Die Löschung ist bewusst nur in der Oberfläche möglich, nicht über die REST-API (Entscheidung 5).

## Weitere Maßnahmen

- Hosting in der EU, keine externen Tracker, keine externen Schriftarten oder CDNs.
- Login mit optionaler Zwei-Faktor-Anmeldung (Authenticator-App) und Passkeys; Rate-Limit für Login, 2FA und Wiederherstellungscodes; Kontosperre nach 10 Fehlversuchen für 15 Minuten.
- API-Keys werden nur als Hash, Webhook-Secrets nur verschlüsselt gespeichert (ADR-010).
