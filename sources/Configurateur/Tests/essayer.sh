#!/bin/sh
# Compile et lance les essais de la fenêtre. Usage : sh essayer.sh <dossier de travail neuf> [<config du jeu> [captures]]
set -e
ici=$(cd "$(dirname "$0")" && pwd -W)
travail=$1; shift
sortie=$(mkdir -p "$travail/exe" && cd "$travail/exe" && pwd -W)
FW='C:/Windows/Microsoft.NET/Framework64/v4.0.30319'
CSC='C:/Program Files/dotnet/sdk/10.0.303/Roslyn/bincore/csc.dll'
refs=""
for d in mscorlib System System.Core System.IO.Compression System.Drawing System.Windows.Forms System.Web.Extensions; do
    refs="$refs -r:$FW/$d.dll"
done
dotnet "$CSC" -nologo -noconfig -nostdlib+ -utf8output -warnaserror+ -target:exe -platform:anycpu -win32manifest:"$ici/../app.manifest" -resource:"$ici/../Logo/Adjoint27.ico",Adjoint27.ico -out:"$sortie/Essais.exe" $refs \
    "$ici/Essais.cs" "$ici/../Langue.cs" "$ici/../Theme.cs" "$ici/../Shell.cs" "$ici/../MarqueDessin.cs" "$ici/../Fenetre.cs" "$ici/../SuiviCalcul.cs" "$ici/../Reglages.cs" "$ici/../Rapport.cs" "$ici/../Calendrier.cs" "$ici/../VueCalendrier.cs" "$ici/../VueSuivi.cs" "$ici/../VueSemaine.cs" "$ici/../VueNiveau.cs" "$ici/../VueSeuils.cs" "$ici/../Assistant.cs" "$ici/../MiseAJour.cs" "$ici/../ChampDate.cs" "$ici/../../Shared/Rythme.cs" "$ici/../../Shared/DossierJeu.cs" "$ici/../../Shared/Credits.cs" "$ici/../../Shared/CalendrierPhases.cs" "$ici/../../Shared/VacancesTouches.cs" "$ici/../../Shared/ReglagesCarriere.cs" "$ici/../../Shared/RgPostes.cs" "$ici/../../Shared/PostesChoisis.cs"
"$sortie/Essais.exe" "$travail/donnees" "$@"
