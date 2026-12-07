# Tuto 1 : utiliser L'Adjoint 27

Version d'essai (v242) · Football Manager 27 version 27.1.1 · Windows

L'Adjoint 27 ajoute des notes de joueurs dans le jeu et peut poser les programmes d'entraînement à votre place. Mod **non officiel**, sans lien avec Sports Interactive ni SEGA.

## Avant d'installer

- C'est une version d'essai : elle n'a pas encore été essayée sur une installation Steam ou Epic neuve.
- Copiez vos sauvegardes en lieu sûr : `Documents\Sports Interactive\Football Manager 27\games`
- Le contrat de licence du jeu limite les mods : vous installez à vos risques.
- Il faut Internet au premier lancement.

## Installer

1. Fermez le jeu.
2. Décompressez toute l'archive (clic droit > Extraire tout).
3. Double-cliquez sur `Installer.cmd` et confirmez le dossier du jeu.
4. Lancez le jeu. La première fois, une fenêtre noire s'ouvre pendant la préparation : **ne la fermez pas**. C'est long, c'est normal. Elle disparaît quand le mod est chargé.

Si un autre chargeur de mods est déjà dans le jeu, rien n'est installé.

Un antivirus peut signaler le chargeur (`winhttp.dll`) : n'ajoutez pas d'exception sans avoir vérifié vous-même.

## Premiers pas

1. Chargez ou créez une partie.
2. Ouvrez une liste de joueurs (votre effectif, par exemple).
3. Laissez faire, ou appuyez sur **F9** pour lancer le calcul des notes (F9 à nouveau l'arrête).

Le calcul prend du temps, surtout avec une grande base. Il ralentit de lui-même quand vous utilisez la souris ou le clavier. Ensuite il se refait tout seul chaque semaine de jeu (réglable).

## Les notes

- **NA** : niveau actuel sur 20 (ou **GEN** sur 99, au choix)
- **POT** : potentiel (les gardiens n'en ont pas)
- **RG** : rang de S à E, le niveau du joueur par rapport à son championnat. Il est comparé aux joueurs du même poste quand ils sont au moins 30, sinon à tout le championnat.

## Où les voir

- **Tableaux de joueurs** : les colonnes NA, POT et RG s'ajoutent d'elles-mêmes. S'il en manque, appuyez sur **F11** devant le tableau.
- **Aperçu rapide** : survolez un joueur.
- **Fiche du joueur** : des pastilles affichent ses notes.
- **Vue tactique** : sur les joueurs du terrain et dans l'encadré « Remplaçants ».

## Entraînement automatique (désactivé au départ)

1. Ouvrez `Adjoint 27 - Reglages.exe`, dans le dossier du jeu.
2. Onglet **Entraînement** : cochez la case d'activation.
3. Cliquez sur **Appliquer**.

Le mod pose alors les programmes de la semaine en cours et de la suivante : selon les matchs pour l'équipe 1 et l'équipe B, programme jeunes pour les jeunes.

⚠️ L'équipe B est gérée elle aussi : choisissez « Désactivé » si vous voulez vous en occuper.

⚠️ **Sauvegardez la partie** pour garder les programmes posés. Décochez la case en fin de saison.

Pour aller plus loin (détails dans le Tuto 2) :

- **Style des semaines de match** : Belle fiche (Meta + Efficacité) ou Dev Meta (Full Dev v2)
- **Prépa chaînée** : SEM 1, SEM 2, puis SEM 3-6 sur six semaines pour l'équipe 1
- **Calendrier** : un programme précis pour une équipe entre deux dates du jeu
- **Effectif relu chaque jour** et colonne **COND** (condition en %)

## Mise à jour depuis la v237 ou la v238

Fermez le jeu, décompressez la nouvelle archive et relancez `Installer.cmd`. La fenêtre de réglages a été refaite en v242 : pages à gauche, recherche, compteur de changements à appliquer.

## Retirer le mod

Jeu fermé, double-cliquez sur `Retirer.cmd`. Vos sauvegardes ne sont pas touchées. Vos réglages et vos notes sont gardés. Les programmes ajoutés sont retirés, sauf ceux que vous avez modifiés.

## Bon à savoir

- Avec le masquage des attributs, la note d'un joueur mal connu est approximative.
- Le POT utilise des valeurs enregistrées par le jeu mais qu'il n'affiche pas.
- De courtes images figées (1 à 2 s) restent possibles, surtout au lancement.
- Après une mise à jour du jeu, le lancement peut être long, et le mod peut ne plus fonctionner.

## Un problème ?

Signalez-le sous le post Discord avec :

- ce que vous faisiez au moment du problème
- une capture d'écran
- les fichiers `BepInEx\LogOutput.log` et `BepInEx\ErrorLog.log` (dossier du jeu)

Relisez ces journaux avant de les envoyer : ils peuvent contenir le nom de votre compte Windows et des noms de joueurs de votre partie.

Merci de ne pas republier le paquet ailleurs.

## Crédits

fredGob (FMDataDisplay), LaurMods (Save My Time), HarvestGreen22, Purity, CAIOGRACO, Sem Hiel (fm27-trainer), AlexJeuVideal (programmes d'entraînement). Détail dans `NOTICE.txt`.
