# ADR-0004: Outlook-Anbindung und Kein-Versand-Garantie

- **Status:** Vorgeschlagen
- **Datum:** 2026-12-15 (vereinfacht: nur Klartext, kein EML-Fallback)

> **[ungetestet]** heißt, dass es nicht geprüft wurde. **[dok.]** heißt, dass es laut Microsoft-Dokumentation so ist, aber nicht getestet wurde.

## Klassisches Outlook über COM (Late Binding)

- `Type.GetTypeFromProgID("Outlook.Application")` + `Activator.CreateInstance`. Es gibt keine Interop-Assembly. Outlook läuft Out-of-Process, die Bitness spielt also keine Rolle.
- **Alle COM-Aufrufe laufen über eine einzige kleine Klasse** mit einer festen Liste erlaubter Member: `CreateItem`, `To`, `CC`, `Subject`, `Attachments`, `Add`, `Display`, `HTMLBody`, `Session`, `Accounts`, `Count`, `Item`, `DisplayName`, `SendUsingAccount`. **`Send` steht nicht auf der Liste**, und jeder andere Name löst eine Ausnahme aus. Abgesichert wird das durch zwei Tests: einen Fake-COM-Test, der nie ein `Send` sieht, und einen Test des Listeninhalts.
- **Reihenfolge:** `CreateItem(0)` → `To`/`CC` → `Subject` → `Attachments.Add` (private Kopie) → optional `SendUsingAccount` → `Display(false)` → `HTMLBody` lesen und den **HTML-escapten Klartext** (Zeilenumbrüche werden zu `<br>`) nach dem `<body…>`-Tag vor der Signatur einsetzen.
- **Empfänger nur über die Setter `To`/`CC`.** Die `Recipients`-Collection ist vollständig durch den Object Model Guard geschützt ([dok.](https://learn.microsoft.com/office/vba/outlook/how-to/security/protected-properties-and-methods)).

## Object Model Guard – wird nicht umgangen

- Nicht vertrauenswürdige Out-of-Process-Aufrufer lösen Sicherheitsabfragen aus, wenn das Windows-Sicherheitscenter keinen Virenschutz mit Status „Gut“ meldet oder eine GPO es erzwingt ([dok.](https://learn.microsoft.com/office/vba/outlook/how-to/security/security-behavior-of-the-outlook-object-model)).
- Betroffen ist bei uns nur das **Lesen von `HTMLBody`**, das nötig ist, um den Text vor die Signatur zu setzen. Lehnt der Benutzer ab, ist der Entwurf mit Anhang offen, aber ohne Text. Dann zeigen wir eine Meldung und legen den Text in die Zwischenablage (F13).

## Zuverlässigkeit

- Bei „Outlook beschäftigt“ wiederholt ein OLE-`IMessageFilter` den Aufruf. Ein Gesamt-Timeout (Standard 60 s) beendet den Prozess mit Meldung und Exit-Code, hängen bleibt nichts. Der Agent startet für jede Mail einen eigenen Prozess (`--job`), damit ein Hänger ihn nicht blockiert.
- Bei erhöhtem Token (Admin) oder nicht-interaktiver Sitzung bricht das Programm mit eigenem Exit-Code ab, weil COM zu einem nicht erhöhten Outlook dann scheitert **[ungetestet]**.

## Kein klassisches Outlook oder neues Outlook aktiv

- Erkennung **[ungetestet]**:
  - Ist `Outlook.Application` mit existierender `OUTLOOK.EXE` registriert?
  - Ist `HKCU\Software\Microsoft\Office\16.0\Outlook\Preferences\UseNewOutlook = 1` gesetzt?
- Dann erscheint die **klare Meldung** (de/en): „Für diese Funktion wird das klassische Outlook benötigt.“ Dazu gibt es einen eigenen Exit-Code. **Kein EML-Fallback** (Entscheidung zur Vereinfachung, abweichend von der ursprünglichen Vorgabe). Graph-Entwürfe bleiben eine mögliche spätere Erweiterung.

## Exit-Codes

`0` = Entwurf angezeigt. Fehler ab `10`, die Liste folgt in Phase 3.

## Kein Netzwerk

Es gibt kein SMTP, keinen HTTP-Client und keine Update-Prüfung. `System.Net.Mail.MailAddress` dient nur als Parser.
