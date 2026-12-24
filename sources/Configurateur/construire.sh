#!/bin/sh
# Construit « Adjoint 27 - Reglages.exe » hors ligne : compilateur du SDK .NET, bibliothèques du
# .NET Framework 4.8 de Windows. Rien à installer chez l'utilisateur.
# Usage : sh construire.sh <dossier de sortie>
set -e
ici=$(cd "$(dirname "$0")" && pwd -W)
sortie=$(mkdir -p "$1" && cd "$1" && pwd -W)
FW='C:/Windows/Microsoft.NET/Framework64/v4.0.30319'
CSC='C:/Program Files/dotnet/sdk/10.0.303/Roslyn/bincore/csc.dll'
refs=""
for d in mscorlib System System.Core System.IO.Compression System.Drawing System.Windows.Forms System.Web.Extensions; do
    refs="$refs -r:$FW/$d.dll"
done
dotnet "$CSC" -nologo -noconfig -nostdlib+ -deterministic -optimize+ -utf8output -warnaserror+ -target:winexe \
    -platform:anycpu -win32manifest:"$ici/app.manifest" -win32icon:"$ici/Logo/Adjoint27.ico" -resource:"$ici/Logo/Adjoint27.ico",Adjoint27.ico -out:"$sortie/Adjoint 27 - Reglages.exe" $refs \
    "$ici/Programme.cs" "$ici/Langue.cs" "$ici/Theme.cs" "$ici/Shell.cs" "$ici/MarqueDessin.cs" "$ici/Fenetre.cs" "$ici/SuiviCalcul.cs" "$ici/Reglages.cs" "$ici/Rapport.cs" "$ici/Calendrier.cs" "$ici/VueCalendrier.cs" "$ici/VueSuivi.cs" "$ici/VueSemaine.cs" "$ici/VueNiveau.cs" "$ici/VueSeuils.cs" "$ici/Assistant.cs" "$ici/MiseAJour.cs" "$ici/ChampDate.cs" "$ici/../Shared/Rythme.cs" "$ici/../Shared/DossierJeu.cs" "$ici/../Shared/Credits.cs" "$ici/../Shared/CalendrierPhases.cs" "$ici/../Shared/VacancesTouches.cs" "$ici/../Shared/ReglagesCarriere.cs" "$ici/../Shared/RgPostes.cs" "$ici/../Shared/PostesChoisis.cs"
echo "OK $sortie/Adjoint 27 - Reglages.exe"
