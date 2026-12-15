@echo off
rem Baut SpoolProbe.exe mit dem in Windows enthaltenen C#-Compiler (.NET Framework 4.x, C# 5).
rem Kein SDK, kein Internet, keine Adminrechte noetig. NUR AUF TEST-VMs VERWENDEN.
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo csc.exe nicht gefunden. .NET Framework 4.x fehlt?
  exit /b 1
)
if not exist "%~dp0out" mkdir "%~dp0out"
"%CSC%" /nologo /target:exe /platform:anycpu /optimize+ /warnaserror+ /codepage:65001 ^
  /out:"%~dp0out\SpoolProbe.exe" ^
  /r:System.Drawing.dll /r:System.IO.Compression.dll ^
  "%~dp0SpoolProbe.cs"
if errorlevel 1 exit /b 1
echo Gebaut: %~dp0out\SpoolProbe.exe
