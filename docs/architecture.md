# Architektur und Komponenten (Entwurf Phase 1)

Grundlage: [ADR-0001](adr/0001-druckpfad-port-und-uebergabe.md) (Variante C), [ADR-0002](adr/0002-laufzeitumgebung.md), [ADR-0003](adr/0003-installer-und-verteilung.md), [ADR-0004](adr/0004-outlook-anbindung-und-fallback.md).

## Komponentendiagramm

```mermaid
flowchart LR
  subgraph Sitzung["Benutzersitzung (Standardbenutzer, mittlere Integrität)"]
    FP["Fachprogramm"]
    APP["Beliebige Anwendung"]
    CLI["PrintToOutlook.exe<br/>(CLI-Modus)"]
    AG["PrintToOutlook.exe --agent<br/>(1 Prozess je Sitzung)"]
    W["Worker<br/>PrintToOutlook.exe --request &lt;manifest&gt;<br/>(1 Prozess je Mail)"]
    TMP[("%TEMP%\PrintToOutlook\&lt;GUID&gt;\<br/>Kopien, PDF, Manifest, EML")]
    OL["Outlook classic<br/>(COM-Server, Out-of-Process)"]
    EML["Standard-Handler .eml<br/>(z. B. neues Outlook)"]
  end

  subgraph Spooler["Print Spooler (SYSTEM, Session 0) – nur Inbox-Komponenten"]
    HQ["Warteschlange „PDF an Outlook“<br/>MPTPDF · Port NUL · ANGEHALTEN"]
    RQ["Warteschlange „PrintToOutlook (Render)“<br/>MPTPDF"]
  end

  subgraph Konfig["Konfiguration (nur lesend)"]
    POL[("HKLM\SOFTWARE\Policies\PrintToOutlook")]
    USR[("HKCU\SOFTWARE\PrintToOutlook<br/>(darf nur verschärfen)")]
  end

  EVT[("Ereignisprotokoll<br/>Quelle PrintToOutlook")]

  FP -- "Argumente + Dateipfade" --> CLI
  APP -- "Druckauftrag (XPS-Spool)" --> HQ
  CT["Aufräum-Aufgabe<br/>LOCAL SERVICE + Task-SID<br/>--purge-stale"] -- "SetJob(DELETE) alter Aufträge" --> HQ
  HQ -- "Änderungsbenachrichtigung,<br/>ReadPrinter (nur eigener Job)" --> AG
  AG -- "XPS_PASS + pOutputFile" --> RQ
  RQ -- "PDF, geschrieben im Benutzerkontext" --> TMP
  AG -- "Manifest (nur GUID-Pfad in Kommandozeile)" --> W
  CLI -- "validierte Kopien" --> TMP
  CLI -- "IDispatch (Allowlist, kein Send)" --> OL
  W -- "IDispatch (Allowlist, kein Send)" --> OL
  CLI -. "Fallback: ShellExecute(.eml)" .-> EML
  W -. "Fallback" .-> EML
  POL --> CLI & AG & W
  USR --> CLI & AG & W
  CLI & AG & W --> EVT
```

CLI und Worker sind **derselbe Code** mit einer gemeinsamen Pipeline: *Eingabe → Validierung → private Kopie → Mail-Modul*. Der Worker bekommt seine Eingabe nur aus einem Manifest, das der Agent selbst im Temp-Verzeichnis des Benutzers erzeugt hat.

## Ablauf CLI

```mermaid
sequenceDiagram
  participant FP as Fachprogramm
  participant C as CLI
  participant T as %TEMP% (privat)
  participant O as Outlook (COM)
  FP->>C: --to … --subject … --body-file … --attach …
  C->>C: Richtlinien laden (HKLM, HKCU nur verschärfend)
  C->>C: Kontext prüfen (nicht erhöht, interaktiv)
  C->>C: Argumente parsen und validieren (Adressen, Betreff, Text, Anzahl)
  loop je Anhang
    C->>C: Datei-Handle öffnen (kein Reparse, kein ADS, lokal/UNC per Richtlinie)
    C->>C: am Handle prüfen: Größe, %PDF-, finaler Pfad
    C->>T: Inhalt aus DEMSELBEN Handle kopieren (kein TOCTOU)
  end
  C->>O: CreateItem(0), To, CC, Subject, Attachments.Add, [SendUsingAccount]
  C->>O: Display(false)
  C->>O: HTMLBody lesen → escapten Text nach <body> einsetzen → schreiben
  C->>T: private Kopien löschen
  C-->>FP: Exit-Code 0
```

## Ablauf Drucker

```mermaid
sequenceDiagram
  participant A as Anwendung
  participant H as Halte-Warteschlange
  participant G as Agent (Sitzung des Besitzers)
  participant R as Render-Warteschlange
  participant W as Worker
  A->>H: Drucken (Auftrag N, Besitzer = Benutzer)
  H-->>G: Benachrichtigung (neuer/geänderter Auftrag)
  G->>G: eigener Benutzer? Spooling fertig? Sperre im privaten Namespace
  G->>H: OpenPrinter("…,Job N") + ReadPrinter → XPS
  G->>R: StartDocPrinter(XPS_PASS, pOutputFile=%TEMP%\…\<GUID>\Name.pdf) + WritePrinter
  R-->>G: Auftrag fertig (PDF liegt vor, Besitzer = Benutzer)
  G->>H: SetJob(N, DELETE)
  G->>W: Start mit Manifest-Pfad
  W->>W: gleiche Pipeline wie CLI (Validierung, Outlook/EML)
```

