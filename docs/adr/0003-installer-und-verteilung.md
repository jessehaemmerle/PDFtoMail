# ADR-0003: Installer und Verteilung

- **Status:** Vorgeschlagen
- **Datum:** 2026-12-15 (vereinfacht)

## Entscheidung

- **Ein MSI pro Architektur** (x64, ARM64), gebaut mit WiX (Version gepinnt). Per-Machine, mit `MajorUpgrade`.
  - Kein x86-MSI.
  - Keine WiX-Custom-Action-DLLs: WiX steht unter MS-RL, und die FSF stuft MS-RL als inkompatibel mit der GPL ein, unter der das Repository steht.
  - Lizenz der gewählten WiX-Version in Phase 5 prüfen (ab v6 gilt zusätzlich die OSMF-EULA).
- **Drucker anlegen und entfernen** übernimmt ein kleiner eigener Helfer, `PrintToOutlook.Setup.exe install|uninstall`.
  - Er wird als deferred Custom Action mit festen Argumenten gestartet (keine PowerShell, kein VBScript).
  - Er legt den Port `NUL:` (falls nicht vorhanden) sowie die Warteschlangen „PDF an Outlook“ (angehalten) und „PrintToOutlook (Render)“ an.
  - Bricht ab, wenn der Treiber „Microsoft Print To PDF“ fehlt.
- **Agent-Autostart:** Eintrag in `HKLM\…\Run` mit `PrintToOutlook.exe --agent`. Er startet in jeder Sitzung, auch auf RDS.
- **Rechtsklick „PDF an Outlook“:** ein Kontextmenü-Eintrag für `.pdf` unter `HKLM\SOFTWARE\Classes\SystemFileAssociations\.pdf\shell\PrintToOutlook`. Unter Windows 11 erscheint er erst unter „Weitere Optionen“ **[ungetestet]**.
- **Ereignisprotokoll:** Die Quelle `PrintToOutlook` wird per Registry-Eintrag angelegt.
- **Deinstallation** entfernt Dateien, Run-Eintrag, Kontextmenü, Ereignisquelle, beide Warteschlangen (mit allen Aufträgen) und den Port, falls wir ihn angelegt haben. Temp-Reste einzelner Benutzer bleiben bis zur normalen Temp-Bereinigung liegen.
- **Verteilung:**
  - Intune Win32 mit `install.cmd` / `uninstall.cmd` und dem MSI-Produktcode als Erkennungsregel
  - GPO-Softwareverteilung (Computer, „Zugewiesen“)
  - Richtlinien per ADMX/ADML (de-DE, en-US)
- **Signierung:** Das Build-Skript signiert EXEs und MSI per Zertifikats-Thumbprint aus der **internen PKI**. Im Repository liegen keine Zertifikate. AppLocker- und WDAC-Regeln werden kurz dokumentiert, auch wenn beides derzeit nicht im Einsatz ist.
