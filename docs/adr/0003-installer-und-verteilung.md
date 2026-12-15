# ADR-0003: Installer und Verteilung – WiX-MSI mit eigenem Setup-Helfer

- **Status:** Vorgeschlagen
- **Datum:** 2026-12-15

## Kontext

Gefordert sind eine stille Installation (`msiexec /i … /qn`), die Verteilung als Intune-Win32-App und per GPO-Softwareverteilung sowie eine saubere Deinstallation (Drucker, Port, Autostart, Dateien).

## Entscheidung

### MSI mit WiX Toolset, gepinnt als `dotnet tool`

- Ein MSI pro Architektur: **x64** und **ARM64**. Ein x86-MSI gibt es nur bei Bedarf (F6). Per-Machine, `MajorUpgrade`, feste `UpgradeCode`.
- **Lizenz:** WiX v4/v5 steht unter MS-RL. Ab WiX v6 gilt zusätzlich die „Open Source Maintenance Fee“-EULA von FireGiant für Organisationen mit Umsatz **[zu prüfen in Phase 5]**. Ich pinne die Version, die lizenzrechtlich passt, und dokumentiere das in der Abhängigkeitsliste.
- **Keine WiX-Custom-Action-DLLs** (z. B. `WixQuietExec`, `util:` mit CA-Binaries) im MSI. Die FSF stuft MS-RL als **inkompatibel mit der GPL** ein, und das Repository steht unter GPLv3 (F12). Zudem gilt: weniger Fremdcode, der als SYSTEM läuft.

### Drucker und Port: eigener Setup-Helfer statt PowerShell oder VBScript

