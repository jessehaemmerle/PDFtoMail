#Requires -RunAsAdministrator
<#
  WEGWERF-SPIKE (Phase 2) - NUR AUF TEST-VMs AUSFUEHREN, NICHT AUF ENTWICKLUNGS- ODER PRODUKTIVRECHNERN.

  Legt an:
    - Warteschlange "PDF an Outlook (Spike)"  (Microsoft Print To PDF, Port NUL:, ANGEHALTEN)  = Halte-Warteschlange
    - Warteschlange "PTO Render (Spike)"      (Microsoft Print To PDF, Port PORTPROMPT:)       = Render-Warteschlange
    - C:\Program Files\PTO-Spike\SpoolProbe.exe (Kopie aus .\out)
  Optional:
    -IncludeVariantA : Ordner C:\PTO-SpikeA (Benutzer: Aendern), lokaler Port C:\PTO-SpikeA\job.pdf,
                       Warteschlange "PTO Variante A (Spike)" - nur fuer den Vergleichstest H9
    -InstallRunKey   : HKLM Run-Eintrag "PTO-Spike" -> SpoolProbe.exe whoami --log (Test H11)

  Rueckgaengig: Remove-SpikeQueues.ps1
#>
[CmdletBinding()]
param(
    [switch]$IncludeVariantA,
    [switch]$InstallRunKey
)
$ErrorActionPreference = 'Stop'

$Driver     = 'Microsoft Print To PDF'
$HoldName   = 'PDF an Outlook (Spike)'
$RenderName = 'PTO Render (Spike)'
$HoldPort   = 'NUL:'
$VarAName   = 'PTO Variante A (Spike)'
$VarADir    = 'C:\PTO-SpikeA'
$VarAPort   = 'C:\PTO-SpikeA\job.pdf'
$InstallDir = Join-Path $env:ProgramFiles 'PTO-Spike'
$StateKey   = 'HKLM:\SOFTWARE\PTO-Spike'
$Source     = Join-Path $PSScriptRoot 'out\SpoolProbe.exe'

if (-not (Test-Path $Source)) { throw "SpoolProbe.exe fehlt. Zuerst build.cmd ausfuehren ($Source)." }
if (-not (Get-PrinterDriver -Name $Driver -ErrorAction SilentlyContinue)) {
    throw "Druckertreiber '$Driver' fehlt. Windows-Feature 'Microsoft Print to PDF' aktivieren."
}

if (-not (Test-Path $StateKey)) { New-Item -Path $StateKey -Force | Out-Null }

function Add-PortIfMissing([string]$Name) {
    if (Get-PrinterPort -Name $Name -ErrorAction SilentlyContinue) {
        Write-Host "Port '$Name' existiert bereits."
    } else {
        Add-PrinterPort -Name $Name
        New-ItemProperty -Path $StateKey -Name ("CreatedPort_" + ($Name -replace '[^A-Za-z0-9]', '_')) -Value $Name -Force | Out-Null
        Write-Host "Port '$Name' angelegt."
    }
}

function Add-QueueIfMissing([string]$Name, [string]$Port) {
    if (Get-Printer -Name $Name -ErrorAction SilentlyContinue) {
        Write-Host "Warteschlange '$Name' existiert bereits."
    } else {
        Add-Printer -Name $Name -DriverName $Driver -PortName $Port
        Write-Host "Warteschlange '$Name' angelegt (Port $Port)."
    }
}

# Halte- und Render-Warteschlange
Add-PortIfMissing $HoldPort
Add-QueueIfMissing $HoldName $HoldPort
Add-QueueIfMissing $RenderName 'PORTPROMPT:'

# Halte-Warteschlange anhalten (Win32_Printer.Pause)
$cim = Get-CimInstance -ClassName Win32_Printer -Filter ("Name='{0}'" -f $HoldName)
$res = Invoke-CimMethod -InputObject $cim -MethodName Pause
if ($res.ReturnValue -ne 0) { throw "Anhalten von '$HoldName' fehlgeschlagen (ReturnValue $($res.ReturnValue))." }
Write-Host "Warteschlange '$HoldName' angehalten."

# Probe-Programm an einen fuer Benutzer nicht beschreibbaren Ort kopieren
New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
Copy-Item -Path $Source -Destination (Join-Path $InstallDir 'SpoolProbe.exe') -Force
Write-Host "SpoolProbe.exe nach '$InstallDir' kopiert."

if ($IncludeVariantA) {
    New-Item -ItemType Directory -Path $VarADir -Force | Out-Null
    # S-1-5-32-545 = VORDEFINIERT\Benutzer (sprachunabhaengig). Bewusst offene ACL: Wir messen nur, wer die Datei schreibt.
    & icacls.exe $VarADir /grant '*S-1-5-32-545:(OI)(CI)M' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "icacls fehlgeschlagen ($LASTEXITCODE)." }
    Add-PortIfMissing $VarAPort
    Add-QueueIfMissing $VarAName $VarAPort
    New-ItemProperty -Path $StateKey -Name 'VariantA' -Value 1 -PropertyType DWord -Force | Out-Null
}

if ($InstallRunKey) {
    $cmd = '"' + (Join-Path $InstallDir 'SpoolProbe.exe') + '" whoami --log'
    New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -Name 'PTO-Spike' -Value $cmd -PropertyType String -Force | Out-Null
    Write-Host "Run-Eintrag 'PTO-Spike' gesetzt: $cmd"
}

Write-Host ''
Get-Printer | Where-Object { $_.Name -like '*Spike*' } |
    Format-Table Name, DriverName, PortName, PrinterStatus, JobCount -AutoSize
