# Phase 2 – Spike (schlank)

**Ziel:** Vor dem Bau klären, ob der Druckpfad (Variante C, [ADR-0001](../adr/0001-druckpfad-port-und-uebergabe.md)) funktioniert und sicher ist. Der Code unter `spike/` ist Wegwerf-Code.

> ⚠️ **Nur auf Test-VMs ausführen** und vorher einen Snapshot anlegen. Auf dem Entwicklungsrechner wird nichts installiert.

## Was du brauchst

| VM | System | Tests |
|---|---|---|
| **VM-RDS** | Server 2022 oder 2025, Rolle Remotedesktop-Sitzungshost | T1, T2, T3 |
| **VM-CLIENT** | Windows 11 24H2 oder 25H2 | T1, dann T6 (WPP) |

Testkonten: `pto-u1`, `pto-u2` (Standardbenutzer, RDP erlaubt), `pto-admin` (lokaler Admin). Outlook ist nicht nötig.

## Vorbereitung (je VM)

1. Den Ordner `spike\` auf die VM kopieren, z. B. nach `C:\PTO-Spike-src\`, und `C:\PTO-Spike-src\build.cmd` ausführen. Kein SDK nötig.
2. Als pto-admin in einer erhöhten PowerShell:
   ```powershell
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\PTO-Spike-src\Setup-SpikeQueues.ps1
   ```
3. In jeder Testsitzung (normale PowerShell):
   ```powershell
   $P = 'C:\Program Files\PTO-Spike\SpoolProbe.exe'
   & $P whoami
   ```

Jeder Befehl protokolliert zusätzlich nach `%LOCALAPPDATA%\PTO-Spike\spike-log.csv`.

## T1 – Funktioniert es für einen Benutzer? (H1, H2, H4, H5)

Als pto-u1:

1. Aus Notepad eine Seite mit „Prüfung ÄÖÜäöüß €“ auf **PDF an Outlook (Spike)** drucken. **Erscheint ein Speichern-Dialog?** (Erwartung: nein)
2. Dann:
   ```powershell
   & $P list                                    # Job-ID ablesen
   & $P read <ID> $env:TEMP\t1.xps              # erwartet: OK, Anfang=504B…
   & $P render $env:TEMP\t1.xps $env:TEMP\t1.pdf
   Start-Process $env:TEMP\t1.pdf               # Inhalt ansehen
   & $P delete <ID>
   ```
3. Dasselbe mit einem Ausdruck aus **Edge** wiederholen.
4. **Steuerzeichen (H12):** Aus dem **echten Fachprogramm** einen Beleg mit PDFMailer-Steuerzeichen (Testdaten) auf **PDF an Outlook (Spike)** drucken. Dann `read` wie oben, und anschließend:
   ```powershell
   & $P inspect $env:TEMP\t1.xps "<ein Stück des Steuerzeichens, z. B. die Test-Mailadresse>"
   ```
   Erwartet: `Marker im Inhalt=JA`. Bei `NEIN` die XPS-Datei an mich schicken (nur Testdaten).

Falls `render` scheitert, nacheinander `--with-pages` und `--datatype RAW` anhängen und das Ergebnis notieren.

## T2 – Kann ein anderer Benutzer mitlesen? (H3) · VM-RDS

1. pto-u1 druckt eine Seite und lässt sie liegen.
2. pto-u2:
   ```powershell
   & $P list                                    # notieren: was ist von u1 sichtbar?
   & $P probe-foreign <ID von u1> --try-delete  # erwartet: zweimal DENIED
   ```

> 🛑 Erscheint **`!!! LESEN MOEGLICH !!!`** oder **`!!! LOESCHEN MOEGLICH !!!`**, ist Variante C gescheitert. Dann bitte sofort melden.

## T3 – Zwei Benutzer gleichzeitig (H6) · VM-RDS

1. In **beiden** Sitzungen: `& $P process --minutes 10 --probe-foreign`
2. In beiden Sitzungen gleichzeitig in einem zweiten Fenster: `& $P submit 20 --pages 3`
3. Am Ende zeigt `process` eine Zusammenfassung. **Erwartet je Benutzer:** `ok=20 fehler=0`. Alle Fremd-Proben haben `DENIED`, die Warteschlange ist leer (`& $P list`).

## T6 – Windows Protected Print Mode (H10) · VM-CLIENT

1. T1 ohne WPP durchführen. Danach `Remove-SpikeQueues.ps1` ausführen.
2. WPP per lokaler Gruppenrichtlinie einschalten (Drucker → „Windows-geschützten Druck konfigurieren“, Bezeichnung **[ungetestet]**) und neu starten.
3. `Setup-SpikeQueues.ps1` und T1 erneut ausführen. Notieren, **wo** es scheitert.

## Zurück an mich

- Die `spike-log.csv` jedes Testbenutzers
- Pro Test kurz: ✅ / ❌ und eine Zeile Beobachtung (bei T1 auch: Speichern-Dialog ja/nein, PDF in Ordnung?)

## Aufräumen

Als jeder Testbenutzer `& $P cleanup`, danach als Admin `Remove-SpikeQueues.ps1` ausführen oder den Snapshot zurücksetzen.

## Was danach passiert

| Ergebnis | Weiter mit |
|---|---|
| T1–T3 ✅ | Variante C bestätigt → Phase 3 |
| T2 ❌ | Variante C verworfen, neuer Vorschlag |
| T1 ❌ beim Lesen oder Rendern | Alternative prüfen, neuer Vorschlag |
| T1 Schritt 4 ❌ (Steuerzeichen nicht als Text lesbar) | Die XPS-Datei analysieren. Danach ist Übernahme ggf. nur über den Dokumentnamen möglich, neuer Vorschlag. |
| T6 ❌ | Win11-Clients nutzen CLI + Rechtsklick. Den Drucker gibt es dort vorerst nicht, RDS-Hosts sind nicht betroffen. |
