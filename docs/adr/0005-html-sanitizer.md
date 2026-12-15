# ADR-0005: HTML-Text (`--html`) – eigener, strenger Sanitizer

- **Status:** Angenommen (Antwort auf F4: „einfaches HTML“)
- **Datum:** 2026-12-15

## Kontext

Fachprogramme sollen einfach formatierte Texte liefern können (Absätze, Fettdruck, Listen, Tabellen, Links). Fremdes HTML in `HTMLBody` birgt mehrere Risiken: Skripte (Outlook führt sie nicht aus, aber Weiterleitungen und andere Clients könnten es), Phishing-Links, Tracking und vor allem **externe Ressourcen**. Ein `<img src="\\server\x">` oder CSS-`url()` löst beim Rendern eine NTLM-Authentifizierung aus und leakt Hashes (Threat Model TB1).

## Optionen

| Option | Bewertung |
|---|---|
| HtmlSanitizer + AngleSharp (MIT) | Ausgereift, toleriert „schmutziges“ HTML. Bringt aber zwei Abhängigkeiten mit großem Parser in den Prozess und hat eine breite Konfiguration, die man leicht falsch setzt. |
| **Eigener strenger Sanitizer** | Kleiner, vollständig testbarer Code. Er funktioniert nur, weil wir „einfaches HTML“ verlangen dürfen. |

## Entscheidung

**Eigener Sanitizer nach dem Prinzip „parsen, verwerfen, neu erzeugen“.** Die Eingabe wird nie durchgereicht. Wir erzeugen die Ausgabe aus einem eigenen Baum, Textknoten werden dabei immer escaped.

- **Tokenizer** für einen engen HTML-Teil: Start- und End-Tags, Attribute mit `"`/`'`, Text, benannte Entities aus einer kleinen Liste (`&amp; &lt; &gt; &quot; &apos; &nbsp;`) und numerische Entities.
- **Abgelehnt (die gesamte Eingabe ist ungültig → Exit-Code):** Kommentare, `<!DOCTYPE>`, `<![CDATA[`, Processing Instructions, unbekannte Entities, falsch verschachtelte bzw. nicht geschlossene Elemente (außer bei Void-Elementen), Steuerzeichen, Überschreitung von Größe oder Tiefe.
- **Erlaubte Elemente:** `p br b strong i em u ul ol li table thead tbody tr th td a span div h1–h4 hr`
- **Erlaubte Attribute:** nur `href` an `<a>`. Das Schema muss `https:` oder `mailto:` sein, geprüft nach Entity-Dekodierung und Entfernen von Whitespace und Steuerzeichen. Kein `style`, keine `class`, kein `on*`, kein `src`.
- **Unbekannte, aber harmlose Elemente** (z. B. `<font>`): Der Tag wird entfernt, der Text bleibt erhalten. **Gefährliche Elemente** (`script style iframe object embed img link meta base form input svg math`): Das Element wird **mit Inhalt** entfernt.
- **Void-Elemente** `br hr` dürfen als `<br>` oder `<br/>` geschrieben sein.
- Ausgabe: wohlgeformtes HTML-Fragment. Es wird nach dem `<body…>`-Tag vor der Signatur eingesetzt (ADR-0004).
- **Richtlinie `AllowHtmlBody`:** Standard 1 (erlaubt, weil die Fachprogramme es brauchen). Bei 0 wird `--html` mit eigenem Exit-Code abgelehnt. Per HKCU lässt sich das nur verschärfen.

## Tests (Phase 3)

- Positivfälle mit erwarteter Ausgabe (Golden Files), Umlaute, Entities
- Negativ- bzw. Angriffsfälle aus den bekannten XSS-Testsammlungen, sinngemäß nachgebaut: `javascript:` mit Entity- bzw. Tab-Verschleierung, `on*`-Varianten, `<img src=\\…>`, CSS-`url()`, verschachtelte Kommentare, `<scr<script>ipt>`, Unicode-Steuerzeichen
- Eigenschaftstest: Für jede Ausgabe gilt, dass sie erneut sanitiert unverändert bleibt (Idempotenz) und keine Zeichenfolgen `<script`, ` on…=`, `src=` oder `url(` enthält.
