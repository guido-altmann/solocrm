# ADR-017: KI-Zusammenfassung der Aktivitäten über ein Modell-Deployment in Foundry

**Status:** Accepted
**Datum:** 2026-12-08
**Entscheider:** Guido Altmann

## Kontext
SOL-14: Beim Öffnen eines Kontakts, einer Organisation oder einer Anfrage soll eine KI-Zusammenfassung der Notizen und Aktivitäten oberhalb der Timeline stehen, damit ich mich schnell auf ein Gespräch vorbereiten kann. Neu erzeugt wird sie automatisch, sobald seit der letzten Zusammenfassung Aktivitäten dazugekommen sind; zusätzlich gibt es einen Button „Aktualisieren“.

ADR-016 legt fest, dass KI-Features in der App laufen, und hat Azure AI Foundry in Germany West Central eingerichtet (Projekt, `Standard`-Deployment, Anmeldung über `DefaultAzureCredential`). Anders als bei der Anreicherung gehen hier aber CRM-Inhalte an das Modell: Notizen, Gesprächsprotokolle und importierte E-Mails, also personenbezogene Daten.

## Entscheidung
1. **Direkter Aufruf eines Modell-Deployments statt eines Agents.** Die App ruft die Responses API am bestehenden Projekt-Endpunkt mit dem Namen eines Modell-Deployments auf (`GetProjectResponsesClientForModel`). Endpunkt und Anmeldung sind dieselben wie bei der Anreicherung; neu ist nur `Ai__SummaryModel`. Das Deployment ist vom Typ `Standard` in Germany West Central (nicht `GlobalStandard` und nicht `DataZoneStandard`, Begründung in ADR-016, Punkt 6). Die Instructions stehen im Code und sind damit versioniert und testbar. Ohne `Ai__SummaryModel` ist die Karte unsichtbar.
2. **Keine Tools, keine Speicherung beim Dienst.** Das Modell bekommt kein Tool, insbesondere keine Websuche. Damit fällt die gesamte Verarbeitung unter den Auftragsverarbeitungsvertrag von Microsoft (Products and Services DPA); das Restrisiko der Websuche aus ADR-016 entsteht hier nicht. Jeder Aufruf ist eigenständig (`store: false`), Prompts und Antworten werden nicht zum Training genutzt.
3. **Umfang wie die Timeline.** Zusammengefasst werden die Aktivitäten, die die Timeline des Objekts zeigt (SPEC 2.5): bei einer Organisation auch die ihrer Kontakte und Anfragen, bei einem Kontakt auch die der Anfragen, bei denen er Ansprechpartner ist. Tasks und Audit-Einträge gehören nicht dazu. Die Zuordnung zum Umfang ist dieselbe Klasse wie in der Timeline (`TimelineScope`).
4. **Datenminimierung.** Pro Aktivität gehen Art, Datum, Richtung (bei E-Mails), Betreff, Text und bei aggregierten Einträgen der Name des Bezugs („via Max Mustermann“) an das Modell, dazu Typ und Name des Objekts. Keine Stammdaten wie E-Mail-Adressen, Telefonnummern oder Anschriften. Das Fenster sind die letzten 12 Monate, höchstens 50 Aktivitäten; jeder Text wird auf 2.000 Zeichen gekürzt, die Eingabe insgesamt auf 40.000 Zeichen. In Logs stehen nur Ids, Anzahl der Aktivitäten, Dauer und Tokenzahlen, nie Inhalte.
5. **Speicherung mit Fingerabdruck.** Je Objekt gibt es höchstens eine `ActivitySummary` (Markdown, Modell, Tokenzahlen, Fingerabdruck). Der Fingerabdruck ist ein SHA-256 über Id und `UpdatedAt` aller Aktivitäten im Umfang, nicht nur im Fenster. Neue, geänderte und gelöschte Aktivitäten machen die Zusammenfassung veraltet; ältere Aktivitäten, die aus dem Fenster fallen, nicht, solange noch eine im Fenster liegt. Liegt keine mehr darin, gilt sie als veraltet und wird beim nächsten Öffnen gelöscht. Die Zusammenfassung ist abgeleitet: Sie wird nicht auditiert, nicht exportiert (US-19) und per `ON DELETE CASCADE` mit ihrem Objekt gelöscht. Bei der DSGVO-Löschung eines Kontakts (US-20) werden **alle** Zusammenfassungen gelöscht, weil seine Inhalte auch in den Zusammenfassungen von Organisationen und Anfragen stehen können; sie entstehen beim nächsten Öffnen neu. Gelöscht wird vor und nach dem Entfernen des Kontakts.
6. **Synchroner Aufruf aus der Oberfläche, ohne Queue.** Die Detailseite fragt nach dem Rendern den Stand ab und stößt bei veralteter Zusammenfassung die Erzeugung an. Die Seite bleibt dabei bedienbar. Das Ergebnis wird nur gebraucht, solange die Seite offen ist; ein Hintergrundprozessor wie bei der Anreicherung (ADR-016, Punkt 3) brächte Polling und eine weitere Tabelle ohne Nutzen. Vor dem Speichern prüft der Handler, ob alle an das Modell gesendeten Aktivitäten noch unverändert existieren; sonst verwirft er die Antwort, damit keine gelöschten Inhalte (z. B. eines während des Aufrufs gelöschten Kontakts) gespeichert werden. Neu hinzugekommene Aktivitäten verwerfen sie nicht, die Zusammenfassung bleibt dann veraltet. Öffnen zwei Tabs dasselbe Objekt, verhindert ein eindeutiger Index eine zweite Zeile; der langsamere Aufruf überschreibt die schnellere Zusammenfassung. Schlägt das Speichern fehl (Index, gelöschter Datensatz oder gelöschte Zusammenfassung), wird einmal neu geprüft und gespeichert. Ein Tageslimit gibt es nicht: Es wird nur erzeugt, wenn sich Aktivitäten geändert haben.
7. **Prompt Injection.** Aktivitäten (vor allem importierte E-Mails) können Text enthalten, der wie eine Anweisung aussieht. Die Instructions erklären die Einträge zu Daten. Da das Modell keine Tools hat und die Antwort nur als Markdown ohne Roh-HTML gerendert wird (SPEC 2.3, Activity), kann eine eingeschleuste Anweisung höchstens die Zusammenfassung selbst verfälschen.

