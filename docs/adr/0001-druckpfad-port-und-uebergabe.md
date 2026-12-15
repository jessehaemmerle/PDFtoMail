# ADR-0001: Druckpfad – wie das PDF vom Drucker in die richtige Sitzung kommt

- **Status:** Vorgeschlagen. Variante C ist als Spike-Ziel freigegeben, die Entscheidung fällt nach dem Spike.
- **Datum:** 2026-12-15 (am selben Tag vereinfacht)

> **[ungetestet]** heißt, dass das Verhalten nicht auf Windows geprüft wurde. **[dok.]** heißt, dass es laut Microsoft-Dokumentation so ist, aber nicht getestet wurde.

## Problem

Der Spooler läuft als SYSTEM in Session 0. Das PDF muss aber **sicher beim richtigen Benutzer in seiner Sitzung** ankommen, auch wenn auf einem RDS-Host mehrere Benutzer gleichzeitig drucken. Einen eigenen Treiber, Kernel-Code oder einen SYSTEM-Dienst zur Laufzeit soll es nicht geben.

## Varianten

**A – Dateiport in einen gemeinsamen Ordner, Agent holt ab.** Abgelehnt. Ein localmon-Port schreibt immer in **dieselbe** Datei **[ungetestet]**. Daraus folgt eines von drei Problemen:

- Aufträge überschreiben sich gegenseitig.
- Ein Benutzer blockiert mit einer vorab angelegten Datei die Warteschlange für alle.
- Man braucht einen SYSTEM-Dienst, der zuordnet.

**B – eigener Port-Monitor.** Abgelehnt. Das wäre eigener Code im Spooler als SYSTEM, also genau die Angriffsklasse von PrintNightmare. Windows Protected Print Mode blockiert solche DLLs ([dok.](https://learn.microsoft.com/windows/modern-print/windows-protected-print-mode/more-information-on-windows-protected-print-mode-for-enterprises-and-developers)).

**C – Auftrag bleibt im Spooler, der Besitzer holt ihn selbst ab (empfohlen):**

```
Anwendung ─▶ „PDF an Outlook“      Treiber Microsoft Print To PDF, Port NUL:, dauerhaft ANGEHALTEN
                │  Auftrag wartet (XPS)
Agent des ◀─────┘  ReadPrinter("PDF an Outlook,Job N")   ← der Spooler lässt nur den Besitzer lesen
Besitzers ─▶ „PrintToOutlook (Render)“  StartDocPrinter(XPS_PASS, Ausgabedatei = %TEMP%\…\<GUID>.pdf)
           ─▶ Auftrag N löschen ─▶ PrintToOutlook.exe --job <GUID-Ordner>
```

- Die **Zugriffskontrolle macht der Spooler**: Ein Benutzer kann nur seine eigenen Aufträge lesen **[ungetestet → H3]**. Es gibt keinen gemeinsamen Ordner und keine eigene ACL-Logik.
- Jeder Auftrag hat eine eigene Job-ID und jede Ausgabe einen eigenen GUID-Pfad. **Überschreiben ist damit ausgeschlossen.**
- Das PDF entsteht direkt im `%TEMP%` des Benutzers, geschrieben in seinem Kontext.
- Es werden nur Inbox-Treiber, Inbox-Port und klassische winspool-Funktionen verwendet. `StartXpsPrintJob` ist „not supported“ ([dok.](https://learn.microsoft.com/windows/win32/api/xpsprint/nf-xpsprint-startxpsprintjob)) und wird nicht genutzt.

**D – Print Support App (Win11).** Für jetzt abgelehnt: Windows 10 und Server 2019/2022 werden nicht unterstützt. D kommt nur in Frage, falls C unter WPP auf den Win11-Clients scheitert (H10). Einen anderen Einstieg als den Drucker gibt es nicht, weil das Produkt nur den PDFMailer-Drucker ersetzt.

Nebeneffekt von C: Wir haben das Dokument vor dem Rendern als XPS in der Hand. Dadurch lassen sich PDFMailer-Steuerzeichen auslesen und entfernen ([ADR-0005](0005-steuerzeichen.md)).

## Bewusste Vereinfachungen

- **Eine Sitzung pro Benutzer** (RDS-Standard „Benutzer auf eine Sitzung beschränken“) ist Voraussetzung und wird dokumentiert. Hat jemand doch zwei Sitzungen, können beide Agenten denselben Auftrag sehen. Im ungünstigsten Fall öffnen sich dann zwei Entwürfe beim **selben** Benutzer. Das ist ein Komfortproblem, keine Sicherheitslücke.
- **Kein Aufräumdienst.** Der Agent verwirft eigene Altaufträge beim Start. Aufträge von Benutzern, die nie wieder kommen, entfernt ein Admin oder die Deinstallation.
- **Ein fester Druckername:** „PDF an Outlook“.

## Hypothesen für den Spike

| ID | Hypothese |
|---|---|
| H1 | Ein Standardbenutzer wird über neue Aufträge benachrichtigt und sieht Besitzer und Status. |
| **H2** | Ein Standardbenutzer kann seinen **eigenen** angehaltenen Auftrag per `ReadPrinter` vollständig als XPS lesen. |
| **H3** | Ein Standardbenutzer kann **fremde** Aufträge weder lesen noch löschen. |
| H4 | `StartDocPrinter` mit `XPS_PASS` und Ausgabedatei erzeugt ohne Dialog ein korrektes PDF, das dem Benutzer gehört. |
| H5 | Ein Standardbenutzer kann seinen eigenen Auftrag löschen. |
| H6 | Zwei Benutzer drucken parallel je 20 Aufträge auf RDS: keiner geht verloren, keiner wird vertauscht. |
| H8 | Welche Metadaten fremder Aufträge (Dokumentname) sind sichtbar? (nur zur Information) |
| H10 | Funktioniert C auf einem Win11-Client mit aktiviertem WPP? |
| H12 | Text aus dem Fachprogramm (Steuerzeichen) steht lesbar im XPS (`Glyphs UnicodeString`). |

Anleitung: [docs/spike/phase2-spike.md](../spike/phase2-spike.md).
