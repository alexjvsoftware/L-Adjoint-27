# Tuto 2 : régler L'Adjoint 27

Version d'essai v249 · Football Manager 27 versions 27.1.1 et 27.2.0 · Windows

Tout se règle dans `Adjoint 27 - Reglages.exe`, dans le dossier du jeu. Lancez d'abord le jeu au moins une fois avec le mod.

## La fenêtre

- **À gauche**, la liste des pages : Entraînement, Calendrier, Notes, Colonnes et pastilles, Vue tactique, Couleurs, État et touches, Crédits. Chaque réglage est dans une carte ; « Plus de détails » ouvre la suite d'une note.
- **Recherche** (en haut à droite) : tapez un mot, par exemple « gardien », « calendrier » ou « f9 ». Les accents et les majuscules sont ignorés. Les réglages trouvés sont surlignés, un compteur apparaît sur chaque page concernée. **Échap** vide la recherche.
- **En bas à gauche** : « Tout est appliqué » (vert) ou « N changements à appliquer » (orange). Rien n'est écrit tant que vous n'avez pas cliqué sur **Appliquer**.
- Dossier du jeu, thème (Clair, Sombre, Comme Windows) et langue (Français / English).
- En bas : **Appliquer** (enregistre vos choix), **Valeurs recommandées**, **Ouvrir le dossier**, **Fermer**.
- Jeu ouvert : les changements sont pris en compte en quelques secondes.

## Page « Entraînement »

- **Entraînement automatique activé** : décoché au départ. Décochez-le en fin de saison.
- **Équipe 1** et **Équipe 2 (B / réserve)** : Match (suit les matchs), Physique, Semi-pro (saison ou préparation), Pré-saison (semaine 1, semaine 2, semaines 3 à 6) ou Désactivé
- **Jeunes (U18 à U23)** : Jeunes, Jeunes : mon programme, Physique, Semi-pro, Pré-saison ou Désactivé. Toutes les équipes de jeunes suivent le même choix.

Ce que font les choix :

- **Match** : le programme dépend du dernier match de la semaine précédente et des jours de match de la semaine. Trois matchs ou plus sans programme adapté : repos complet. Cas non prévu : rien n'est posé.
- **Physique**, **Semi-pro**, **Pré-saison**, **Jeunes** : toujours le même programme. En pré-saison, passez vous-même d'une semaine à la suivante, puis revenez à « Match » (ou utilisez la prépa chaînée ci-dessous).
- **Désactivé** : le mod ne touche pas à cette équipe.

Les programmes SEMI PRO, SEMI PRO PREPA et les trois de prépa sont installés avec le paquet. Pour « Jeunes : mon programme », créez dans le jeu un programme nommé exactement `MON YOUTH`.

**Style des semaines de match** (choix séparé pour l'équipe 1 et pour l'équipe 2 + jeunes) :

- **Belle fiche (Meta + Efficacité)** : programmes numérotés
- **Dev Meta (Full Dev v2)** : mêmes numéros, noms commençant par DEV

Il ne concerne que les équipes réglées sur « Match ».

**Prépa chaînée (équipe 1)** : cochez-la, indiquez le **début** (JJ/MM/AAAA). Le mod pose SEM 1, SEM 2, puis SEM 3-6 pour les semaines restantes (six semaines en tout), puis le style choisi reprend de lui-même. Un début en dimanche ouvre la semaine suivante. Le début se règle à la main (pas de détection). Si la fatigue est forte, repoussez-le d'une semaine.

- **Garde** (éteinte au départ) : garde le programme du style si un match tombe un jour que la prépa ne prévoit pas (SEM 1 et SEM 2 : aucun match ; SEM 3-6 : mercredi et dimanche).
- Si un des trois programmes manque dans le dossier des programmes, la fenêtre le dit.

**Contrôle après envoi** : le mod vérifie les semaines posées et repose un programme disparu (2 fois au plus). Ce n'est pas un verrou : vous gardez la main.

