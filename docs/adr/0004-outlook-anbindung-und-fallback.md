# ADR-0004: Outlook-Anbindung, Kein-Versand-Garantie und EML-Fallback

- **Status:** Vorgeschlagen
- **Datum:** 2026-12-15

> **[ungetestet]** heißt, dass es nicht geprüft wurde. **[dok.]** heißt, dass es laut Microsoft-Dokumentation so ist, aber nicht getestet wurde.

## 1. Klassisches Outlook über COM (Late Binding)

- Die Aktivierung läuft über `Type.GetTypeFromProgID("Outlook.Application")` + `Activator.CreateInstance`. Es wird keine Interop-Assembly verwendet. Outlook ist ein Out-of-Process-Singleton, ein laufendes Outlook wird also wiederverwendet und ein geschlossenes gestartet.
- **Eine einzige Engstelle (`OutlookGateway`):** Jeder COM-Zugriff geht über `Invoke(object target, string member, …)`. Diese Methode lässt **nur Membernamen aus einer festen Allowlist** zu: `CreateItem`, `To`, `CC`, `BCC`, `Subject`, `Attachments`, `Add`, `Display`, `HTMLBody`, `Session`, `Accounts`, `Count`, `Item`, `DisplayName`, `SendUsingAccount`. Andere Namen lösen eine Ausnahme aus, bevor COM überhaupt aufgerufen wird. `dynamic` wird im Projekt nicht verwendet.
- **`Send` ist damit strukturell ausgeschlossen.** In Phase 3 sichern das drei Tests ab:
  1. Ein Fake-COM-Objekt (`IReflect`/IDispatch-Attrappe) protokolliert alle Aufrufe. Getestet wird, dass bei allen Szenarien nie `Send` aufgerufen wird und `Display` der letzte strukturelle Aufruf vor dem Body-Einsetzen ist.
  2. Ein Test prüft, dass die Allowlist `Send`, `SendKeys`, `Execute`, `SaveAs`, `Recipients` und `PropertyAccessor` nicht enthält.
  3. Ein Test durchsucht die kompilierten Assemblys nach String-Literalen, die mit `Send` beginnen. Erlaubt ist nur `SendUsingAccount`.
