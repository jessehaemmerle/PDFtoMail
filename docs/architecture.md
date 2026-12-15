# Architektur (schlanke Fassung)

**Leitlinie: so einfach wie möglich.** Es gibt eine EXE, eine Pipeline, wenige Einstellungen und keine optionalen Extras.

## Komponenten

```mermaid
flowchart LR
  subgraph Sitzung["Benutzersitzung (Standardbenutzer)"]
    FP["Fachprogramm"] -- "--to --cc --subject --body-file --attach" --> EXE
    RK["Rechtsklick auf PDF"] -- "--attach &lt;pdf&gt;" --> EXE
    AG["PrintToOutlook.exe --agent<br/>(1 je Sitzung)"] -- "--from-printer &lt;pdf&gt;" --> EXE
    EXE["PrintToOutlook.exe<br/>prüfen → private Kopie → Outlook"]
    EXE -- "COM, ohne Send" --> OL["Outlook classic"]
  end
  APP["Beliebige Anwendung"] -- "Drucken" --> HQ["„PDF an Outlook“<br/>angehalten"]
  HQ -- "nur eigene Aufträge" --> AG
  AG -- "XPS → PDF ins eigene %TEMP%" --> RQ["„PrintToOutlook (Render)“"]
  POL[("HKLM\SOFTWARE\Policies\PrintToOutlook")] --> EXE & AG
  EXE & AG --> EVT[("Ereignisprotokoll")]
```

Alle drei Einstiege landen in **derselben Pipeline**:

1. Kontext prüfen: Ist die Sitzung interaktiv, und ist das Programm **nicht** erhöht gestartet?
2. Argumente prüfen: Adressen, Betreff und Text (Klartext).
3. Anhänge prüfen und über dasselbe Datei-Handle in einen privaten Temp-Ordner kopieren.
4. Ist klassisches Outlook verfügbar? Wenn nicht: Meldung, Exit-Code, Ende.
5. Entwurf anlegen, `Display()`, Text vor die Signatur setzen, Kopien löschen.

## Projektstruktur (ab Phase 3)

```
src/PrintToOutlook/          EXE (net48): CLI, --agent, --from-printer
src/PrintToOutlook.Setup/    Helfer für den Installer: Warteschlangen anlegen/entfernen
tests/PrintToOutlook.Tests/  Unit-Tests
installer/                   WiX, install.cmd, uninstall.cmd
policy/                      ADMX/ADML
build.ps1                    reproduzierbarer Build, optional signieren
```

## Kommandozeile

```
PrintToOutlook.exe [--to "a@b.at;c@d.at"] [--cc "..."] [--subject "..."]
                   [--body "..." | --body-file "C:\...\text.txt"] --attach "C:\...\x.pdf" [--attach ...]
```

Der Text ist immer **Klartext**: Er wird HTML-escaped, und Zeilenumbrüche werden zu `<br>`. Exit-Code `0` = Entwurf angezeigt, Fehler ab `10`. Meldungen kommen auf Deutsch oder Englisch, je nach Systemsprache.

## Richtlinien (HKLM\SOFTWARE\Policies\PrintToOutlook)

| Wert | Standard | Zweck |
|---|---|---|
| `AllowUncPaths` | 0 | Anhänge von UNC-Pfaden bzw. Netzlaufwerken zulassen |
| `MaxAttachmentSizeMB` | 25 | Obergrenze je Anhang |
| `MaxAttachments` | 10 | Höchstzahl an Anhängen |
| `OutlookTimeoutSeconds` | 60 | Gesamt-Timeout für Outlook |
| `PrinterDefaultTo` / `PrinterDefaultCc` | leer | Vorgabeempfänger beim Drucken |
| `SendUsingAccount` | leer | Absenderkonto (Anzeigename oder SMTP-Adresse) |
| `LogFile` | leer | optional zusätzlich eine Logdatei (sonst nur Ereignisprotokoll) |

Es gibt **keine Benutzereinstellungen unter HKCU**. Damit kann auch nichts eine Richtlinie lockern.

## Eingabeprüfung

- **Pfade:** Die Datei wird einmal geöffnet (Schreiben und Löschen durch andere gesperrt). Prüfen und Kopieren laufen über dieses Handle, damit niemand die Datei zwischendurch austauschen kann.
  - Abgelehnt werden: Gerätepfade, ADS (`:` nach dem Laufwerksbuchstaben) sowie **umleitende Reparse-Points** (Symlink, Junction, Mount-Point) auf jeder Pfadkomponente.
  - Ohne Richtlinie ebenfalls abgelehnt: UNC-Pfade und Netzlaufwerke.
  - **OneDrive-Dateien sind erlaubt**. Ihr Reparse-Point leitet nicht um, und wir lesen den Inhalt ohnehin selbst. Das ist eine bewusste Auslegung der Vorgabe, damit der Rechtsklick in OneDrive-Ordnern funktioniert.
- **PDF:** `%PDF-` am Dateianfang (in den ersten 1024 Bytes), Größe und Anzahl laut Richtlinie.
- **Adressen:** Trennung an `;` und `,`, jedes Element mit `System.Net.Mail.MailAddress` geprüft, nur reine Adressen.
- **Betreff:** Steuerzeichen inkl. CR/LF werden entfernt, Länge ≤ 255.
- **Text:** `--body-file` als UTF-8 mit oder ohne BOM, ungültiges UTF-8 führt zu einem Fehler, Größenlimit 1 MB. Danach wird der Text HTML-escaped.