## Betrachtete Optionen
### Provider
#### A: Modell-Deployment direkt (gewählt)
**Pro:** Schlank: kein zweiter Agent in Foundry, nur ein Deployment-Name. Instructions im Repo, versioniert und testbar. Ohne Tools vollständig im Auftragsverarbeitungsvertrag. **Contra:** Instructions lassen sich nur mit einem Deployment der App ändern.
#### B: Zweiter Foundry-Agent ohne Tools
**Pro:** Instructions und Modell in Foundry änderbar. **Contra:** Zusätzliche Konfiguration außerhalb des Repos, die nicht automatisiert testbar ist; für eine Zusammenfassung ohne Tools bringt ein Agent nichts.
#### C: Bestehenden Anreicherungs-Agent mitnutzen
**Contra:** Er hat die Websuche; CRM-Inhalte dürfen nicht in einen Kontext mit Websuche gelangen.

### Auslösung
#### A: Automatisch beim Öffnen, wenn veraltet (gewählt)
Wie im Ticket gewünscht. **Contra:** Ein API-Aufruf pro Öffnen nach jeder Änderung.
#### B: Nur Hinweis „Neue Aktivitäten“ und Button
**Pro:** Keine Aufrufe ohne Bedarf. **Contra:** Ein Klick mehr vor jedem Gespräch; widerspricht dem Ticket.

### Verarbeitung
#### A: Synchron aus dem Handler (gewählt)
Siehe Punkt 6.
#### B: Queue mit Hintergrundprozessor wie bei der Anreicherung
**Pro:** Überlebt das Schließen der Seite. **Contra:** Mehr Code und Polling für ein Ergebnis, das nur bei offener Seite gebraucht wird.

## Konsequenzen
- Leichter: Weitere KI-Features ohne Websuche (z. B. SOL-15) können denselben Weg über ein Modell-Deployment gehen.
- Schwerer: Ändern sich Umfang oder Fenster, ändert sich der Fingerabdruck nicht automatisch; eine Änderung der Regeln braucht ggf. ein Löschen der gespeicherten Zusammenfassungen per Migration.
- Später prüfen: Ob eine Mindestanzahl an Aktivitäten (z. B. erst ab 2) sinnvoll ist; ob die Instructions für E-Mail-lastige Verläufe taugen.
