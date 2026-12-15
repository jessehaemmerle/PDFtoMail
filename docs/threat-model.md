# Threat Model (STRIDE)

Bezieht sich auf [architecture.md](architecture.md), [ADR-0001](adr/0001-druckpfad-port-und-uebergabe.md) (Variante C) und [ADR-0005](adr/0005-steuerzeichen.md) (Steuerzeichen). Aussagen über Windows- bzw. Outlook-Verhalten sind **[ungetestet]**, solange der Spike sie nicht belegt.

## Was geschützt wird

1. **Dokumentinhalte und Mail-Daten**: Kein anderer Benutzer sieht sie, und sie stehen in keinem Log.
2. **Kontrolle über den Versand**: Gesendet wird nur, wenn der Benutzer selbst auf „Senden“ klickt.
3. **Systemintegrität**: kein fremder Code im Spooler, keine Rechteausweitung.
4. **Anmeldeinformationen**: keine NTLM-Lecks über eingeschleuste Inhalte.

## Vertrauensgrenzen

| Grenze | Von → nach |
|---|---|
| TB1 | Dokumentinhalt (evtl. mit Kundendaten) → Steuerzeichen → Mail-Felder |
| TB2 | Spooler → Agent (Druckaufträge, RDS: mehrere Benutzer) |
| TB3 | Agent → Mail-Prozess → Outlook (COM) |
| TB4 | Installer (SYSTEM) → Systemkonfiguration |

## STRIDE

| Grenze | STRIDE | Bedrohung | Gegenmaßnahme |
|---|---|---|---|
| TB1 | T | Eingeschleuste Steuerzeichen in Kundendaten (z. B. ein Kundenname, der wie ein Empfänger-Steuerzeichen aussieht) leiten die Mail an eine fremde Adresse um | Der Benutzer **sieht** den Entwurf und sendet selbst. Empfänger werden nur aus der exakten Steuerzeichen-Syntax übernommen. Restrisiko, das PDFMailer genauso hat. |
| TB1 | T | Header- bzw. HTML-Injektion über Betreff oder Text | Steuerzeichen und CR/LF entfernen, Text immer HTML-escaped (nur Klartext) |
| TB1 | I | NTLM-Leck über eingeschleustes HTML | Unmöglich, weil kein HTML übernommen wird |
| TB1 | D | Riesige Aufträge, extrem viele Steuerzeichen bzw. Empfänger | Limits für Auftragsgröße, Anzahl der Empfänger und Textlänge. `XmlReader` ohne DTD. |
| TB2 | S/I | Benutzer B liest die Aufträge von Benutzer A | **Spooler-ACL**: nur der Besitzer darf lesen (H3, **muss der Spike belegen**) |
| TB2 | T | B löscht die Aufträge von A | Spooler-ACL (H3) |
| TB2 | I | B sieht Dokumentnamen von A in der Warteschlange | Windows-Standard. Der Agent verarbeitet in Sekunden. Akzeptiert. |
| TB2 | D | Die Warteschlange wird versehentlich fortgesetzt, Aufträge gehen nach `NUL:` verloren | Der Agent prüft „angehalten“ und schreibt sonst eine Warnung ins Ereignisprotokoll |
| TB2 | E | Fremder Code im Spooler | Nicht vorhanden: nur Inbox-Treiber und Inbox-Port |
| TB3 | T | Ungewollter Versand | Feste Member-Liste ohne `Send`, abgesichert durch zwei Tests |
| TB3 | T/I | Manipulation der Übergabe Agent → Mail-Prozess | Übergeben wird nur ein selbst angelegter GUID-Ordner im `%TEMP%` des Benutzers. Der Mail-Prozess prüft alle Werte erneut. Kein `cmd`/`powershell`. |
| TB3 | – | Object Model Guard umgehen | Wird nicht umgangen. Abfragen sind bei Virenschutz-Status „nicht gut“ möglich. |
| TB3 | D | Outlook hängt (modaler Dialog) | Timeout, Prozessende. Der Agent bleibt unberührt. |
| TB3 | E | DLL-Planting | `SetDefaultDllDirectories(SYSTEM32)`, Installation unter `Program Files` |
| TB4 | E | Installer führt Fremdeingaben als SYSTEM aus | Eigener Helfer mit festen Argumenten, kein Treiber-Download, signiert |

## Sicherheitsinvarianten (werden zu Tests)

1. Kein Codepfad ruft `Send` auf.
2. Steuerzeichen-Werte werden immer geprüft und escaped, bevor sie Outlook erreichen.
3. Logs enthalten nie Betreff, Empfänger, Text oder Dokumentnamen.
4. Keine ausgehenden Netzwerkverbindungen.

## Offene Risiken

| Risiko | Bewertung | Nächster Schritt |
|---|---|---|
| H2/H3 (eigener Auftrag lesbar, fremder nicht) unbelegt | **hoch**, tragend | Spike |
| Steuerzeichen nicht als Text im XPS (H12) | **hoch** für die Übernahme von Empfänger und Betreff | Spike T1 mit dem echten Fachprogramm |
| WPP auf Win11-Clients verhindert den Druckpfad | **hoch** für Clients, keins für RDS | Spike T6 |
| OMG-Abfrage beim Text-Einsetzen | mittel (Komfort) | Testmatrix |
| Zwei Sitzungen desselben Benutzers → doppelter Entwurf | gering (Komfort) | Dokumentiert: eine Sitzung pro Benutzer |
| Kein Outlook classic → keine Funktion | mittel (Funktion) | Klare Meldung |
