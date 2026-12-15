#Requires -RunAsAdministrator
<#
  WEGWERF-SPIKE (Phase 2): entfernt alles, was Setup-SpikeQueues.ps1 angelegt hat.
  Vorher die Protokolle sichern: %LOCALAPPDATA%\PTO-Spike\spike-log.csv jedes Testbenutzers.
  Die Protokolle und %TEMP%\PTO-Spike der Benutzer werden NICHT geloescht
  (dafuer als jeweiliger Benutzer: SpoolProbe.exe cleanup).
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'

$StateKey   = 'HKLM:\SOFTWARE\PTO-Spike'
$InstallDir = Join-Path $env:ProgramFiles 'PTO-Spike'

foreach ($name in 'PDF an Outlook (Spike)', 'PTO Render (Spike)', 'PTO Variante A (Spike)') {
    if (Get-Printer -Name $name -ErrorAction SilentlyContinue) {
        Remove-Printer -Name $name
        Write-Host "Warteschlange '$name' entfernt (inkl. aller Auftraege)."
    }
}

if (Test-Path $StateKey) {
    $state = Get-ItemProperty -Path $StateKey
    foreach ($p in $state.PSObject.Properties | Where-Object { $_.Name -like 'CreatedPort_*' }) {
        $port = [string]$p.Value
        $inUse = Get-Printer | Where-Object { $_.PortName -eq $port }
        if ($inUse) {
            Write-Warning "Port '$port' wird noch verwendet und bleibt bestehen."
        } elseif (Get-PrinterPort -Name $port -ErrorAction SilentlyContinue) {
            try { Remove-PrinterPort -Name $port; Write-Host "Port '$port' entfernt." }
            catch { Write-Warning "Port '$port' konnte nicht entfernt werden ($_). Ggf. nach Neustart des Spoolers erneut ausfuehren." }
        }
    }
    if ($state.PSObject.Properties.Name -contains 'VariantA' -and (Test-Path 'C:\PTO-SpikeA')) {
        Remove-Item -Path 'C:\PTO-SpikeA' -Recurse -Force
        Write-Host "Ordner C:\PTO-SpikeA entfernt."
    }
    Remove-Item -Path $StateKey -Recurse -Force
}

if (Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -Name 'PTO-Spike' -ErrorAction SilentlyContinue) {
    Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -Name 'PTO-Spike'
    Write-Host "Run-Eintrag 'PTO-Spike' entfernt."
}

if (Get-ScheduledTask -TaskName 'PTO-Spike-Cleanup' -ErrorAction SilentlyContinue) {
    Unregister-ScheduledTask -TaskName 'PTO-Spike-Cleanup' -Confirm:$false
    Write-Host "Geplante Aufgabe 'PTO-Spike-Cleanup' entfernt."
}

if (Test-Path $InstallDir) {
    Remove-Item -Path $InstallDir -Recurse -Force
    Write-Host "'$InstallDir' entfernt."
}
Write-Host 'Fertig.'
