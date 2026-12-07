# L'Adjoint 27 : sources

Mod non officiel pour Football Manager 27, sans lien avec Sports Interactive ni SEGA.
Unofficial mod for Football Manager 27, not affiliated with Sports Interactive or SEGA.

Licence et limites / licence and limits : `LICENSE`, `PERIMETRE.md`, `NOTICE.txt`.
Idées et contributions / ideas and contributions : `CONTRIBUTING.md`.

## Compiler / Build

SDK .NET 8 ou plus récent, et une installation locale de FM27 avec BepInEx 6 IL2CPP (les projets lisent
`BepInEx\core` et `BepInEx\interop`). / .NET SDK 8 or later and a local FM27 with BepInEx 6 IL2CPP.

```powershell
dotnet build .\Explorer\FM27Explorer.csproj -c Release -p:GameDir="C:\chemin\Football Manager 27"
dotnet build .\Mission1\FMAlexjvScoutMetaFM27.csproj -c Release -p:GameDir="C:\chemin\Football Manager 27"
```

Rien n'est copié dans le jeu. / Nothing is copied into the game.

La fenêtre de réglages (Windows) / settings window (Windows) : `sh Configurateur/construire.sh <dossier>`.

## Essais hors du jeu / Tests without the game

```powershell
dotnet run --project .\ReglesHarness\ReglesHarness.csproj -c Release -- "$PWD" "$env:TEMP\essai-regles-neuf"
dotnet run --project .\NoteModesHarness\NoteModesHarness.csproj -c Release
```

Les fichiers du jeu, les programmes d'entraînement et les notes calculées ne sont pas dans ce dépôt.
Game files, training schedules and computed ratings are not in this repository.
