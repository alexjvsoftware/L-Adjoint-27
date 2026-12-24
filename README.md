# L'Adjoint 27 (version d'essai / test version)

🇫🇷 [Français](#français) · 🇬🇧 [English](#english)

## Tutos / Tutorials

| | 🇫🇷 Français | 🇬🇧 English |
|---|---|---|
| Utilisation / Using the mod | [Tuto d'utilisation](tutos/UTILISATION_FR.md) | [Usage tutorial](tutos/USAGE_EN.md) |
| Réglages / Settings | [Tuto de réglage](tutos/REGLAGES_FR.md) | [Settings tutorial](tutos/SETTINGS_EN.md) |
| Guide à donner à une IA / Guide to give an AI | [Guide pour IA](tutos/GUIDE_IA_L_Adjoint_27.txt) | [AI guide](tutos/AI_GUIDE_L_Adjoint_27_EN.txt) |

## Français

Mod non officiel pour Football Manager 27, sans lien avec Sports Interactive ni SEGA et non approuvé par eux.

L'installateur et le paquet (zip) se téléchargent dans **Releases**. Le code source est dans le dossier [`sources`](sources/), sous licence MIT : voir [`LICENSE`](LICENSE) et [`sources/PERIMETRE.md`](sources/PERIMETRE.md). Les programmes d'entraînement d'AlexJeuVideal, dans le paquet, ne sont pas couverts : ne republiez pas le paquet.

### Télécharger

Dernière version : [**v255-essai**](https://github.com/alexjvsoftware/L-Adjoint-27/releases/tag/v255-essai) (les v254, v249, v248, v246, v245, v244, v242 et v237 sont dépassées). Prenez `Installer_Adjoint_27.exe`, ou `Adjoint_27.zip` si vous préférez les scripts.

### Avant d'installer

- Version d'essai : elle n'a pas encore été essayée sur une installation Steam ou Epic neuve.
- Essayée seulement sur Football Manager 27 version 27.2.0, sous Windows.
- Copiez vos sauvegardes en lieu sûr.
- Le contrat de licence du jeu limite la modification : vous installez le mod à vos risques.
- Il faut Internet au premier lancement. Un antivirus peut signaler le chargeur (`winhttp.dll`).

### Installer

1. Fermez le jeu et lancez `Installer_Adjoint_27.exe`. Il n'est pas signé : Windows peut avertir « éditeur inconnu ».
2. Vérifiez le dossier du jeu, cliquez « Installer » et attendez le message « Installation terminée ».
3. Ouvrez `Adjoint 27 - Reglages.exe` (dossier du jeu) : choisissez la langue, puis trois questions préparent vos réglages ; cliquez « Appliquer ».
4. Lancez le jeu et laissez la fenêtre noire du premier lancement se fermer seule.

Pour retirer le mod : bouton « Retirer le mod » de l'installateur. Autre façon : décompressez `Adjoint_27.zip` et lancez `Installer.cmd` ; le fichier `LISEZMOI.txt` donne le détail.

## English

Unofficial mod for Football Manager 27, not affiliated with or endorsed by Sports Interactive or SEGA.

The installer and the package (zip) are downloaded from **Releases**. The source code is in the [`sources`](sources/) folder, under the MIT licence: see [`LICENSE`](LICENSE) and [`sources/PERIMETRE.md`](sources/PERIMETRE.md). AlexJeuVideal's training schedules, inside the package, are not covered: do not repost the package.

### What it does

- Player ratings inside the game: current level, potential and rank in the league.
- Columns, quick preview on hover, badges on the player profile, tactics view.
- Optional automatic training, off until you tick it.
- Optional holiday keys, off until you tick them (idea: RocknRolla).
- A settings window in French or English, which tells you when a new version is out (one request to GitHub, can be switched off).

### Download

Latest version: [**v255-essai**](https://github.com/alexjvsoftware/L-Adjoint-27/releases/tag/v255-essai) (v254, v249, v248, v246, v245, v244, v242 and v237 are outdated). Take `Installer_Adjoint_27.exe`, or `Adjoint_27.zip` if you prefer scripts.

### Before you install

- Test version: it has not been tried on a fresh Steam or Epic installation.
- Only tried on Football Manager 27 version 27.2.0, on Windows, **with the game set to French**. Other game languages are untested, especially the training check.
- In-game column tooltips and the text files in the archive are in French.
- Copy your saves somewhere safe.
- The game's licence agreement restricts modification: you install the mod at your own risk.
- Internet is required on the first launch. An antivirus may flag the loader (`winhttp.dll`).

### Install

1. Close the game and run `Installer_Adjoint_27.exe` (it follows the Windows language). It is not signed: Windows may warn "unknown publisher".
2. Check the game folder, click "Install" and wait for "Installation complete".
3. Open `Adjoint 27 - Reglages.exe` (game folder): choose the language, then three questions prepare your settings; click "Apply".
4. Start the game and let the black window of the first launch close on its own.

To remove the mod: the installer's "Remove the mod" button. Other way: extract `Adjoint_27.zip` and run `Installer.cmd` / `Retirer.cmd` (these scripts speak French).

## Crédits et licences / Credits and licences

fredGob (FMDataDisplay), LaurMods (Save My Time), HarvestGreen22, Purity, CAIOGRACO, Sem Hiel (fm27-trainer), AlexJeuVideal (programmes d'entraînement / training schedules), RocknRolla (idée / idea), BepInEx. Détail dans `NOTICE.txt` et le dossier `licences` de l'archive. Details in `NOTICE.txt` and the `licences` folder of the archive.

Merci de ne pas republier le paquet ailleurs. Please do not repost the package elsewhere.
