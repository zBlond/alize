#!/bin/bash
# Construit Alize.exe (un seul fichier) et le programme d'essais, sous Ubuntu 24.04.
# Paquets nécessaires : dotnet-sdk-10.0 mono-devel unzip curl
set -e
cd "$(dirname "$0")"
mkdir -p dependances sortie

LHM=dependances/LibreHardwareMonitor
if [ ! -f $LHM/LibreHardwareMonitorLib.dll ]; then
  curl -fsSL -o dependances/lhm.zip https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip
  mkdir -p $LHM && unzip -qo dependances/lhm.zip -d $LHM
fi
PAWN=dependances/PawnIO_setup.exe
if [ ! -f $PAWN ]; then
  curl -fsSL -o $PAWN https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe
fi
echo "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032  $PAWN" | sha256sum -c --quiet

CSC="dotnet $(ls -d /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | tail -1)"
REF=/usr/lib/mono/4.8-api
BIBLIOS="LibreHardwareMonitorLib BlackSharp.Core DiskInfoToolkit HidSharp RAMSPDToolkit-NDD System.Memory System.Buffers System.Numerics.Vectors System.Runtime.CompilerServices.Unsafe"
REFS=""
for r in mscorlib System System.Core System.Drawing System.Windows.Forms System.Runtime.Serialization System.Xml; do REFS="$REFS /r:$REF/$r.dll"; done
REFS="$REFS /r:$LHM/LibreHardwareMonitorLib.dll"
RES="/resource:ressources/LICENCES.txt,LICENCES.txt /resource:$PAWN,PawnIO_setup.exe"
for f in Onest OnestMedium OnestSemiBold OnestBold; do RES="$RES /resource:ressources/police/$f.ttf,police.$f.ttf"; done
for i in fond ventilo; do RES="$RES /resource:ressources/image/$i.png,image.$i.png"; done
RES="$RES /resource:ressources/alize.ico,image.icone.ico /resource:ressources/depot.txt,depot.txt"
for b in $BIBLIOS; do RES="$RES /resource:$LHM/$b.dll,lib.$b.dll"; done
COMMUN="/noconfig /nostdlib+ /nologo /langversion:latest /optimize+ /utf8output /warn:4 /nowarn:1701,1702,CS0649 /deterministic+ $REFS"
$CSC $COMMUN $RES /target:winexe /platform:x64 /win32icon:ressources/alize.ico /win32manifest:ressources/app.manifest /out:sortie/Alize.exe src/*.cs
$CSC $COMMUN $RES /target:exe /platform:x64 /main:Alize.Essais.Programme /out:sortie/Essais.exe src/*.cs tests/*.cs
ls -la sortie/*.exe
