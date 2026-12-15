#Requires -RunAsAdministrator
<#
  WEGWERF-SPIKE (Phase 2) - NUR AUF TEST-VMs AUSFUEHREN.

  Legt an:
    - Warteschlange "PDF an Outlook (Spike)"  (Microsoft Print To PDF, Port NUL:, ANGEHALTEN)
    - Warteschlange "PTO Render (Spike)"      (Microsoft Print To PDF, Port PORTPROMPT:)
    - C:\Program Files\PTO-Spike\SpoolProbe.exe (Kopie aus .\out)
  Rueckgaengig: Remove-SpikeQueues.ps1
#>
$ErrorActionPreference = 'Stop'

$Driver     = 'Microsoft Print To PDF'
$HoldName   = 'PDF an Outlook (Spike)'
$RenderName = 'PTO Render (Spike)'
$HoldPort   = 'NUL:'
$InstallDir = Join-Path $env:ProgramFiles 'PTO-Spike'
$StateKey   = 'HKLM:\SOFTWARE\PTO-Spike'
$Source     = Join-Path $PSScriptRoot 'out\SpoolProbe.exe'

if (-not (Test-Path $Source)) { throw "SpoolProbe.exe fehlt. Zuerst build.cmd ausfuehren ($Source)." }
if (-not (Get-PrinterDriver -Name $Driver -ErrorAction SilentlyContinue)) {
    throw "Druckertreiber '$Driver' fehlt. Windows-Feature 'Microsoft Print to PDF' aktivieren."
}
if (-not (Test-Path $StateKey)) { New-Item -Path $StateKey -Force | Out-Null }

if (-not (Get-PrinterPort -Name $HoldPort -ErrorAction SilentlyContinue)) {
    Add-PrinterPort -Name $HoldPort
    New-ItemProperty -Path $StateKey -Name 'CreatedNulPort' -Value 1 -PropertyType DWord -Force | Out-Null
    Write-Host "Port '$HoldPort' angelegt."
}
if (-not (Get-Printer -Name $HoldName -ErrorAction SilentlyContinue)) {
    Add-Printer -Name $HoldName -DriverName $Driver -PortName $HoldPort
}
if (-not (Get-Printer -Name $RenderName -ErrorAction SilentlyContinue)) {
    Add-Printer -Name $RenderName -DriverName $Driver -PortName 'PORTPROMPT:'
}

$cim = Get-CimInstance -ClassName Win32_Printer -Filter ("Name='{0}'" -f $HoldName)
$res = Invoke-CimMethod -InputObject $cim -MethodName Pause
if ($res.ReturnValue -ne 0) { throw "Anhalten von '$HoldName' fehlgeschlagen (ReturnValue $($res.ReturnValue))." }

New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
Copy-Item -Path $Source -Destination (Join-Path $InstallDir 'SpoolProbe.exe') -Force

Get-Printer | Where-Object { $_.Name -like '*Spike*' } |
    Format-Table Name, DriverName, PortName, PrinterStatus, JobCount -AutoSize
Write-Host "Fertig. Erwartet: '$HoldName' mit Status Paused."
