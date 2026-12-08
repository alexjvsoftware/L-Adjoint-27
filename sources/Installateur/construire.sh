#!/bin/sh
# Construit « Installer_Adjoint_27.exe » : une fenêtre d'installation qui embarque le paquet (zip produit par
# construire_paquet.py). .NET Framework 4.8 de Windows : rien à installer chez le joueur.
# Usage : sh construire.sh <paquet.zip> <dossier de sortie>
set -e
ici=$(cd "$(dirname "$0")" && pwd -W)
zip=$(cd "$(dirname "$1")" && pwd -W)/$(basename "$1")
sortie=$(mkdir -p "$2" && cd "$2" && pwd -W)
FW='C:/Windows/Microsoft.NET/Framework64/v4.0.30319'
CSC='C:/Program Files/dotnet/sdk/10.0.303/Roslyn/bincore/csc.dll'
refs=""
for d in mscorlib System System.Core System.IO.Compression System.Drawing System.Windows.Forms System.Web.Extensions; do
    refs="$refs -r:$FW/$d.dll"
done
dotnet "$CSC" -nologo -noconfig -nostdlib+ -deterministic -optimize+ -utf8output -warnaserror+ -target:winexe \
    -platform:anycpu -win32manifest:"$ici/app.manifest" -resource:"$zip",paquet.zip \
    -out:"$sortie/Installer_Adjoint_27.exe" $refs "$ici/Programme.cs" "$ici/Moteur.cs"
echo "OK $sortie/Installer_Adjoint_27.exe"