## Geplante Projektstruktur (ab Phase 3)

```
src/PrintToOutlook/            EXE (net48, Subsystem Windows): CLI, --agent, --request
  Cli/                         Parser, Exit-Codes, zweisprachige Meldungen (de/en)
  Validation/                  Pfade, PDF, Adressen, Betreff, Text
  Html/                        Escaping, Allowlist-Sanitizer (nur mit --html)
  Mail/                        OutlookGateway (Allowlist), EmlWriter, Outlook-Erkennung
  Printing/                    Spooler-P/Invoke, Agent, Renderer (ab Phase 4)
  Policy/                      HKLM/HKCU-Zusammenführung („nur verschärfen“)
  Logging/                     Ereignisprotokoll, optional Datei, Maskierung
src/PrintToOutlook.Setup/      Setup-Helfer für Warteschlangen/Port (nur Installer)
tests/PrintToOutlook.Tests/    Unit-Tests (Fake-COM, Validierung, MIME, HTML)
installer/                     WiX-Quellen, install.cmd/uninstall.cmd
policy/                        ADMX + ADML (de-DE, en-US)
build.ps1                      reproduzierbarer Build, optional Signierung
```

**Eine EXE für alle Laufmodi** bedeutet: nur eine Datei zum Signieren und Freigeben. Sie läuft im Windows-Subsystem, damit beim Aufruf aus GUI-Fachprogrammen kein Konsolenfenster aufblitzt. Hat der Aufrufer eine Konsole, schreibt sie Meldungen per `AttachConsole(ATTACH_PARENT_PROCESS)` nach stderr.

## Entwurf Richtlinien (Auszug, Details in Phase 5)

| Wert (HKLM\SOFTWARE\Policies\PrintToOutlook) | Typ | Standard | HKCU darf … |
|---|---|---|---|
| `Mode` | `Auto` / `ClassicOnly` / `EmlOnly` | `Auto` | nichts |
| `AllowUncPaths` (UNC und gemappte Netzlaufwerke) | DWORD | 0 | nur 1 → 0 |
| `AllowCloudFiles` (OneDrive-Platzhalter, F3) | DWORD | 0 | nur 1 → 0 |
| `AllowHtmlBody` (F4, ADR-0005) | DWORD | 1 | nur 1 → 0 |
| `MaxAttachmentSizeMB` | DWORD | 25 | nur verkleinern |
| `MaxAttachments` | DWORD | 10 | nur verkleinern |
| `MaxSubjectLength` | DWORD | 255 | nur verkleinern |
| `OutlookTimeoutSeconds` | DWORD | 60 | nur verkleinern |
| `PrinterDefaultTo` / `PrinterDefaultCc` | String | leer | nichts |
| `SendUsingAccount` | String (Anzeigename oder SMTP-Adresse) | leer | nichts |
| `StaleMinutes` (Agent und Aufräum-Aufgabe, F7) | DWORD | 60 | nichts |
| `LogLevel` / `LogFile` | DWORD / String | Info / aus | nichts |

## Entwurf Eingabevalidierung (verbindlich ab Phase 3)

- **Pfade:** Verarbeitet wird ausschließlich über das Datei-Handle: `CreateFile` mit `FILE_FLAG_OPEN_REPARSE_POINT` und Share-Mode ohne Write/Delete. Abgelehnt werden: `\\.\`- und `\\?\GLOBALROOT`-Gerätepfade, `:` außer nach dem Laufwerksbuchstaben (ADS), Reparse-Points auf **jeder** Pfadkomponente, UNC sowie **gemappte Netzlaufwerke** (`GetDriveType == DRIVE_REMOTE`) ohne Richtlinie. Den finalen Pfad liefert `GetFinalPathNameByHandle`. Ausnahme ggf. für OneDrive-Platzhalter oder Dedup (F3).
- **PDF:** Prüfung der Magic Bytes `%PDF-` in den ersten 1024 Bytes (so tolerant wie PDF-Reader), dazu Größe und Anzahl laut Richtlinie. Der Dateiname des Anhangs wird bereinigt (keine Steuerzeichen, keine reservierten Namen, Endung `.pdf`).
- **Adressen:** Aufteilen an `;` und `,`, jedes Element mit `System.Net.Mail.MailAddress` parsen und zusätzlich verlangen, dass `Address` dem getrimmten Element entspricht (keine Display-Name-Tricks und keine Kommentare). Höchstzahl an Empfängern.
- **Betreff:** Unicode-Kategorie `Cc`/`Cf` entfernen (inkl. CR/LF, Bidi-Steuerzeichen), auf Richtlinien-Länge kürzen.
- **Text:** `--body-file` als UTF-8 mit oder ohne BOM, **strikt** (ungültige Bytes → Fehler), Größenlimit. Ohne `--html`: HTML-escapen, Zeilenumbrüche → `<br>`. Mit `--html` (nur wenn die Richtlinie es erlaubt): eigener strenger Sanitizer nach [ADR-0005](adr/0005-html-sanitizer.md). Keine `script`/`style`/`iframe`/`object`, keine `on*`-Attribute, **kein `src`** und keine CSS-`url()` (externe Bilder bzw. UNC-Pfade würden NTLM-Hashes preisgeben), `href` nur `https:`/`mailto:`.
- **Auftragsdatei** (`--request-file`, F14): gleiche Prüfregeln wie `--body-file`, festes JSON-Schema, unbekannte Felder führen zu einem Fehler.
