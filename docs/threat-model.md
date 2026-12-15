# Threat Model (STRIDE) – schlanke Fassung

Bezieht sich auf [architecture.md](architecture.md) und [ADR-0001](adr/0001-druckpfad-port-und-uebergabe.md) (Variante C). Aussagen über Windows- bzw. Outlook-Verhalten sind **[ungetestet]**, solange der Spike sie nicht belegt.

## Was geschützt wird

1. **Dokumentinhalte und Mail-Daten**: Kein anderer Benutzer sieht sie, und sie stehen in keinem Log.
2. **Kontrolle über den Versand**: Gesendet wird nur, wenn der Benutzer selbst auf „Senden“ klickt.
3. **Systemintegrität**: kein fremder Code im Spooler, keine Rechteausweitung.
4. **Anmeldeinformationen**: keine NTLM-Lecks über eingeschleuste Inhalte.

## Vertrauensgrenzen

| Grenze | Von → nach |
|---|---|
| TB1 | Aufrufendes Programm bzw. Explorer → CLI (Argumente, Dateien) |
| TB2 | Spooler → Agent (Druckaufträge, RDS: mehrere Benutzer) |
| TB3 | CLI → Outlook (COM) |
| TB4 | Installer (SYSTEM) → Systemkonfiguration |

## STRIDE

| Grenze | STRIDE | Bedrohung | Gegenmaßnahme |
|---|---|---|---|
| TB1 | T | Datei wird zwischen Prüfung und Anhängen ausgetauscht | Prüfen und Kopieren über dasselbe gesperrte Handle. Outlook bekommt nur die private Kopie. |
| TB1 | T | Pfad-Tricks (Symlink, Junction, ADS, Gerätepfade, `..`) | Kanonisieren, umleitende Reparse-Points und ADS ablehnen, UNC nur per Richtlinie |
| TB1 | T | HTML- bzw. Skript-Injektion über den Text | **Nur Klartext**, immer HTML-escaped. Es gibt keinen HTML-Modus. |
| TB1 | I | NTLM-Leck über `<img src="\\server\…">` | Unmöglich, weil kein HTML angenommen wird |
| TB1 | I | Betreff und Empfänger landen in Kommandozeilen-Audits bzw. EDR-Logs | Restrisiko. `--body-file` empfehlen, der Text steht dann nicht in der Kommandozeile. |
| TB1 | D | Riesige Dateien, zu viele Anhänge | Grenzwerte, die vor dem Lesen geprüft werden |
| TB1 | E | DLL-Planting aus dem Arbeitsverzeichnis des Fachprogramms | `SetDefaultDllDirectories(SYSTEM32)`, Installation unter `Program Files` |
| TB1 | E | Shell-Injektion | Kein `cmd`/`powershell`. Der Agent startet nur die eigene EXE mit einem selbst erzeugten Pfad. |
| TB2 | S/I | Benutzer B liest die Aufträge von Benutzer A | **Spooler-ACL**: nur der Besitzer darf lesen (H3, **muss der Spike belegen**) |
| TB2 | T | B löscht die Aufträge von A | Spooler-ACL (H3) |
| TB2 | I | B sieht Dokumentnamen von A in der Warteschlange | Windows-Standard. Der Agent verarbeitet in Sekunden. Akzeptiert. |
| TB2 | D | Die Warteschlange wird versehentlich fortgesetzt, Aufträge gehen nach `NUL:` verloren | Der Agent prüft „angehalten“ und schreibt sonst eine Warnung ins Ereignisprotokoll. Keine Vertraulichkeitsverletzung. |
| TB2 | E | Fremder Code im Spooler | Nicht vorhanden: nur Inbox-Treiber und Inbox-Port |
| TB3 | T | Ungewollter Versand | Feste Member-Liste ohne `Send`, abgesichert durch zwei Tests |
| TB3 | – | Object Model Guard umgehen | Wird nicht umgangen. Abfragen sind bei Virenschutz-Status „nicht gut“ möglich. |
| TB3 | D | Outlook hängt (modaler Dialog) | Timeout, Prozessende, Agent startet je Mail einen neuen Prozess |
| TB3 | E | Programm läuft erhöht, Outlook nicht | Erkennen und abbrechen |
| TB4 | E | Installer führt Fremdeingaben als SYSTEM aus | Eigener Helfer mit festen Argumenten, kein Treiber-Download, signiert |

## Sicherheitsinvarianten (werden zu Tests)

1. Kein Codepfad ruft `Send` auf.
2. Angehängt wird nur der Inhalt aus dem geprüften Handle.
3. Logs enthalten nie Betreff, Empfänger, Text oder Dateinamen (auch nicht auf Debug-Level, das hält es einfach).
4. Keine ausgehenden Netzwerkverbindungen.

## Offene Risiken

| Risiko | Bewertung | Nächster Schritt |
|---|---|---|
| H2/H3 (eigener Auftrag lesbar, fremder nicht) unbelegt | **hoch**, tragend | Spike |
| WPP auf Win11-Clients verhindert den Druckpfad | **hoch** für Clients, keins für RDS | Spike T6. Rückfall: CLI + Rechtsklick. |
| OMG-Abfrage beim Text-Einsetzen | mittel (Komfort) | Testmatrix |
| Zwei Sitzungen desselben Benutzers → doppelter Entwurf | gering (Komfort) | Dokumentiert: eine Sitzung pro Benutzer |
| Kein Outlook classic → keine Funktion | mittel (Funktion) | Klare Meldung. Graph ggf. später. |
