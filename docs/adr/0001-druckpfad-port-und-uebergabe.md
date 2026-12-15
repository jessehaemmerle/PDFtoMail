# ADR-0001: Druckpfad – Port, Übergabe und Zuordnung zur Sitzung

- **Status:** Vorgeschlagen. Variante C ist als Spike-Ziel freigegeben (2026-12-15). Die endgültige Entscheidung fällt nach dem Spike.
- **Datum:** 2026-12-15
- **Betrifft:** Einstiegspunkt 2 („Virtueller Drucker *PDF an Outlook*“)

> Kennzeichnung in diesem Dokument:
> **[ungetestet]** heißt, dass das Verhalten weder von mir noch im Projekt auf Windows geprüft wurde.
> **[dok.]** heißt, dass die Microsoft-Dokumentation es so beschreibt (Link angegeben). Es ist dann ebenfalls noch nicht getestet.

## 1. Kontext

Ein Benutzer druckt aus einem beliebigen Programm. Am Ende soll **in seiner Desktop-Sitzung** ein Outlook-Entwurf mit dem PDF erscheinen. Die Randbedingungen:

- Es gibt keinen eigenen Treiber und keinen Kernel-Code. Bevorzugt wird der Inbox-Treiber **„Microsoft Print To PDF“** (im Folgenden MPTPDF).
- Zur Laufzeit gibt es keine SYSTEM-Dienste, sofern sie nicht zwingend begründet sind. Agent und CLI laufen als Standardbenutzer.
- RDS: Mehrere Benutzer drucken gleichzeitig auf demselben Host. Aufträge dürfen weder vertauscht noch überschrieben werden, und niemand darf fremde Aufträge lesen.
- Ein Print-Server scheidet aus (Session 0, siehe Auftrag).

Die eigentliche Schwierigkeit ist nicht die PDF-Erzeugung, sondern **die sichere Übergabe vom Spooler (SYSTEM, Session 0) an den richtigen Benutzer in der richtigen Sitzung**.

## 2. Betrachtete Varianten

### Variante A – localmon-Dateiport → geschützter Spool-Ordner → Agent

Drucker mit MPTPDF, lokaler Port `C:\ProgramData\PrintToOutlook\Spool\job.pdf`, ein Agent in der Sitzung holt die Datei ab.

**Analyse:**

1. **Fester Dateiname.** Ein localmon-Port ist ein statischer String, Platzhalter wie `%USERNAME%` oder eine Job-ID werden nicht expandiert **[ungetestet]**. Alle Aufträge aller Benutzer landen also in *derselben* Datei.
2. **Wer schreibt die Datei?** Seit den Fixes zu CVE-2020-1048 („PrintDemon“) und CVE-2020-1337 prüft der Spooler bei Dateiports den Zugriff im Kontext des Job-Besitzers bzw. impersoniert ihn **[ungetestet, genaues Verhalten je Build unklar]**. Beide möglichen Fälle sind problematisch:
   - **Fall „schreibt als SYSTEM“:** Der Ordner muss dann für Benutzer gesperrt sein, sonst liest jeder alles. Ohne Leserecht kommt aber auch der Agent nicht an die Datei. Man bräuchte also einen **privilegierten Broker-Dienst**, der Datei und Auftrag zuordnet. Das widerspricht „Least Privilege“.
   - **Fall „schreibt als Job-Besitzer“:** Alle Benutzer brauchen Schreibrecht im Ordner. Daraus folgt:
     - Ein zweiter Auftrag desselben Benutzers überschreibt den ersten, wenn der Agent noch nicht abgeholt hat (**Race**).
     - Gehört `job.pdf` noch Benutzer A, schlägt der Auftrag von B mit „Zugriff verweigert“ fehl. Die Warteschlange steht dann für **alle** (Head-of-Line-Blocking, **DoS**).
     - **Squatting:** B legt `job.pdf` vorab an und gibt sie für alle frei. Ein Drop-Box-ACL (Benutzer dürfen nur „Dateien erstellen“, CREATOR OWNER erhält Vollzugriff, zusätzlich ein `OWNER RIGHTS`-ACE gegen implizites WRITE_DAC) verhindert zwar das Mitlesen. Er verhindert aber nicht, dass B mit einer vorab angelegten Datei alle anderen blockiert.
3. **Zuordnung Datei → Auftrag** gelingt nur über das Timing (Benachrichtigung „Job fertig“, danach die Datei lesen). Zwischen dem Ende von Job N und dem Zugriff des Agenten kann der Spooler Job N+1 starten und die Datei mit `CREATE_ALWAYS` kürzen **[ungetestet]**. Eine Bindung zwischen Datei und Job-ID gibt es nicht.

