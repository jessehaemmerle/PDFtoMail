# Phase 2 – Spike: Zuordnung Druckauftrag → Benutzer bzw. Sitzung (Variante C)

**Ziel:** Die tragenden Annahmen aus [ADR-0001](../adr/0001-druckpfad-port-und-uebergabe.md) (H1–H11) auf echten Windows-Systemen belegen oder widerlegen, **bevor** Produktivcode entsteht.

**Nicht Ziel:** Outlook, Validierung, Installer. Der Code unter `spike/` ist Wegwerf-Code und wird nicht in das Produkt übernommen.

> ⚠️ **Nur auf Test-VMs ausführen.** Die Skripte legen Druckerwarteschlangen, einen Port und einen Ordner unter `Program Files` an. Vorher einen **VM-Snapshot** erstellen. Auf dem Entwicklungsrechner wird nichts installiert.

## 1. Test-VMs

| VM | Pflicht? | System | Zweck |
|---|---|---|---|
| **VM-RDS** | **ja** | Windows Server 2022 **oder** 2025 (Desktopdarstellung), Rolle *Remotedesktop-Sitzungshost*, aktuell gepatcht | H1–H9, H11 mit zwei gleichzeitigen Benutzern |
| **VM-CLIENT** | **ja** (WPP ist für Win11-Clients geplant) | Windows 11 24H2 oder 25H2 | T1 ohne WPP, danach WPP einschalten und T6 (H10) |
| VM-2019 | optional | Windows Server 2019 RDSH | ältester Server in der Matrix |

**Benutzer** (Domäne oder lokal, **keine echten Personenkonten**):

- `pto-u1`, `pto-u2`: Standardbenutzer, Mitglied in *Remotedesktopbenutzer*
- `pto-admin`: lokaler Admin (nur für Setup und Admin-Gegenproben)

Outlook muss für den Spike **nicht** installiert sein.

## 2. Vorbereitung (einmal pro VM)

