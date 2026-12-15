# ADR-0002: Laufzeitumgebung – .NET Framework 4.8 statt .NET (self-contained)

- **Status:** Angenommen (F5: .NET 4.8 auf allen Server-2019-Hosts vorhanden)
- **Datum:** 2026-12-15

## Kontext

Ziel ist eine Lösung ohne zusätzliche Laufzeit-Installation auf Windows 10 22H2, Windows 11 23H2–25H2 und Windows Server 2019/2022/2025, jeweils x64 und ARM64. Die Anwendung ist klein: Validierung, MIME-Erzeugung, COM-Late-Binding an Outlook und Spooler-P/Invoke.

## Optionen

| Kriterium | .NET Framework 4.8 (`net48`) | .NET 10 LTS self-contained |
|---|---|---|
| Vorinstalliert | Windows 10 22H2, Windows 11, Server 2022/2025: ja. **Server 2019 bringt ab Werk 4.7.2 mit**, 4.8 kommt per Windows Update/WSUS **[ungetestet, zu verifizieren → F5]** | Nein, die Laufzeit wird mitgeliefert |
| **Sicherheitspatches der Laufzeit** | **Kommen über Windows Update** (Teil des OS-Servicings) | **Liegen bei uns:** Für jedes .NET-Sicherheitsupdate neu bauen, signieren und verteilen |
| Größe | Eine EXE mit wenigen 100 KB | ca. 70 MB pro Architektur, viele Dateien |
| AppLocker/WDAC | Eine signierte EXE. Die Framework-Assemblys sind von Microsoft signiert und vom OS erlaubt. | Viele DLLs müssen signiert oder per Regel erlaubt werden. Single-File entpackt native Teile ggf. nach `%TEMP%`, und Ausführung aus `%TEMP%` wird von AppLocker-Standardregeln blockiert **[ungetestet]**. |
| COM-Late-Binding (IDispatch) | Ausgereift (`Type.InvokeMember`, `dynamic`) | Unterstützt, aber Trimming und Single-File kollidieren mit COM-Interop |
| ARM64 | Native ARM64-Ausführung ab .NET Framework **4.8.1** (vorinstalliert auf Windows 11 ARM64) **[ungetestet]**. Mit 4.8 läuft es emuliert als x64. Outlook ist Out-of-Process, die Bitness spielt also keine Rolle. | Native ARM64 |
| Lebensdauer | Unterstützt, solange das jeweilige OS unterstützt wird | .NET 8 ist seit Nov. 2026 außer Support. .NET 10 LTS läuft bis Nov. 2028, danach ist eine Migration nötig. |
| Sprachfeatures | C# 7.3 offiziell. Neuere Syntax ist im SDK-Projekt nutzbar, sofern sie keine Laufzeitunterstützung braucht. | Aktuell |

## Entscheidung

**.NET Framework 4.8 (`net48`), AnyCPU ohne „Prefer 32-bit“.**

Ausschlaggebend ist die **Sicherheitspriorität**: Die Laufzeit wird über Windows Update gepatcht, nicht über unsere Release-Kette. Dazu kommen ein minimales Dateiset für AppLocker/WDAC und null zusätzliche Installation.

- **Server 2019 ohne 4.8:** Das MSI prüft per Launch-Condition `Release >= 528040` und bricht mit einer klaren Meldung ab. Falls 4.8 nicht flächendeckend garantiert ist, retargeten wir auf `net472`. Codeänderungen erwarte ich dafür nicht, weil kein 4.8-spezifisches API geplant ist (F5).
- **Lange Pfade:** Das App-Manifest erhält `longPathAware`, die AppContext-Schalter stehen auf modernes Pfad-Handling. Anhänge werden ohnehin vor `Attachments.Add` in einen kurzen privaten Temp-Pfad kopiert (siehe ADR-0004). Outlook selbst muss mit langen Pfaden also nie umgehen.
- **DLL-Planting:** Beim Start wird `SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32)` gesetzt. Die CLI wird aus fremden Arbeitsverzeichnissen aufgerufen.

## Konsequenzen

- Gebaut wird mit dem .NET SDK (SDK-Style-Projekt, `Microsoft.NETFramework.ReferenceAssemblies` gepinnt). Build und Tests laufen auf Windows (lokal oder in einem Windows-CI-Runner).
- x86 ist mit derselben AnyCPU-Binärdatei technisch möglich, bräuchte aber ein eigenes MSI. Nur Windows 10 gibt es als x86-Variante (F6).
