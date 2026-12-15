# PrintToOutlook

Ein bewusst einfach gehaltenes Windows-Werkzeug, das ein PDF an eine **neue, ungesendete Outlook-Mail** anhängt und diese **nur anzeigt**. Empfänger, Betreff und Text lassen sich optional vorbefüllen. Gesendet wird ausschließlich vom Benutzer selbst.

Es gibt zwei Einstiegspunkte:

1. **Kommandozeile** für Fachprogramme:
   `PrintToOutlook.exe --to … --subject … --body-file … --attach …`
2. **Virtueller Drucker „PDF an Outlook“**: aus jedem Programm drucken, danach öffnet sich der Outlook-Entwurf mit dem PDF.
3. **Rechtsklick auf eine PDF-Datei** → „PDF an Outlook“.

Voraussetzung ist das klassische Outlook. Der Mailtext ist Klartext.

## Projektstand

**Phase 2: Spike** (Variante C freigegeben). Es gibt noch keinen Produktivcode. Der Wegwerf-Code liegt unter [`spike/`](spike/), die Testanleitung für die VMs unter [docs/spike/phase2-spike.md](docs/spike/phase2-spike.md).

| Dokument | Inhalt |
|---|---|
| [docs/adr/0001-druckpfad-port-und-uebergabe.md](docs/adr/0001-druckpfad-port-und-uebergabe.md) | Port/Übergabe: Variante A, B, C (empfohlen), D, E sowie Spike-Hypothesen |
| [docs/adr/0002-laufzeitumgebung.md](docs/adr/0002-laufzeitumgebung.md) | .NET Framework 4.8 vs. .NET self-contained |
| [docs/adr/0003-installer-und-verteilung.md](docs/adr/0003-installer-und-verteilung.md) | WiX-MSI, Setup-Helfer, Autostart, Intune/GPO, Signierung |
| [docs/adr/0004-outlook-anbindung-und-fallback.md](docs/adr/0004-outlook-anbindung-und-fallback.md) | COM-Late-Binding, Kein-Versand-Garantie, Object Model Guard |
| [docs/architecture.md](docs/architecture.md) | Komponenten- und Ablaufdiagramme, Projektstruktur, Richtlinien- und Validierungsentwurf |
| [docs/threat-model.md](docs/threat-model.md) | STRIDE je Vertrauensgrenze, Invarianten, offene Risiken |
| [docs/open-questions.md](docs/open-questions.md) | Entscheidungen: was im Umfang ist und was bewusst gestrichen wurde |
| [docs/spike/phase2-spike.md](docs/spike/phase2-spike.md) | Spike-Anleitung für die Test-VMs (Phase 2) |

Kennzeichnung in allen Dokumenten: **[ungetestet]** = Windows- bzw. Outlook-Verhalten, das noch nicht praktisch geprüft wurde. **[dok.]** = laut Microsoft-Dokumentation so, aber ebenfalls nicht getestet.

## Lizenz

GPLv3, siehe [LICENSE](LICENSE) (siehe offene Frage F12).
