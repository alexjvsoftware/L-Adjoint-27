# Tuto 1 : utiliser L'Adjoint 27

Version d'essai (v248) · Football Manager 27 versions 27.1.1 et 27.2.0 · Windows

L'Adjoint 27 ajoute des notes de joueurs dans le jeu et peut poser les programmes d'entraînement à votre place. Mod **non officiel**, sans lien avec Sports Interactive ni SEGA.

## Avant d'installer

- C'est une version d'essai : elle n'a pas encore été essayée sur une installation Steam ou Epic neuve.
- Copiez vos sauvegardes en lieu sûr : `Documents\Sports Interactive\Football Manager 27\games`
- Le contrat de licence du jeu limite les mods : vous installez à vos risques.
- Il faut Internet au premier lancement.

## Installer

1. Fermez le jeu.
2. Lancez `Installer_Adjoint_27.exe`, vérifiez le dossier du jeu, cliquez « Installer ». (Autre façon : décompressez `Adjoint_27.zip` et lancez `Installer.cmd`.)
3. Windows peut avertir « éditeur inconnu », le fichier n'étant pas signé : vérifiez que vous l'avez pris sur la page officielle.
4. Lancez le jeu. La première fois, une fenêtre noire s'ouvre pendant la préparation : **ne la fermez pas**. C'est long (environ 3 minutes sur un portable, écran figé), c'est normal, une seule fois. Elle disparaît quand le mod est chargé.

D'autres mods ? Un BepInEx 6 (IL2CPP) déjà là est gardé et seul l'Adjoint est ajouté (pas encore essayé avec d'autres mods). Un chargeur d'un autre type : rien n'est installé.

Un antivirus peut signaler le chargeur (`winhttp.dll`) : n'ajoutez pas d'exception sans avoir vérifié vous-même.

Windows bloque Documents pour le jeu (« Accès contrôlé aux dossiers ») ? FM utilise alors `C:\Users\<vous>\Sports Interactive\Football Manager 27` : l'Adjoint le détecte au lancement et y recopie les programmes qui manquent, sans rien écraser. Vos tactiques et sauvegardes doivent alors aussi y être.

## Premiers pas

1. Chargez ou créez une partie.
2. Ouvrez une liste de joueurs (votre effectif, par exemple).
3. Laissez faire, ou appuyez sur **F9** pour lancer le calcul des notes (F9 à nouveau l'arrête).

Le calcul prend du temps, surtout avec une grande base. Pendant ce temps, la fenêtre de réglages (page « Notes » et titre de la fenêtre) montre le %, le temps restant et l'heure de fin ; mieux vaut ne pas jouer. Il ralentit de lui-même quand vous utilisez la souris ou le clavier (« Calcul discret », réglable : décoché, il va à pleine vitesse). Ensuite il se refait tout seul chaque semaine de jeu (réglable).

- **Maj+F9** : relire le championnat tout de suite (avec « Effectif relu chaque jour » activé)
- **Ctrl+F9** : relire la condition (colonne COND) tout de suite, même pendant un calcul

## Les notes

- **NA** : niveau actuel sur 20 (ou **GEN** sur 99, au choix)
- **POT** : potentiel (les gardiens n'en ont pas). Il faut une carrière créée avec le petit éditeur intégré au jeu activé (gratuit), sinon la colonne reste vide.
  Depuis la v248, c'est le niveau que le joueur ne dépassera pas, 9 fois sur 10, au sommet de sa carrière, d'après son âge et son potentiel restant. Environ 1 joueur sur 10 le dépasse quand même (temps de jeu, blessures, hasard) : c'est voulu. Pour un jeune, il vise le sommet de carrière, pas la saison prochaine : sur 2 ou 3 ans il paraît généreux. Après 30 ans, POT = NA le plus souvent.
- **RG** : rang de S à E, le niveau du joueur par rapport à son championnat. Il est comparé aux joueurs du même poste quand ils sont au moins 30, sinon à tout le championnat.

## Où les voir

- **Tableaux de joueurs** : les colonnes NA, POT et RG s'ajoutent d'elles-mêmes. S'il en manque, appuyez sur **F11** devant le tableau. Elles se déplacent à la souris et gardent leur place.
- **Aperçu rapide** : survolez un joueur.
- **Fiche du joueur** : des pastilles affichent ses notes (pas sur les écrans d'offre de transfert et de contrat).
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

## Mise à jour

Fermez le jeu et relancez l'installateur de la nouvelle version : réglages et notes sont gardés.

## Vacances par touches (éteintes au départ)

Fenêtre de réglages, page « État et touches » : cochez « Partir en vacances avec des touches », puis « Appliquer ».

- **Ctrl+F12** : jusqu'au prochain match ; **Ctrl+Maj+F12** : un mois ; **Ctrl+Alt+F12** : une semaine (touches au choix)
- **Deux appuis** : le premier affiche la date de retour, le second fait partir
- Aucun départ le jour d'un match

⚠️ La partie avance : copiez votre sauvegarde avant le premier essai.

## Retirer le mod

Jeu fermé, bouton « Retirer le mod » de l'installateur, ou `Retirer.cmd`. Vos sauvegardes ne sont pas touchées. Vos réglages et vos notes sont gardés. Les programmes ajoutés sont retirés, sauf ceux que vous avez modifiés.

## Bon à savoir

- Avec le masquage des attributs, la note d'un joueur mal connu est approximative.
- Le POT utilise des valeurs enregistrées par le jeu mais qu'il n'affiche pas.
- De courtes images figées (1 à 2 s) restent possibles, surtout au lancement.
- Pendant un calcul complet, le panneau des messages du jeu peut rester vide (pas encore corrigé).
- Après une mise à jour du jeu, le lancement peut être long, et le mod peut ne plus fonctionner.

## Un problème ?

Signalez-le sous le post Discord avec :

- ce que vous faisiez au moment du problème
- une capture d'écran
- les fichiers `BepInEx\LogOutput.log` et `BepInEx\ErrorLog.log` (dossier du jeu)

Relisez ces journaux avant de les envoyer : ils peuvent contenir le nom de votre compte Windows et des noms de joueurs de votre partie.

Merci de ne pas republier le paquet ailleurs.

## Crédits

fredGob (FMDataDisplay), LaurMods (Save My Time), HarvestGreen22, Purity, CAIOGRACO, Sem Hiel (fm27-trainer), AlexJeuVideal (programmes d'entraînement), RocknRolla (idées). Détail dans `NOTICE.txt`.
