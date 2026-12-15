# Entscheidungen des Auftraggebers

Stand 2026-12-15. **Ziel: den PDFMailer-Drucker ersetzen. Leitlinie: so einfach wie möglich.**

## Im Umfang

| Thema | Entscheidung |
|---|---|
| Einstieg | **Nur der Drucker** „PDF an Outlook“. Keine Kommandozeile für Fachprogramme, kein Rechtsklick. |
| Übernahme aus dem Dokument | Bringt das druckende Programm Empfänger, Betreff usw. mit (PDFMailer-Steuerzeichen), werden sie übernommen ([ADR-0005](adr/0005-steuerzeichen.md)) |
| Druckpfad | Variante C (ADR-0001), Spike freigegeben |
| Laufzeit | .NET Framework 4.8 |
| Architekturen | x64 und ARM64, kein x86 |
| Mailtext | Nur Klartext |
| Kein klassisches Outlook | Klare Meldung, kein Fallback |
| Abgelehnte OMG-Abfrage | Meldung + Text in die Zwischenablage |
| Druckername | Fest „PDF an Outlook“ |
| Vorgabeempfänger | Per Richtlinie, standardmäßig leer |
| Signierung | Interne PKI |
| Lizenz | GPLv3 |
| WPP | Geplant nur für Win11-Clients, wird im Spike geprüft |
| RDS | Eine Sitzung pro Benutzer ist Voraussetzung |

## Bewusst gestrichen

Kommandozeile für Fachprogramme, Rechtsklick, HTML-Text, EML-Fallback, `--request-file`, Aufräum-Aufgabe, Unterstützung mehrerer Sitzungen pro Benutzer, Druckername nach Sprache, Benutzereinstellungen unter HKCU.

## Offen

| ID | Frage | Warum nötig |
|---|---|---|
| **F19** | **Welche PDFMailer-Steuerzeichen verwenden eure Programme?** Am besten ein Beispiel aus einer Druckvorlage (mit Testdaten), z. B. die Zeile für Empfänger und Betreff. Alternativ die PDFMailer-Dokumentation zu den E-Mail-Steuerzeichen (die Seite `pm6setup.gotomaxx.com/…/controls-email.html` ist aus meiner Umgebung nicht erreichbar). | Ohne die genaue Syntax kann ich die Übernahme nicht kompatibel bauen |
| F20 | Welche PDFMailer-Version ist im Einsatz? | Die Syntax kann sich zwischen Versionen unterscheiden |
| F18 | Gibt es ARM64-Geräte zum Testen? | Phase 5 |
