# spike/ – Wegwerf-Code für Phase 2

**Kein Produktivcode.** Nur auf Test-VMs ausführen. Die Anleitung steht in [docs/spike/phase2-spike.md](../docs/spike/phase2-spike.md).

| Datei | Zweck |
|---|---|
| `SpoolProbe.cs` | Messprogramm (C# 5, .NET Framework 4.x): Aufträge auflisten, beobachten, lesen, rendern, löschen, Fremdzugriff prüfen, Last erzeugen |
| `build.cmd` | Baut `out\SpoolProbe.exe` mit dem in Windows enthaltenen `csc.exe` |
| `Setup-SpikeQueues.ps1` | (Admin, Test-VM) legt die Spike-Warteschlangen an |
| `Remove-SpikeQueues.ps1` | (Admin, Test-VM) entfernt alles wieder |
