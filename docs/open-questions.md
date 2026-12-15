# Fragen an den Auftraggeber – Antworten und Folgen

Stand 2026-12-15. Beantwortet in der Abstimmung nach Phase 1 bzw. vor Durchführung des Spikes.

| ID | Frage | Antwort | Folge für das Design |
|---|---|---|---|
| F1 | Variante C als Spike-Ziel? | **Freigegeben** | Spike siehe [docs/spike/phase2-spike.md](spike/phase2-spike.md) |
| F2 | Mehrere RDS-Sitzungen pro Benutzer? | **Unbekannt** | Das Design deckt mehrere Sitzungen ab (Sperre im privaten Namespace). Spike-Test T4 ist **Pflicht**. |
| F3 | Herkunft der PDFs (lokal, UNC, OneDrive)? | **Unbekannt** | **Strenger Standard:** nur lokale Pfade. UNC und gemappte Netzlaufwerke über die Richtlinie `AllowUncPaths`. OneDrive-Platzhalter bzw. Cloud-Files-Reparse-Tags über die Richtlinie `AllowCloudFiles`. Symlinks, Junctions und Mount-Points bleiben immer verboten. |
| F4 | HTML-Modus? | **Ja, einfaches HTML** | `--html` mit **eigenem, strengem Sanitizer ohne Fremdbibliothek** → [ADR-0005](adr/0005-html-sanitizer.md) |
| F5 | .NET 4.8 auf Server 2019? | **Ja, überall** | Ziel `net48` bleibt. ADR-0002 angenommen. |
| F6 | 32-Bit-Windows-10? | **Nein** | Kein x86-MSI |
| F7 | Aufräumen fremder Altaufträge? | **Geplante Aufgabe als LOCAL SERVICE** mit Task-SID und nur „Dokumente verwalten“ | Spike-Test T9. Threat Model TB7. |
| F8 | Windows Protected Print Mode? | **Geplant, nur für Windows-11-Clients** | Spike-Test T6 auf Win11 ist **Pflicht**. RDS-Hosts sind nicht betroffen. Scheitert C unter WPP, bleiben auf diesen Clients CLI und „Senden an“, und für den Druckpfad folgt ein ADR zu Variante D. |
| F9 | Code-Signing / Anwendungssteuerung? | **Interne PKI**. AppLocker und WDAC werden derzeit nicht eingesetzt. | Signierung per Thumbprint im Build-Skript. AppLocker- bzw. WDAC-Regeln werden trotzdem dokumentiert (Vorgabe), haben aber niedrigere Priorität. |
| F10 | „Senden an“ im Explorer? | **Ja** | MSI-Feature „Senden an“, standardmäßig aus |
| F11 | RemoteApp auf RDS? | **Nein** | T7 nur für Vollbild-Sitzungen |
| F12 | Lizenz? | **GPLv3 beibehalten** | Keine MS-RL-Binaries im MSI (ADR-0003). Abhängigkeiten nur GPLv3-kompatibel (MIT, Apache-2.0, BSD). |
| F13 | Verhalten bei abgelehnter OMG-Abfrage? | **Meldung + Text in die Zwischenablage** | ADR-0004 |
| F14 | `--request-file` (JSON)? | **Ja** | Neuer CLI-Parameter. Die Datei wird geprüft wie `--body-file` (lokal, Größe, UTF-8 strikt). Das JSON-Parsing ist ohne Fremdbibliothek geplant, siehe Phase 3. |
| F15 | Exit-Codes bei Erfolg? | **0 = Outlook classic, 1 = EML-Fallback**, Fehler ab 10 | ADR-0004 |
| F16 | Druckername? | **Abhängig von der Sprache:** „PDF an Outlook“ (de) bzw. „PDF to Outlook“ (sonst) | Der Setup-Helfer wählt den Namen nach der System-UI-Sprache und schreibt den tatsächlichen Namen nach `HKLM\SOFTWARE\PrintToOutlook\HoldQueueName` (Installationsdaten, keine Richtlinie). Agent und Deinstallation lesen ihn dort. |
| F17 | Vorgabeempfänger für den Druckpfad? | **Ja, per Richtlinie** (in F16 mitbeantwortet) | `PrinterDefaultTo` / `PrinterDefaultCc` in ADMX, standardmäßig leer |

## Neue offene Punkte

| ID | Frage | Wann nötig |
|---|---|---|
| F18 | ARM64 wurde unter „Sonderfälle“ nicht gewählt. Gibt es derzeit keine ARM64-Geräte? Das ARM64-MSI wird laut Vorgabe trotzdem gebaut, aber nur getestet, wenn eine ARM64-VM verfügbar ist. | Phase 5 |
