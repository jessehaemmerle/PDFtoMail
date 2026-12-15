# Architektur

**Ziel:** den PDFMailer-Drucker ersetzen. **Leitlinie:** so einfach wie möglich. Es gibt nur einen Einstieg, den Drucker.

## Komponenten

```mermaid
flowchart LR
  APP["Beliebige Anwendung"] -- "Drucken" --> HQ["„PDF an Outlook“<br/>MPTPDF · NUL: · angehalten"]
  subgraph Sitzung["Benutzersitzung (Standardbenutzer)"]
    AG["PrintToOutlook.exe --agent<br/>(1 je Sitzung)"]
    W["PrintToOutlook.exe --job &lt;ordner&gt;<br/>(1 Prozess je Druckauftrag)"]
    OL["Outlook classic"]
  end
  HQ -- "nur eigene Aufträge (Spooler-ACL)" --> AG
  AG -- "XPS ohne Steuerzeichen → PDF" --> RQ["„PrintToOutlook (Render)“"]
  RQ -- "PDF ins eigene %TEMP%" --> AG
  AG --> W
  W -- "COM, ohne Send" --> OL
  POL[("HKLM\SOFTWARE\Policies\PrintToOutlook")] --> AG & W
  AG & W --> EVT[("Ereignisprotokoll")]
```

## Ablauf je Druckauftrag

1. **Agent** (läuft in jeder Sitzung, wird über `HKLM\…\Run` gestartet) bemerkt einen neuen Auftrag **seines** Benutzers in der angehaltenen Warteschlange.
2. Er liest den Auftrag (XPS) über die Spooler-API. Fremde Aufträge kann er nicht lesen, das verhindert der Spooler.
3. **Steuerzeichen** werden aus dem XPS-Text gelesen und **aus dem XPS entfernt** ([ADR-0005](adr/0005-steuerzeichen.md)).
4. Das bereinigte XPS wird über die Render-Warteschlange zu PDF gerendert, Ausgabe nach `%TEMP%\PrintToOutlook\<GUID>\<Dokumentname>.pdf`. Danach wird der Originalauftrag gelöscht.
5. Der Agent startet für die Mail einen eigenen Prozess (`--job <ordner>`). Er übergibt nur den Pfad des selbst angelegten GUID-Ordners, darin liegen PDF und die geprüften Mail-Daten. So blockiert ein hängendes Outlook den Agenten nicht.
6. Der Mail-Prozess prüft die Werte (Adressen, Betreff, Text), legt den Entwurf an, ruft `Display()` auf, setzt den Text vor die Signatur und löscht den Ordner.

Ist kein klassisches Outlook verfügbar (oder das neue Outlook aktiv), erscheint eine Meldung, und das PDF bleibt im Temp-Ordner, bis der Benutzer die Meldung schließt. Das Speichern woanders hin bietet die Meldung **nicht** an, um die Sache einfach zu halten.

## Projektstruktur (ab Phase 3)

```
src/PrintToOutlook/          EXE (net48): --agent, --job
src/PrintToOutlook.Setup/    Helfer für den Installer: Warteschlangen anlegen/entfernen
tests/PrintToOutlook.Tests/  Unit-Tests (Steuerzeichen, Prüfungen, Fake-COM ohne Send)
installer/                   WiX, install.cmd, uninstall.cmd
policy/                      ADMX/ADML
build.ps1                    reproduzierbarer Build, optional signieren
```

Eine **öffentliche Kommandozeile für Fachprogramme gibt es nicht**. `--agent` und `--job` sind interne Modi.

## Richtlinien (HKLM\SOFTWARE\Policies\PrintToOutlook)

| Wert | Standard | Zweck |
|---|---|---|
| `DefaultTo` / `DefaultCc` | leer | Vorgabeempfänger, wenn das Dokument keine mitbringt |
| `SendUsingAccount` | leer | Absenderkonto (Anzeigename oder SMTP-Adresse) |
| `OutlookTimeoutSeconds` | 60 | Gesamt-Timeout für Outlook |
| `MaxJobSizeMB` | 50 | Obergrenze je Druckauftrag |
| `LogFile` | leer | optional zusätzlich eine Logdatei (sonst nur Ereignisprotokoll) |

Benutzereinstellungen unter HKCU gibt es nicht.

## Prüfung der Werte aus Steuerzeichen

Die Werte stammen aus dem Dokumentinhalt, also potenziell aus Kundendaten. Sie werden deshalb streng geprüft:

- **Adressen:** Trennung an `;` und `,`, jedes Element mit `System.Net.Mail.MailAddress` geprüft, nur reine Adressen, höchstens 50. Ungültige Adressen werden **nicht** übernommen, und es erscheint ein Hinweis.
- **Betreff:** Steuerzeichen inkl. CR/LF werden entfernt, Länge ≤ 255.
- **Text:** Klartext, HTML-escaped, Zeilenumbrüche werden zu `<br>`, Länge begrenzt.
- **Dateiname des PDFs:** aus dem Dokumentnamen bzw. Steuerzeichen, auf erlaubte Zeichen reduziert, ohne reservierte Namen, Endung `.pdf`.
