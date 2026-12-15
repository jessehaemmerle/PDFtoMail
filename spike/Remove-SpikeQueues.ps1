#Requires -RunAsAdministrator
<#
  WEGWERF-SPIKE (Phase 2): entfernt alles, was Setup-SpikeQueues.ps1 angelegt hat.
  Vorher die Protokolle sichern: %LOCALAPPDATA%\PTO-Spike\spike-log.csv jedes Testbenutzers.
#>
$ErrorActionPreference = 'Stop'
$StateKey = 'HKLM:\SOFTWARE\PTO-Spike'

foreach ($name in 'PDF an Outlook (Spike)', 'PTO Render (Spike)') {
    if (Get-Printer -Name $name -ErrorAction SilentlyContinue) { Remove-Printer -Name $name; Write-Host "'$name' entfernt." }
}
if ((Test-Path $StateKey) -and (Get-ItemProperty -Path $StateKey -Name 'CreatedNulPort' -ErrorAction SilentlyContinue)) {
    if (-not (Get-Printer | Where-Object { $_.PortName -eq 'NUL:' })) {
        try { Remove-PrinterPort -Name 'NUL:'; Write-Host "Port 'NUL:' entfernt." }
        catch { Write-Warning "Port 'NUL:' konnte nicht entfernt werden ($_)." }
    }
}
if (Test-Path $StateKey) { Remove-Item -Path $StateKey -Recurse -Force }
$dir = Join-Path $env:ProgramFiles 'PTO-Spike'
if (Test-Path $dir) { Remove-Item -Path $dir -Recurse -Force; Write-Host "'$dir' entfernt." }
Write-Host 'Fertig.'