- `PrintToOutlook.Setup.exe` (C#, `net48`, mitsigniert) mit fest verdrahteten Verben `install-printers` und `remove-printers`. Er nutzt `AddPrinter`, `XcvData("AddPort")`, `SetPrinter(PRINTER_CONTROL_PAUSE)` und `DeletePrinter`.
- Aufruf als **deferred Custom Action, `Impersonate="no"`**, mit **festen Argumenten**. Keine MSI-Property und keine Benutzereingabe fließt in die Kommandozeile.
- Begründung gegen PowerShell: Constrained Language Mode bzw. AppLocker können PrintManagement-Cmdlets blockieren, und das Ergebnis ist schwerer zu testen. Begründung gegen VBScript (`prnport.vbs`): VBScript wird aus Windows entfernt.
- **Druckername nach Sprache (F16):** „PDF an Outlook“, wenn die System-UI-Sprache Deutsch ist, sonst „PDF to Outlook“. Die Render-Warteschlange heißt sprachneutral „PrintToOutlook (Render)“. Die tatsächlich angelegten Namen schreibt der Helfer nach `HKLM\SOFTWARE\PrintToOutlook` (`HoldQueueName`, `RenderQueueName`, nur für Admins schreibbar). Agent und Deinstallation lesen sie von dort, damit ein späterer Sprachwechsel nichts verwaist.
- Das MSI prüft vorab, ob der Treiber „Microsoft Print To PDF“ vorhanden ist. Fehlt er (Feature entfernt), bricht es mit einer verständlichen Meldung ab. **Den Treiber nachzuinstallieren ist nicht Aufgabe des MSI.**

### Agent-Autostart: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run`

- Der Eintrag startet `"C:\Program Files\PrintToOutlook\PrintToOutlook.exe" --agent` bei jeder interaktiven Anmeldung, auf RDS also in jeder Sitzung. Die Deinstallation entfernt ihn rückstandsfrei.
- Alternativen: Eine geplante Aufgabe bei Anmeldung ist komplexer und bietet keinen Vorteil. Active Setup läuft nur einmal pro Benutzer und ist damit ungeeignet.
- In RemoteApp-Sitzungen ist der Start des Run-Schlüssels **[ungetestet → H11]**.

### Aufräum-Aufgabe (F7)

- Eine geplante Aufgabe `PrintToOutlook Cleanup` als **LOCAL SERVICE** mit `ProcessTokenSidType=Unrestricted`, also mit eigener SID `NT TASK\PrintToOutlook Cleanup`. Sie läuft z. B. stündlich und startet `PrintToOutlook.exe --purge-stale`. Dieser Modus hat **feste Logik ohne Eingaben**: Er löscht Aufträge der Halte-Warteschlange, die älter als `StaleMinutes` sind, und liest keine Inhalte.
- Nur diese Task-SID erhält „Dokumente verwalten“ auf der Halte-Warteschlange. Machbarkeit prüft Spike-Test T9 **[ungetestet]**.

### Optionales Feature „Senden an“ (F10)

- Windows kennt **keinen maschinenweiten „Senden an“-Ordner**. Er liegt pro Benutzer unter `%APPDATA%\Microsoft\Windows\SendTo`, und ein per-Machine-MSI kann ihn nicht sauber für alle Benutzer befüllen und wieder entfernen **[ungetestet]**.
- **Umsetzung deshalb als Explorer-Kontextmenü** für PDF-Dateien: `HKLM\SOFTWARE\Classes\SystemFileAssociations\.pdf\shell\PrintToOutlook` mit dem statischen Befehl `"…\PrintToOutlook.exe" --attach "%1"`. Für den Benutzer ist es derselbe Arbeitsschritt (Rechtsklick → „PDF an Outlook“), und die Deinstallation entfernt den Eintrag rückstandsfrei. Unter Windows 11 erscheint der Eintrag erst unter „Weitere Optionen anzeigen“ **[ungetestet]**.
- Feature standardmäßig aus, aktivierbar per `ADDLOCAL=SendTo`.

### Ereignisprotokoll

- Die Quelle `PrintToOutlook` im Protokoll *Application* wird als reine Registry-Authoring angelegt (Message-DLL: `EventLogMessages.dll` des .NET Framework). Eine Custom Action ist dafür nicht nötig.

### Deinstallation – was entfernt wird und was nicht

| Entfernt durch MSI | Nicht durch MSI entfernbar |
|---|---|
| Programmdateien, Run-Eintrag, Ereignisquelle, beide Warteschlangen, Port, ggf. Aufräum-Aufgabe (F7) | Restdateien im `%TEMP%` einzelner Benutzer (per-user). Diese räumt der Agent beim nächsten Start nach X Minuten auf. Nach der Deinstallation bleiben sie bis zur normalen Temp-Bereinigung liegen. |
| Angehaltene Aufträge der Halte-Warteschlange (werden mit der Warteschlange gelöscht) | Richtlinien unter `HKLM\SOFTWARE\Policies\PrintToOutlook` gehören der GPO bzw. Intune, nicht dem MSI |

### Verteilung

- **Intune Win32:** `install.cmd` (`msiexec /i PrintToOutlook-x64.msi /qn /norestart /l*v "%ProgramData%\PrintToOutlook\install.log"`), `uninstall.cmd` und als Erkennungsregel der MSI-Produktcode. Die Architektur-Zuordnung (x64 oder ARM64) läuft über Anforderungsregeln. Details folgen in `docs/deployment-intune.md` (Phase 5).
- **GPO:** Softwareinstallation, Computerkonfiguration, „Zugewiesen“. Richtlinien kommen per ADMX/ADML.

### Signierung (Vorbereitung)

- Das Build-Skript signiert EXE und MSI per `signtool`. Zertifikat-Thumbprint bzw. -Quelle und Timestamp-URL kommen aus Parametern oder Umgebungsvariablen, **nichts davon liegt im Repository**.
- Für AppLocker und WDAC genügt dann eine Publisher-Regel. Die Regeln dokumentiere ich in Phase 5/6. Zertifikatsquelle laut F9: **interne PKI**, signiert per Thumbprint aus dem Zertifikatsspeicher des Build-Rechners. AppLocker und WDAC sind derzeit nicht im Einsatz, die Regeln werden trotzdem dokumentiert.
