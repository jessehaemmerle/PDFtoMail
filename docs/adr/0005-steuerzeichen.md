# ADR-0005: Steuerzeichen im Druckdokument (PDFMailer-kompatibel)

- **Status:** Entwurf. **Die genaue PDFMailer-Syntax fehlt noch** (siehe offene Frage F19).
- **Datum:** 2026-12-15

## Kontext

Heute drucken Programme auf den PDFMailer-Drucker. Wenn sie Empfänger, Betreff usw. mitgeben, geschieht das bei PDFMailer über **Steuerzeichen im gedruckten Dokument**: Text mit festen Markierungen, oft in winziger oder weißer Schrift. PDFMailer liest diese Steuerzeichen aus und entfernt sie aus dem PDF. So beschreiben es Sekundärquellen. Die Herstellerdokumentation konnte ich nicht abrufen, das ist **[ungeprüft]**.

Damit die Programme unverändert weiterlaufen, muss der Ersatz **dieselbe Syntax** verstehen.

## Entscheidung

Das Design ist unabhängig von der genauen Syntax:

1. **Text aus dem XPS lesen.** Der Auftrag liegt in Variante C ohnehin als XPS vor. Text steht dort in `<Glyphs UnicodeString="…">` der FixedPages. Gelesen wird mit `ZipArchive` + `XmlReader` (DTD verboten), ohne Fremdbibliothek, mit Größenlimits.
2. **Steuerzeichen erkennen.** Erkannt werden nur die von PDFMailer bekannten Schlüsselwörter (Empfänger, CC, BCC, Betreff, Text, Dateiname, sobald die Syntax bekannt ist). Unbekannte Schlüsselwörter werden ignoriert und auf Debug-Level gezählt, nicht inhaltlich geloggt.
3. **Steuerzeichen aus dem Dokument entfernen.** Die betroffenen `Glyphs`-Elemente werden **vor dem Rendern** aus dem XPS entfernt. Das ist ein Vorteil von Variante C: Wir rendern selbst und müssen kein fertiges PDF nachbearbeiten.
4. **Werte prüfen** wie in [architecture.md](../architecture.md) beschrieben. Bei Mehrfachangaben gilt: Empfänger werden gesammelt, beim Betreff gewinnt das erste Vorkommen.
5. **Keine Steuerzeichen gefunden:** Der Entwurf ist leer bis auf das PDF und eventuelle Vorgabeempfänger aus der Richtlinie.

## Risiken (**[ungetestet]**, werden im Spike geprüft)

- Die Umwandlung von GDI in XPS könnte Text **nicht** als `UnicodeString` ablegen, etwa weil Text als Grafik gedruckt wird, Schriften nur über Glyph-Indizes angesprochen werden oder ein Steuerzeichen auf mehrere `Glyphs` aufgeteilt ist. Der Spike prüft das mit echtem Druck aus dem Fachprogramm (T1, Schritt 4).
- Entfernt man ein `Glyphs`-Element, kann die Darstellung des restlichen Dokuments nicht leiden, weil `Glyphs` unabhängig positioniert sind. Bei Teil-Treffern in einem längeren Text-Run wird nur der Steuerzeichen-Teil entfernt, dabei können sich Glyph-Positionen (`Indices`) verschieben. Das muss getestet werden.