**Ergebnis:** A erfüllt die drei Anforderungen „keine Race Condition“, „kein Mitlesen fremder Aufträge“ und „kein SYSTEM-Dienst“ **nicht gleichzeitig**. Für den Produktivbetrieb wird A nicht empfohlen. Der Spike misst A trotzdem mit (H9), weil das Ergebnis die Rückfallvariante bestimmt.

### Variante B – eigener Port-Monitor

Abgelehnt, weil A bzw. C die Anforderungen voraussichtlich erfüllen. Eine ausführliche Begründung mit Threat Model ist daher nicht nötig. Die Kurzbegründung:

- Ein Port-Monitor ist eine **DLL im Spooler-Prozess (SYSTEM)**. Jeder Parsing-Fehler darin wird zur lokalen Rechteausweitung. Genau diese Klasse („Spooler lädt Fremd-DLL“) haben PrintNightmare (CVE-2021-34527) und verwandte Lücken ausgenutzt.
- **Windows Protected Print Mode (WPP)** blockiert das Laden von Modulen, die nicht von Microsoft signiert sind, und erwähnt Port-Monitor-DLLs ausdrücklich als Angriffsvektor ([dok.](https://learn.microsoft.com/windows/modern-print/windows-protected-print-mode/more-information-on-windows-protected-print-mode-for-enterprises-and-developers)). Ein eigener Monitor hätte also keine Zukunft.
- Point-and-Print ist hier nicht relevant (alles lokal). Ein eigener Monitor würde aber dauerhaft Code in die privilegierteste Druckkomponente bringen.

### Variante C – Halte-Warteschlange + Re-Rendering in der Benutzersitzung (**empfohlen**)

Statt die fertige PDF-Datei über das Dateisystem weiterzureichen, **bleibt der Auftrag im Spooler**. Der Agent des Besitzers holt ihn dort über die Spooler-API ab und lässt ihn **in seinem eigenen Benutzerkontext** zu PDF rendern.

```
Anwendung ──Druck──▶ Warteschlange „PDF an Outlook“      (MPTPDF, Port NUL, dauerhaft ANGEHALTEN)
                         │  Auftrag bleibt liegen, Spool-Format XPS (v4-Treiber)
                         │
Agent (Sitzung des      ─┤ 1. Änderungsbenachrichtigung: neuer Auftrag
Job-Besitzers)           │ 2. OpenPrinter("PDF an Outlook,Job N")  ← Spooler-ACL: nur Besitzer/Admins
                         │ 3. ReadPrinter → XPS-Bytes
                         ▼
                   Warteschlange „PrintToOutlook (Render)“  (MPTPDF)
                         │ 4. StartDocPrinter(pOutputFile = %TEMP%\PrintToOutlook\<GUID>\Name.pdf,
                         │                    pDatatype = "XPS_PASS") + WritePrinter
                         │    → PDF wird vom Spooler im Kontext des Benutzers geschrieben
                         ▼
                   5. SetJob(N, JOB_CONTROL_DELETE) auf der Halte-Warteschlange
                   6. PDF prüfen (%PDF-, Größe) → Mail-Modul (wie CLI)
```

**Warum das die Anforderungen erfüllt:**

| Anforderung | Wie C sie erfüllt |
|---|---|
| Kein eigener Treiber, kein Kernel-Code | Nur MPTPDF (Inbox, Microsoft-signiert) und der Inbox-Port `NUL` |
| Kein SYSTEM-Dienst zur Laufzeit | Der Agent läuft als Benutzer. Privilegien braucht nur der Installer (Warteschlangen anlegen). |
| Zuordnung Auftrag → Benutzer | Der Spooler setzt den Besitzer aus dem Token des Clients. **Die Autorisierung übernimmt die Job-ACL des Spoolers**: Ein Agent kann nur Aufträge öffnen und lesen, die seinem Benutzer gehören. Eigene ACL-Logik und ein gemeinsamer Ordner entfallen. **[ungetestet → H3]** |
| Zuordnung Benutzer → Sitzung | Eindeutig, wenn jeder Benutzer nur eine Sitzung pro Host hat (RDS-Standard „Benutzer auf eine Sitzung beschränken“). Bei mehreren Sitzungen desselben Benutzers verarbeitet genau ein Agent den Auftrag: Er sperrt ihn über ein Objekt in einem **privaten Namespace** (`CreatePrivateNamespace`, Boundary = Benutzer-SID), damit andere Benutzer die Sperre nicht vorab belegen können. → Offene Frage F2 |
| Parallele Aufträge ohne Überschreiben | Jeder Auftrag hat eine eindeutige Job-ID, jede Ausgabe einen eigenen GUID-Pfad. Überschreiben ist **konstruktionsbedingt ausgeschlossen**. |
| Temporäre Dateien im `%TEMP%` des Benutzers | Die PDF entsteht direkt dort. Anlegen, prüfen, anhängen und löschen geschieht durchgehend im Benutzerkontext. |
| Druckqualität | Identisch mit MPTPDF, weil derselbe Treiber und dieselbe Filter-Pipeline rendern |

**Nebeneffekte und Risiken von C:**

- **Zwei sichtbare Warteschlangen.** Die Render-Warteschlange erscheint in Druckdialogen. Druckt jemand direkt darauf, verhält sie sich wie „Microsoft Print to PDF“ mit Speichern-Dialog (Port `PORTPROMPT:`). Das ist harmlos, kann aber verwirren. Die Inbox-Warteschlange „Microsoft Print to PDF“ wird bewusst *nicht* verwendet, weil Admins sie oft entfernen.
- **Liegengebliebene Aufträge.** Läuft der Agent nicht, bleiben die Aufträge angehalten liegen. Beim Start arbeitet der Agent eigene Altaufträge ab bzw. verwirft sie nach X Minuten. Aufträge von Benutzern, die sich nicht mehr anmelden, bleiben liegen, und Spool-Dateien überleben einen Neustart. → Offene Frage F7 (Aufräum-Aufgabe mit minimalen Rechten oder Admin-Prozess).
- **Halte-Warteschlange wird fortgesetzt** (z. B. versehentlich durch einen Admin): Die Aufträge laufen dann nach `NUL` und sind verloren. Der Agent prüft deshalb beim Start und bei jeder Benachrichtigung den Status „angehalten“ und schreibt bei Abweichung ein Ereignis mit Warnstufe. Das Risiko betrifft nur die Verfügbarkeit, nicht die Vertraulichkeit.
- **Sichtbare Dokumentnamen.** In der Warteschlangenansicht sehen andere Benutzer desselben Hosts die Dokumentnamen fremder Aufträge (übliches Windows-Verhalten bei lokalen Warteschlangen) **[ungetestet → H8]**. Der Inhalt ist nicht sichtbar. Geringes Risiko, im Threat Model geführt.
- **Daten im Ruhezustand.** Bis zum Löschen liegt der Auftrag als Spool-Datei unter `%SystemRoot%\System32\spool\PRINTERS`, zugänglich nur für SYSTEM und Admins. Das gilt für jeden Druckauftrag.
- **API-Stabilität.** Es werden nur klassische winspool-Funktionen verwendet (`OpenPrinter`, `ReadPrinter`, `StartDocPrinter`, `WritePrinter`, `SetJob`, `FindFirstPrinterChangeNotification`). `StartXpsPrintJob` würde zwar einen Ausgabepfad akzeptieren, ist aber als *„not supported and may be altered or unavailable“* markiert ([dok.](https://learn.microsoft.com/windows/win32/api/xpsprint/nf-xpsprint-startxpsprintjob)) und wird darum **nicht** verwendet.
- **Kernrisiko:** `ReadPrinter` mit einem Job-Handle ist dokumentiert ([dok.](https://learn.microsoft.com/windows/win32/printdocs/readprinter), Format `Printername, Job xxxx`). Ob ein Standardbenutzer damit die Spool-Daten *seines* angehaltenen Auftrags vollständig als XPS bekommt, ist **[ungetestet]**. Das ist die tragende Hypothese H2.

### Variante D – Print Support App (PSA) / virtueller Drucker der „Modern Print“-Plattform

Unter Windows 11 können Print Support Apps einen virtuellen Drucker bereitstellen, der im Benutzerkontext läuft. Das wäre architektonisch die sauberste Lösung. Sie setzt aber eine MSIX/UWP-Paketierung voraus und ist auf **Windows 10 22H2 sowie Server 2019/2022 voraussichtlich nicht verfügbar** **[ungetestet]**. **Für jetzt abgelehnt.** Sie ist ein Kandidat, sobald Windows 10 und Server 2019/2022 nicht mehr unterstützt werden müssen oder WPP verpflichtend wird.

> **Update 2026-12-15 (F8):** WPP ist für die **Windows-11-Clients** geplant, nicht für die RDS-Hosts. Funktioniert C unter WPP nicht (H10, Spike T6), ist D der Kandidat **nur für diese Clients**. Bis dahin bleiben dort CLI und Variante E nutzbar.

### Variante E – kein Drucker: „Senden an → PDF an Outlook“

Der Benutzer druckt mit MPTPDF in eine Datei und wählt danach im Explorer „Senden an → PDF an Outlook“. Die Verknüpfung ruft die CLI auf. Dafür ist kein Eingriff in den Spooler nötig, und die Lösung kommt praktisch kostenlos mit der CLI. Nachteil: zwei Schritte. **Beschlossen (F10):** zusätzlicher Einstieg als MSI-Feature, standardmäßig aus. Gleichzeitig ist E die Rückfallebene für WPP-Clients.

## 3. Entscheidung (vorläufig)

**Variante C**, vorbehaltlich H1–H7 und H10 im Spike. Variante E kommt hinzu (F10). A und B werden nicht weiterverfolgt.

**Fallen H2 oder H3**, gibt es nach heutigem Kenntnisstand keinen Weg ohne privilegierte Komponente. In diesem Fall lege ich ein ADR-Update mit einer Broker-Variante vor: ein Dienst mit **virtuellem Dienstkonto** (`NT SERVICE\…`, nicht SYSTEM), der nur das Recht „Dokumente verwalten“ auf der Halte-Warteschlange hat und Aufträge über eine per Benutzer-SID abgesicherte Named Pipe an den Agenten übergibt. Grundlage dafür sind die Messdaten aus H9.

## 4. Hypothesen für den Spike (Phase 2)

| ID | Hypothese | Warum kritisch |
|---|---|---|
| H1 | Ein Standardbenutzer erhält Änderungsbenachrichtigungen (`FindFirstPrinterChangeNotification`, `PRINTER_CHANGE_JOB`) für eine lokale Warteschlange und sieht seine Aufträge mit Status, Besitzer und Seitenzahl. | Ereignisgesteuerter Agent, kein Polling |
| **H2** | Ein Standardbenutzer kann einen **eigenen** Auftrag einer **angehaltenen** MPTPDF-Warteschlange per `OpenPrinter(",Job N")` + `ReadPrinter` vollständig lesen. Die Daten sind ein XPS-Paket. | Tragende Annahme von C |
| **H3** | Benutzer B kann den Auftrag von Benutzer A weder lesen (`ReadPrinter`) noch löschen. `OpenPrinter` bzw. `ReadPrinter` schlägt mit „Zugriff verweigert“ fehl. | Sicherheitsgrenze von C |
| H4 | `StartDocPrinter` mit `pDatatype="XPS_PASS"` und `pOutputFile` im `%TEMP%` des Benutzers erzeugt auf einer MPTPDF-Warteschlange **ohne Dialog** ein korrektes PDF. Die Datei gehört dem Benutzer, Seitenformat und Inhalt stimmen. | Re-Rendering |
| H5 | Ein Standardbenutzer kann seinen eigenen Auftrag löschen (`SetJob … JOB_CONTROL_DELETE`). | Aufräumen |
| H6 | RDS: Zwei Benutzer drucken gleichzeitig je 20 Aufträge. Jeder erhält genau seine Aufträge, keiner geht verloren, keiner wird vertauscht. | Kernanforderung RDS |
| H7 | Derselbe Benutzer hat zwei Sitzungen: Genau eine Sitzung verarbeitet den Auftrag. | Verhalten bei F2 |
| H8 | Welche Job-Metadaten (Dokumentname, Besitzer) sieht ein fremder Benutzer? | Restrisiko Informationspreisgabe |
| H9 | Variante A zum Vergleich: Wer ist Besitzer einer per localmon-Dateiport geschriebenen Datei (SYSTEM oder Job-Besitzer)? Was passiert, wenn die Zieldatei existiert und einem anderen Benutzer gehört? | Rückfallentscheidung |
| H10 | Lassen sich die Warteschlangen mit WPP (Win11 24H2+/Server 2025) überhaupt anlegen, und funktionieren sie dort? | Zukunftsfestigkeit, F8 |
| H11 | Der Agent startet über `HKLM\…\Run` in Vollbild-Desktop- und in **RemoteApp**-Sitzungen. | Autostart, F11 |

Ablauf, Befehle und Entscheidungsregeln: [docs/spike/phase2-spike.md](../spike/phase2-spike.md). Auf dem Entwicklungsrechner wird nichts installiert.