- **Reihenfolge:** `CreateItem(0)` → `To`/`CC` (nur Setter) → `Subject` → `Attachments.Add(pfad, 1 /*olByValue*/, Type.Missing, anzeigename)` → optional `SendUsingAccount` → `Display(false)` → `HTMLBody` lesen, Text nach dem `<body…>`-Tag vor der Signatur einsetzen, zurückschreiben.
- **Empfänger nur über die Setter `To`/`CC`**, nicht über die `Recipients`-Collection. Laut Microsoft sind *alle* Eigenschaften und Methoden von `Recipients` geschützt, bei `MailItem.To`/`CC` aber nur das **Lesen** ([dok.](https://learn.microsoft.com/office/vba/outlook/how-to/security/protected-properties-and-methods)). Die Auflösung der Adressen übernimmt Outlook beim Senden durch den Benutzer.

### Object Model Guard (OMG) – wird nicht umgangen

- Out-of-Process-Aufrufer werden vertraut, **wenn das Windows-Sicherheitscenter einen Virenschutz mit Status „Gut“ meldet** und keine abweichende Richtlinie gilt ([dok.](https://learn.microsoft.com/office/vba/outlook/how-to/security/security-behavior-of-the-outlook-object-model)). Andernfalls erscheinen Sicherheitsabfragen.
- **Folgen für unser Design** (alle [dok.], Verhalten selbst [ungetestet]):
  - **`MailItem.HTMLBody` lesen ist geschützt.** Der Text kann nur dann vor die Signatur gesetzt werden, wenn wir `HTMLBody` nach `Display()` lesen. Bei veraltetem oder deaktiviertem Virenschutz, bei der GPO „Immer warnen“ (`ObjectModelGuard=1`) oder bei Exchange-Sicherheitsformularen erscheint dann die Adressbuch-Warnung.
  - **Lehnt der Benutzer ab**, bekommen wir `MAPI_E_NOT_SUPPORTED`. Der Entwurf ist dann bereits angezeigt (mit Anhang und Signatur), aber ohne Text. **Beschlossen (F13):** verständliche Meldung, der (bereinigte) Text liegt in der Zwischenablage zum Einfügen. Die Signatur bleibt erhalten. Die Zwischenablage wird **nicht** automatisch geleert, weil der Benutzer den Text ja einfügen soll. Das ist im Threat Model als bewusste Entscheidung vermerkt.
  - `Account.SmtpAddress` ist geschützt. Für `SendUsingAccount` vergleichen wir deshalb zuerst mit `Account.DisplayName` (ungeschützt) und lesen `SmtpAddress` nur, wenn das nicht eindeutig ist.
- Ich empfehle **nicht**, `ObjectModelGuard=2` zu setzen. Das öffnet die Schnittstelle für jede Schadsoftware.

### Zuverlässigkeit: Outlook geschlossen, beschäftigt oder modal blockiert

- COM läuft in einem eigenen STA-Thread mit **OLE-`IMessageFilter`**: Bei `SERVERCALL_RETRYLATER` bzw. `RPC_E_CALL_REJECTED` wird mit Backoff wiederholt.
- Ein **Watchdog** begrenzt die Gesamtdauer (Standard 60 s inklusive Outlook-Start, per Richtlinie einstellbar). Läuft er ab, gibt die CLI eine Meldung und einen Exit-Code aus und **beendet den Prozess**, weil sich ein hängender COM-Aufruf nicht sauber abbrechen lässt. Der **Agent** startet für jede Mail deshalb einen eigenen Kindprozess (`PrintToOutlook.exe --request <manifest>`), damit ein Hänger den Agenten nicht blockiert.
- **Integritätsstufe:** Läuft die CLI erhöht (Admin-Token), Outlook aber nicht, scheitert die COM-Anbindung. Im ungünstigsten Fall startet ein zweites Outlook **[ungetestet]**. Die CLI erkennt deshalb ein erhöhtes Token und bricht mit einem eigenen Exit-Code ab.
- **Nicht-interaktive Sitzung** (Session 0, Dienstkonto): sofortiger Abbruch mit eigenem Exit-Code.

## 2. Erkennung von klassischem und neuem Outlook

Die Reihenfolge der Prüfung **[ungetestet]**:

1. Richtlinie `Mode`: `Auto` (Standard), `ClassicOnly` oder `EmlOnly`.
2. Prüfen, ob klassisches Outlook registriert ist: `HKCR\Outlook.Application\CLSID` → `HKCR\CLSID\{…}\LocalServer32` zeigt auf eine existierende `OUTLOOK.EXE`.
3. Prüfen, ob das neue Outlook aktiv ist: `HKCU\Software\Microsoft\Office\16.0\Outlook\Preferences\UseNewOutlook = 1` (Umschalter „Neues Outlook“). Dieser Wert ist meines Wissens nicht offiziell dokumentiert. Der Spike bzw. Phase 3 prüft ihn.
4. Ist das klassische Outlook nicht nutzbar → EML-Fallback (sofern nicht `ClassicOnly`). Ist auch dieser nicht möglich (kein Handler für `.eml`) → verständliche Meldung und eigener Exit-Code.

## 3. EML-Fallback

- Eine **eigene, minimale MIME-Erzeugung** (RFC 5322/2045/2047/2231) statt MimeKit. MimeKit zieht BouncyCastle nach sich, und wir brauchen nur einen engen Ausschnitt: `multipart/mixed`, HTML-Teil in Quoted-Printable, PDF-Anhänge in Base64, Betreff nach RFC 2047, Dateinamen nach RFC 2231 (Umlaute).
- Header: `X-Unsent: 1`, `MIME-Version`, `Date`, `To`, `Cc`, `Subject`. **Ohne `From`**, damit der Client das Standardkonto nimmt. CR/LF aus Fremdeingaben ist vorher entfernt bzw. kodiert (Header-Injection).
- Die Datei liegt unter `%TEMP%\PrintToOutlook\<GUID>\Entwurf.eml` und wird per `ShellExecute` (`UseShellExecute=true`, `FileName` = unser selbst erzeugter Pfad, **keine Argumente**) geöffnet. Löschen erst nach X Stunden, weil nicht erkennbar ist, wann der Client die Datei eingelesen hat.
- Ob das **neue Outlook** `X-Unsent: 1` als Entwurf öffnet oder nur lesend anzeigt, ist **[ungetestet]**. Ich teste es in Phase 3 und dokumentiere das Ergebnis ehrlich. Öffnet es nur lesend, braucht es eine Entscheidung zu Graph-Entwürfen (spätere Phase).

## 4. Exit-Codes (F15) und Auftragsdatei (F14)

- `0` = Entwurf in Outlook classic angezeigt, `1` = Entwurf per EML-Fallback geöffnet. Beides ist Erfolg. Fehler beginnen bei `10`. Die vollständige Liste folgt in Phase 3.
- `--request-file <datei.json>`: Empfänger, Betreff, Text, HTML-Flag und Anhänge in einer UTF-8-Datei statt auf der Kommandozeile, damit diese Daten nicht in Prozess-Audits bzw. EDR-Logs landen. Die Datei selbst wird geprüft wie `--body-file`. Das ist nicht mit anderen Inhaltsparametern kombinierbar. Geparst wird mit einem eigenen, strengen JSON-Leser für ein festes Schema, ohne Fremdbibliothek. Unbekannte Felder führen zu einem Fehler.

## 5. Kein Netzwerk

Ins Programm kommen kein SMTP, keine HTTP-Clients und keine Update-Prüfung. Prüfung in Phase 6: Die Referenzliste der Assemblys darf weder `System.Net.Http` noch `System.Net.Mail.SmtpClient` noch `WebRequest` nutzen. `System.Net.Mail.MailAddress` ist nur ein Parser (Analyse-Regel bzw. Test).