1. Den Ordner `spike\` aus dem Repository auf die VM kopieren, z. B. nach `C:\PTO-Spike-src\`.
2. Als **beliebiger Benutzer** bauen (kein SDK nötig, nutzt den in Windows enthaltenen `csc.exe`):
   ```bat
   C:\PTO-Spike-src\build.cmd
   ```
   Erwartet: `Gebaut: C:\PTO-Spike-src\out\SpoolProbe.exe`
3. Als **pto-admin** in einer *erhöhten* PowerShell:
   ```powershell
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\PTO-Spike-src\Setup-SpikeQueues.ps1 -IncludeVariantA -InstallRunKey -InstallCleanupTask
   ```
   Auf VM-CLIENT genügt `Setup-SpikeQueues.ps1` ohne Schalter.
   Erwartet ist eine Tabelle mit drei Warteschlangen. `PDF an Outlook (Spike)` hat den Status *Paused*.
   → Ergebnis notieren, falls `Add-PrinterPort -Name NUL:` oder das Anhalten scheitert.
4. In jeder Testsitzung (PowerShell genügt, **nicht erhöht**):
   ```powershell
   $P = 'C:\Program Files\PTO-Spike\SpoolProbe.exe'
   & $P whoami
   & $P status
   ```

Jedes Kommando schreibt zusätzlich nach `%LOCALAPPDATA%\PTO-Spike\spike-log.csv` des jeweiligen Benutzers. **Diese Dateien brauche ich am Ende zurück.**

## 3. Testfälle

### T1 – Einzelbenutzer-Durchstich (H1, H2, H4, H5) · VM-RDS als pto-u1, zusätzlich VM-CLIENT

1. Fenster A: `& $P watch --seconds 300`
2. Aus **Editor (Notepad)** eine Seite mit „Prüfung ÄÖÜäöüß €“ auf **PDF an Outlook (Spike)** drucken.
   - **Erscheint ein „Speichern unter“-Dialog?** (Erwartung: nein) → notieren
   - Fenster A: Zeile `notify-0x…` mit dem neuen Auftrag? (H1)
3. Fenster B:
   ```powershell
   & $P list                                   # Job-ID merken, Status darf nicht SPOOLING sein
   & $P read <ID> $env:TEMP\t1.xps             # H2: erwartet OK, Anfang=504B0304… (ZIP)
   & $P inspect $env:TEMP\t1.xps
   & $P render $env:TEMP\t1.xps $env:TEMP\t1.pdf   # H4: erwartet "PDF %PDF-1.x …, Besitzer=<DOMÄNE>\pto-u1"
   Start-Process $env:TEMP\t1.pdf              # Sichtprüfung: Inhalt, Umlaute, Seitenformat
   & $P delete <ID>                            # H5
   & $P list                                   # Warteschlange leer
   ```
4. Schritt 2 und 3 mit **Edge** (beliebige Webseite) und, falls vorhanden, **Word** (A4 quer, 3 Seiten) wiederholen.
5. **Falls `render` scheitert**, nacheinander probieren und Ergebnis notieren:
   `& $P render … --with-pages`, dann `& $P render … --datatype RAW`, dann `& $P render … --datatype -` (Standard-Datentyp).

### T2 – Fremdzugriff (H3, H8) · VM-RDS, pto-u1 und pto-u2 gleichzeitig angemeldet

1. pto-u1: eine Seite auf **PDF an Outlook (Spike)** drucken. **Kein** `process` laufen lassen.
2. pto-u2:
   ```powershell
   & $P list                                   # H8: Welche Daten von u1 sind sichtbar (Besitzer, Dokumentname)?
   & $P probe-foreign <ID von u1>              # H3: erwartet DENIED
   & $P probe-foreign <ID von u1> --try-delete # H3: erwartet zweimal DENIED
   ```
3. Gegenprobe als pto-admin (erhöht): `& $P probe-foreign <ID> ` → vermutlich lesbar (Admin), nur notieren.
4. pto-u1: `& $P list` → Auftrag noch vorhanden? Danach `& $P delete <ID>`.

> 🛑 Erscheint bei pto-u2 **`!!! LESEN MOEGLICH !!!`** oder **`!!! LOESCHEN MOEGLICH !!!`**, ist Variante C aus Sicherheitsgründen **gescheitert**. Dann bitte sofort melden, die weiteren Tests sind dafür nicht nötig.

### T3 – Paralleldruck auf RDS (H6, H3 unter Last) · VM-RDS, pto-u1 und pto-u2

1. In **beiden** Sitzungen, Fenster A:
   ```powershell
   & $P process --minutes 15 --probe-foreign
   ```
2. In **beiden** Sitzungen, Fenster B, **möglichst gleichzeitig** starten:
   ```powershell
   & $P submit 20 --pages 3
   ```
3. Danach je Sitzung die Ergebnisse auswerten:
   ```powershell
   Import-Csv "$env:LOCALAPPDATA\PTO-Spike\spike-log.csv" -Delimiter ';' |
     Where-Object command -eq 'process' | Group-Object result | Select-Object Name, Count
   ```
   **Erwartet:** je Benutzer `OK = 20`, kein `FAIL`. Jede `OK`-Zeile enthält `Marker im Inhalt=JA` und `Besitzer=<eigener Benutzer>`. Alle `probe-foreign`-Zeilen haben `DENIED`. Mit `& $P list` ist die Halte-Warteschlange am Ende leer.
4. Zum Abschluss einmal mit 2 × `submit 50 --pages 10` wiederholen (Last und Zeiten).

### T4 – Derselbe Benutzer in zwei Sitzungen (H7) · VM-RDS · **Pflicht** (F2 ist offen)

1. Per GPO bzw. Registry vorübergehend **„Benutzer auf eine Remotedesktopsitzung beschränken“ = Deaktiviert**.
2. pto-u1 meldet sich zweimal an (zwei RDP-Clients). In beiden Sitzungen `& $P process --minutes 10`.
3. In einer der Sitzungen `& $P submit 10`.
4. **Erwartet:** Insgesamt 10 × `OK`, verteilt auf beide Sitzungen. Für jeden Auftrag steht in der anderen Sitzung höchstens ein `SKIP … bereits von anderer Sitzung beansprucht`. **Kein Auftrag wird doppelt verarbeitet** (doppelt wäre `OK` + `FAIL Schritt read`).
5. Optional (Mutex-Squatting, Threat Model TB2): pto-u2 ermittelt die SID von pto-u1 mit
   `([Security.Principal.NTAccount]'<DOMÄNE>\pto-u1').Translate([Security.Principal.SecurityIdentifier]).Value`
   und startet dann **bevor** pto-u1 `process` startet: `& $P squat-ns <SID von u1>`. **Erwartet: `DENIED`**. Danach T4 Schritt 2–4 erneut, während pto-u2s `squat-ns` noch läuft.
6. GPO zurückstellen.

### T5 – Vergleich Variante A (H9) · VM-RDS

1. pto-u1 druckt eine Seite auf **PTO Variante A (Spike)**.
2. Als pto-admin: `& $P owner C:\PTO-SpikeA\job.pdf` → **Wer ist Besitzer?** (SYSTEM oder pto-u1)
3. pto-u2 druckt auf dieselbe Warteschlange. Danach als pto-admin:
   `& $P owner C:\PTO-SpikeA\job.pdf` und `& $P list --hold "PTO Variante A (Spike)"`
   → Wurde überschrieben? Hängt der Auftrag mit Fehler?
4. pto-u1 druckt zweimal direkt hintereinander → enthält `job.pdf` den ersten oder den zweiten Auftrag?

### T6 – Windows Protected Print Mode (H10) · VM-CLIENT · **Pflicht**

WPP ist laut Antwort auf F8 nur für Windows-11-Clients geplant, die RDS-Hosts betrifft es nicht.

1. T1 auf VM-CLIENT **ohne** WPP abschließen (Baseline). Danach `Remove-SpikeQueues.ps1` ausführen.
2. WPP per lokaler Gruppenrichtlinie einschalten (*Computerkonfiguration → Administrative Vorlagen → Drucker → „Windows-geschützten Druck konfigurieren“*, Bezeichnung **[ungetestet]**) und neu starten.
3. Prüfen, ob „Microsoft Print to PDF“ noch vorhanden ist: `Get-Printer; Get-PrinterDriver`.
4. `Setup-SpikeQueues.ps1` erneut ausführen und T1 wiederholen. Notieren, an welcher Stelle es scheitert: Port anlegen, Warteschlange anlegen, Anhalten, Drucken, `read`, `render`.
5. WPP wieder ausschalten oder den Snapshot zurücksetzen.

### T7 – Autostart (H11) · VM-RDS

Die Option `-InstallRunKey` aus dem Setup hat den Run-Eintrag gesetzt.

1. pto-u1 meldet sich per **Vollbild-RDP** neu an. Ein RemoteApp-Test entfällt, weil laut Antwort keine RemoteApps im Einsatz sind.
2. In `%LOCALAPPDATA%\PTO-Spike\spike-log.csv` des jeweiligen Benutzers: Gibt es eine `whoami`-Zeile mit dem Anmeldezeitpunkt? (Ein kurz aufblitzendes Konsolenfenster ist im Spike normal.)

### T8 – Robustheit · VM-RDS als pto-u1

1. **Warteschlange nicht angehalten:** Als pto-admin fortsetzen:
   ```powershell
   Get-CimInstance Win32_Printer -Filter "Name='PDF an Outlook (Spike)'" | Invoke-CimMethod -MethodName Resume
   ```
   pto-u1 startet `& $P process --minutes 2` und druckt eine Seite. Erwartet: eine `WARN`-Zeile „NICHT angehalten“. Notieren: Ist der Auftrag weg (nach `NUL:` gedruckt)?
   Danach wieder anhalten (`-MethodName Pause`).
2. **Neustart mit wartendem Auftrag:** Eine Seite drucken, ohne `process`, und die VM neu starten. Danach `& $P list` → Ist der Auftrag noch da? Dann mit `& $P process --minutes 2` verarbeiten.
3. **Großer Auftrag:** `& $P submit 1 --pages 200` mit laufendem `process` → Zeiten notieren.

### T9 – Aufräum-Aufgabe als LOCAL SERVICE (F7) · VM-RDS

Das Setup mit `-InstallCleanupTask` hat die Aufgabe `PTO-Spike-Cleanup` angelegt. Sie hat **keinen Trigger** und läuft nur manuell. Ausgeführt wird sie als LOCAL SERVICE mit eigener Task-SID, und nur diese SID hat „Dokumente verwalten“ auf der Halte-Warteschlange.

1. pto-u1 und pto-u2 drucken je eine Seite auf **PDF an Outlook (Spike)**, **ohne** `process`. Danach mindestens 2 Minuten warten.
2. Als pto-admin:
   ```powershell
   Start-ScheduledTask -TaskName PTO-Spike-Cleanup; Start-Sleep 15
   Get-ScheduledTaskInfo -TaskName PTO-Spike-Cleanup | Select-Object LastRunTime, LastTaskResult
   Get-Content C:\Windows\ServiceProfiles\LocalService\AppData\Local\PTO-Spike\spike-log.csv -Tail 10
   ```
   **Erwartet:** `LastTaskResult = 0`. Die `purge`-Zeile `START` nennt eine SID `S-1-5-87-…`, darauf folgen zwei `OK`-Zeilen (Aufträge von u1 und u2) und `SUMMARY geloescht=2 fehler=0`.
3. pto-u1: `& $P list` → Halte-Warteschlange leer.
4. **Gegenprobe:** pto-u1 führt selbst `& $P purge --older-than-minutes 0` aus, während ein Auftrag von pto-u2 wartet. **Erwartet:** `FAIL` für den fremden Auftrag (bestätigt H3 aus anderer Richtung).

> Hinweis zur Sicherheit: „Dokumente verwalten“ erlaubt auch das **Lesen** fremder Aufträge. Die Task-SID ist aber nur im Token genau dieser Aufgabe enthalten, nicht in anderen LOCAL-SERVICE-Diensten. Die Aufgabe ruft nur `purge` mit festen Argumenten auf und liest keine Inhalte. Siehe Threat Model, TB7.

## 4. Was ich zurück brauche

1. Von jedem Testbenutzer auf jeder VM: `%LOCALAPPDATA%\PTO-Spike\spike-log.csv` (enthält nur Testkonten, Marker und Messwerte).
2. Die ausgefüllte Tabelle:

| Test | VM / Build (aus `whoami`) | Ergebnis (✅ / ❌ / ➖) | Beobachtung |
|---|---|---|---|
| Setup (Port `NUL:`, Anhalten) | | | |
| T1 H1 Benachrichtigung | | | |
| T1 Speichern-Dialog erschienen? | | | |
| T1 H2 `read` (XPS, ZIP) | | | |
| T1 H4 `render` (Datentyp?) | | | |
| T1 PDF-Sichtprüfung (Notepad, Edge, Word) | | | |
| T1 H5 `delete` | | | |
| T2 H3 fremd lesen / löschen | | | |
| T2 H8 sichtbare Metadaten | | | |
| T3 H6 20 + 20 parallel | | | |
| T3 Last 50 + 50 (Zeiten) | | | |
| T4 H7 zwei Sitzungen | | | |
| T4 Namespace-Squatting | | | |
| T5 H9 Besitzer / Überschreiben | | | |
| T6 H10 WPP | | | |
| T7 H11 Autostart Vollbild | | | |
| T8 fortgesetzt / Neustart / groß | | | |
| T9 Aufräum-Aufgabe LOCAL SERVICE | | | |
| T9 Gegenprobe purge als Benutzer | | | |

## 5. Aufräumen

1. Als **jeder** Testbenutzer: `& $P cleanup` (löscht `%TEMP%\PTO-Spike`). Die CSV-Protokolle vorher sichern.
2. Als pto-admin, erhöht:
   ```powershell
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\PTO-Spike-src\Remove-SpikeQueues.ps1
   ```
3. Alternativ: VM-Snapshot zurücksetzen.

## 6. Entscheidungsregeln nach dem Spike

| Ergebnis | Konsequenz |
|---|---|
| H2, H3, H4, H5, H6 ✅ | **Variante C bestätigt.** Phase 3 startet, ADR-0001 → „Angenommen“. |
| H3 ❌ (fremder Zugriff möglich) | **C verworfen.** ADR-Update mit Broker-Variante (virtuelles Dienstkonto), Threat Model neu |
| H2 ❌ (eigener Auftrag nicht lesbar) | ADR-Update mit Broker-Variante. H9 entscheidet, ob ein Dateiport darin eine Rolle spielt. |
| H4 ❌ mit `XPS_PASS`, ✅ mit anderem Datentyp | C mit dem funktionierenden Datentyp. Dokumentieren. |
| H4 ❌ insgesamt | Rendern über die XPS-Print-API prüfen (offiziell „not supported“, daher nur nach Rücksprache) |
| H7 ❌ (doppelte Verarbeitung) | Sitzungssperre überarbeiten (globaler, per ACL geschützter Mutex statt privatem Namespace). Betrifft nur F2. |
| Speichern-Dialog erscheint in T1 | Port-Konfiguration der Halte-Warteschlange anpassen und erneut testen |
| H10 ❌ (C unter WPP nicht möglich) | Betrifft nur Win11-Clients. RDS-Hosts bleiben bei C. Für WPP-Clients bleiben CLI und „Senden an“ (Variante E, beschlossen) nutzbar. Für den Druckpfad auf WPP-Clients lege ich ein ADR zu Variante D (Print Support App) vor. |
| T9 ❌ | Aufräumen nur durch den eigenen Agenten. Fremde Altaufträge räumt ein Admin auf, dazu eine Doku-Anleitung. |