⚠️ Sauvegardez la partie pour garder les programmes.

Les programmes sont dans `Documents\Sports Interactive\Football Manager 27\schedules`.

## Page « Calendrier »

Pour qu'une équipe suive un programme précis entre deux dates du jeu, quel que soit le style choisi dans « Entraînement ».

1. Cliquez le **premier jour** de la phase dans le calendrier, puis le **dernier** : les dates se remplissent (flèches ‹ › pour changer de mois). Les bandes de couleur montrent les phases déjà posées, une couleur par équipe.
2. Choisissez la **carrière**, l'**équipe** et le **programme**. Le **style** (Dev Meta ou Belle fiche) ne vaut que pour « semaines de match ».
3. Tapez les dates en chiffres seulement (JJ/MM/AAAA, fin comprise), puis **Ajouter**.
4. Un clic sur une phase de la liste permet de la **remplacer** ou de la **supprimer**. « Effacer les phases de la carrière choisie » et « Tout effacer » vident la liste.

Bon à savoir :

- Une phase s'applique aux semaines de lundi à dimanche qu'elle touche (un début en dimanche ouvre la semaine suivante).
- Deux phases de la même équipe ne peuvent pas se chevaucher.
- Une phase de l'équipe 1 l'emporte sur la prépa chaînée ; un avertissement le signale.
- Sans phase, rien ne change. L'entraînement automatique doit être activé et l'équipe ne doit pas être sur « Désactivé ».
- Les programmes cités doivent exister dans le dossier des programmes du jeu.
- Les phases sont écrites dans `fm27_calendrier.txt` (dossier `BepInEx\config`).

## Page « Notes »

- **Vue** : NA (note sur 20), GEN (note sur 99) ou Désactivé
- **Moteur de calcul** : « HG22 (test du 05/12) + Purity (recommandé) » ou « HG22 (ancien test) + Purity + CAIOGRACO »
- **Gardiens** : « FM Match Lab (recommandé) » ou « Historique »
- **Calculer les notes automatiquement** : décoché, le calcul ne part qu'avec F9
- **Rythme** : chaque semaine, toutes les 2 semaines, chaque mois, tous les 3 mois, tous les 6 mois ou chaque année (temps du jeu)
- **Jour** : le jour du jeu où le calcul revient
- **Attendre avant de lancer** : de 5 à 60 secondes
- **Calcul discret** : ralentit pendant que vous utilisez la souris ou le clavier ; décoché, il est vraiment coupé (pleine vitesse)

Pendant un calcul, cette page montre une barre d'avancement, l'étape, le temps restant et l'heure de fin (aussi dans le titre de la fenêtre, visible de partout).

Le calcul part aussi au premier lancement, sur une autre carrière ou si la date du jeu recule.

💡 Grande base ou simulation rapide ? Passez à « chaque mois » : un calcul peut durer 6 à 11 minutes.

**Effectif relu chaque jour** (éteint au départ) : chaque jour de jeu, quand le jeu est au repos, les notes de votre équipe 1 sont relues et fusionnées dans le dernier calcul complet, sans tout recalculer. Les rangs RG sont recalculés.

- **Relire les notes de mon effectif chaque jour de jeu**
- **Championnat relu** : chaque semaine, chaque jour (plus long), seulement avec le calcul complet, ou manuellement (Maj+F9 dans le jeu)
- **Calcul complet imposé après** : 2 à 12 semaines
- **Relire aussi les autres équipes du club** (réserve, jeunes)
- **Colonne de condition (%)** de mon effectif

Un premier calcul complet est nécessaire d'abord (F9 ou automatique). Changer de carrière ou de réglages du calcul en demande un nouveau.

Dans le jeu : **Maj+F9** relit le championnat tout de suite, quel que soit le choix ci-dessus ; **Ctrl+F9** relit la condition tout de suite, même pendant un calcul complet.

## Page « Colonnes et pastilles »

