# Entscheidungen des Auftraggebers

Stand 2026-12-15. **Leitlinie: so einfach wie möglich.**

## Im Umfang

| Thema | Entscheidung |
|---|---|
| Druckpfad | Variante C, schlank (ADR-0001). Spike freigegeben. |
| Laufzeit | .NET Framework 4.8 (auf allen Server-2019-Hosts vorhanden) |
| Architekturen | x64 und ARM64, kein x86 |
| Mailtext | **Nur Klartext** (escaped, Zeilenumbrüche erhalten) |
| Kein klassisches Outlook | **Klare Meldung**, kein EML-Fallback |
| Abgelehnte OMG-Abfrage | Meldung + Text in die Zwischenablage |
| Rechtsklick „PDF an Outlook“ | Ja (Kontextmenü für PDF-Dateien) |
| Druckername | Fest „PDF an Outlook“ |
| Vorgabeempfänger beim Drucken | Per Richtlinie, standardmäßig leer |
| Anhänge von Netzlaufwerken bzw. UNC | Nur per Richtlinie. OneDrive-Dateien sind erlaubt. |
| Exit-Codes | 0 = Entwurf angezeigt, Fehler ab 10 |
| Signierung | Interne PKI. AppLocker/WDAC derzeit nicht im Einsatz. |
| Lizenz | GPLv3 |
| WPP | Geplant nur für Win11-Clients, wird im Spike geprüft |

## Bewusst gestrichen

| Gestrichen | Folge |
|---|---|
| `--html` und HTML-Sanitizer | Kein HTML-Risiko, kein Parser |
| EML-Fallback | Kein MIME-Code. Ohne klassisches Outlook gibt es eine Meldung. |
| `--request-file` (JSON) | Kein JSON-Parser. Betreff und Empfänger stehen in der Kommandozeile (Restrisiko Audit-Logs). |
| Aufräum-Aufgabe (LOCAL SERVICE) | Der Agent räumt nur eigene Altaufträge auf |
| Mehrere Sitzungen pro Benutzer | Voraussetzung: eine Sitzung pro Benutzer (RDS-Standard) |
| Druckername nach Sprache | Fester Name |
| Benutzereinstellungen unter HKCU | Nur Richtlinien unter HKLM |

## Noch offen (nicht dringend)

| ID | Frage | Wann nötig |
|---|---|---|
| F18 | Gibt es ARM64-Geräte zum Testen? Das MSI wird laut Vorgabe trotzdem gebaut. | Phase 5 |
