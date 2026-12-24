@echo off
setlocal
title Alize
cd /d "%~dp0"
set "SYS=%SystemRoot%\System32"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "LHM=dependances\LibreHardwareMonitor"
set "LHMSHA=086d9f1b5a99e643edc2cfaaac16051685b551e4c5ac0b32a57c58c0e529c001"
set "PAWNSHA=1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032"
if not exist "src\Programme.cs" (
  echo Decompresse d'abord tout le dossier, puis relance ce fichier.
  goto fin
)
if not exist "%CSC%" (
  echo Il manque .NET Framework 4.8 sur ce PC.
  goto fin
)
if not exist dependances mkdir dependances
if not exist "dependances\lhm.zip" (
  echo Telechargement de LibreHardwareMonitor...
  "%SYS%\curl.exe" -fsSL -o "dependances\lhm.zip" "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip"
)
if not exist "dependances\PawnIO_setup.exe" (
  echo Telechargement de PawnIO...
  "%SYS%\curl.exe" -fsSL -o "dependances\PawnIO_setup.exe" "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe"
)
"%SYS%\certutil.exe" -hashfile "dependances\lhm.zip" SHA256 2>nul | "%SYS%\findstr.exe" "%LHMSHA%" >nul
if errorlevel 1 (
  del /q "dependances\lhm.zip" 2>nul
  echo LibreHardwareMonitor est absent ou abime. Verifie ta connexion et relance.
  goto fin
)
"%SYS%\certutil.exe" -hashfile "dependances\PawnIO_setup.exe" SHA256 2>nul | "%SYS%\findstr.exe" "%PAWNSHA%" >nul
if errorlevel 1 (
  del /q "dependances\PawnIO_setup.exe" 2>nul
  echo PawnIO est absent ou abime. Verifie ta connexion et relance.
  goto fin
)
if not exist "%LHM%\LibreHardwareMonitorLib.dll" (
  if not exist "%LHM%" mkdir "%LHM%"
  "%SYS%\tar.exe" -xf "dependances\lhm.zip" -C "%LHM%"
)
echo Fabrication de Alize...
if exist Alize.exe del /q Alize.exe
"%CSC%" /noconfig @construire.rsp
if not exist Alize.exe (
  echo.
  echo La fabrication a echoue. Fais une capture de cette fenetre.
  goto fin
)
echo.
echo C'est pret : Alize.exe est dans ce dossier. Double-clique dessus pour l'installer.
:fin
echo.
pause