- Cochez les colonnes voulues : **Note (NA ou GEN)**, **Potentiel (MMAX / POT)**, **Rang (RG)**
- **Titres des colonnes** : Français (NA, GEN, RG) ou Anglais (CUR, OVR, RNK ; POT ne change pas), pris en compte au lancement suivant du jeu
- **Ajouter les colonnes d'elles-mêmes** aux tableaux de joueurs
- **Colorer les cellules** de ces colonnes
- **Aperçu rapide au survol** et **pastilles sur la fiche** : activables à part, avec Note, Potentiel et Rang au choix

Une colonne décochée est retirée. Recochée, elle revient à côté des autres ; sinon, **F11**.

**Colonne COND** : la condition (%) de votre effectif, de 0 à 100. Ajoutez-la depuis le menu des colonnes du jeu (catégorie « L'Adjoint 27 »), après avoir coché la case de condition dans la page « Notes ». Elle ne montre que votre effectif.

Nos colonnes se déplacent à la souris et gardent leur place au lancement suivant. **F11** les remet au début.

## Page « Vue tactique »

Pour les joueurs du terrain et pour l'encadré « Remplaçants », choisissez séparément : afficher ou non, la note, le rang.

Une case « Afficher » décochée au lancement du jeu ne reprend effet qu'au lancement suivant.

## Page « Couleurs »

- **NA** : la couleur dépend du percentile du joueur (99 = parmi les 1 % meilleurs)
- **GEN** : couleurs par tranches de note
- **RG** : seuils d'origine S 95, A 85, B 60, C 35, D 15 (centiles dans le championnat), E en dessous
- **Conversion NA → GEN** : la correspondance entre les deux échelles
- **Remettre les couleurs d'origine** pour annuler vos essais

## Page « État et touches »

- **F9** : lancer ou arrêter le calcul des notes (Maj+F9 : championnat ; Ctrl+F9 : condition)
- **F11** : ajouter nos colonnes au tableau affiché
- **Ne pas afficher la fenêtre BepInEx** : la fenêtre noire ne s'ouvre plus (le journal reste écrit)
- Vous y lisez le dernier calcul, le prochain, le nombre de joueurs notés et les programmes préparés pour l'équipe B et les jeunes
- **Actualiser** et **Ouvrir le journal du jeu**
- **Préparer un rapport de diagnostic…** : prépare un zip sur votre ordinateur, noms et chemins masqués. Vous voyez son contenu avant de l'enregistrer, et rien n'est envoyé : c'est vous qui le joignez à votre message.

## Vacances par touches (page « État et touches »)

- La case pour les activer, puis les touches de chaque durée (AltGr = Alt de droite)
- **Offres de transfert** : refusées au départ ; ou au prix demandé, ou toutes acceptées
- Joueurs listés seulement, tactique actuelle, sélection d'équipe : au choix
- Les touches ne postulent jamais à un poste
- Deux appuis : le premier affiche la date de retour, le second fait partir ; rien ne part le jour d'un match

## Petits soucis

- **Pas de colonnes** : vérifiez que la Vue n'est pas « Désactivé », puis F11 devant un tableau de joueurs.
- **Pas de notes** : ouvrez une liste de joueurs, appuyez sur F9, patientez, puis regardez la page « État et touches ».
- **Aucun programme posé** : case d'entraînement cochée ? « Appliquer » cliqué ? Équipe pas sur « Désactivé » ?
- **Calendrier sans effet** : l'entraînement automatique est-il coché ? Les dates sont-elles celles du jeu ? Le programme existe-t-il dans le dossier des programmes ?
- **Programmes absents, « Aucune sauv. créée » pour une tactique** : Windows bloque peut-être Documents ; le jeu et l'Adjoint utilisent alors `C:\Users\<vous>\Sports Interactive\Football Manager 27` (vos tactiques doivent y être).
- **Un jeune dépasse son POT** : normal pour environ 1 joueur sur 10.
- **Tout remettre** : bouton « Valeurs recommandées » (il ne change ni l'entraînement ni les couleurs), puis « Appliquer ».
