# PrintToOutlook

Ersatz für den **PDFMailer-Drucker**. Man druckt aus einem beliebigen Programm auf den Drucker **„PDF an Outlook“**, und es öffnet sich ein **ungesendeter Outlook-Entwurf** mit dem Dokument als PDF-Anhang. Gesendet wird ausschließlich vom Benutzer selbst.

Bringt das druckende Programm **Steuerzeichen** im Dokument mit (Empfänger, Betreff usw., kompatibel zu PDFMailer), werden sie in den Entwurf übernommen und aus dem PDF entfernt. Ohne Steuerzeichen bleibt die Mail leer, nur das PDF ist angehängt.

Voraussetzung ist das klassische Outlook (Microsoft 365 Apps). Der Mailtext ist Klartext.

## Projektstand

**Phase 2: Spike.** Es gibt noch keinen Produktivcode. Der Wegwerf-Code liegt unter [`spike/`](spike/), die Testanleitung unter [docs/spike/phase2-spike.md](docs/spike/phase2-spike.md).

| Dokument | Inhalt |
|---|---|
| [docs/adr/0001-druckpfad-port-und-uebergabe.md](docs/adr/0001-druckpfad-port-und-uebergabe.md) | Wie das PDF sicher in die richtige Sitzung kommt (Variante C) |
| [docs/adr/0002-laufzeitumgebung.md](docs/adr/0002-laufzeitumgebung.md) | .NET Framework 4.8 |
| [docs/adr/0003-installer-und-verteilung.md](docs/adr/0003-installer-und-verteilung.md) | MSI, Intune, GPO, Signierung |
| [docs/adr/0004-outlook-anbindung-und-fallback.md](docs/adr/0004-outlook-anbindung-und-fallback.md) | Outlook per COM, Kein-Versand-Garantie, Object Model Guard |
| [docs/adr/0005-steuerzeichen.md](docs/adr/0005-steuerzeichen.md) | Übernahme von Empfänger, Betreff usw. aus dem Dokument (PDFMailer-kompatibel) |
| [docs/architecture.md](docs/architecture.md) | Komponenten, Ablauf, Richtlinien |
| [docs/threat-model.md](docs/threat-model.md) | STRIDE, offene Risiken |
| [docs/open-questions.md](docs/open-questions.md) | Entscheidungen und offene Punkte |

Kennzeichnung: **[ungetestet]** = Windows- bzw. Outlook-Verhalten, das noch nicht praktisch geprüft wurde. **[dok.]** = laut Microsoft-Dokumentation so, aber ebenfalls nicht getestet.

## Lizenz

GPLv3, siehe [LICENSE](LICENSE).
