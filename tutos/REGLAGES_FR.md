# Tuto 2 : régler L'Adjoint 27

Tout se règle dans `Adjoint 27 - Reglages.exe`, dans le dossier du jeu. Lancez d'abord le jeu au moins une fois avec le mod.

- En haut : dossier du jeu, thème, langue (Français / English).
- En bas : **Appliquer** (enregistre vos choix), **Valeurs recommandées**, **Ouvrir le dossier**, **Fermer**.
- Jeu ouvert : les changements sont pris en compte en quelques secondes.

## Onglet « Notes »

- **Vue** : NA (note sur 20), GEN (note sur 99) ou Désactivé
- **Moteur de calcul** : « HG22 + Purity + CAIOGRACO (recommandé) » ou « HG22 + Purity (référence v1) »
- **Gardiens** : « FM Match Lab (recommandé) » ou « Historique »
- **Calculer les notes automatiquement** : décoché, le calcul ne part qu'avec F9
- **Rythme** : chaque semaine, toutes les 2 semaines, chaque mois, tous les 3 mois, tous les 6 mois ou chaque année (temps du jeu)
- **Jour** : le jour du jeu où le calcul revient
- **Attendre avant de lancer** : de 5 à 60 secondes
- **Calcul discret** : ralentit pendant que vous utilisez la souris ou le clavier

Le calcul part aussi au premier lancement, sur une autre carrière ou si la date du jeu recule.

💡 Grande base ou simulation rapide ? Passez à « chaque mois » : un calcul peut durer 6 à 11 minutes.

## Onglet « Entraînement »

- **Entraînement automatique activé** : décoché au départ. Décochez-le en fin de saison.
- **Équipe 1** et **Équipe 2 (B / réserve)** : Match (suit les matchs), Physique, Semi-pro ou Désactivé
- **Jeunes (U18 à U23)** : Jeunes, Physique, Semi-pro ou Désactivé. Toutes les équipes de jeunes suivent le même choix.

Ce que font les choix :

- **Match** : le programme dépend du dernier match de la semaine précédente et des jours de match de la semaine. Trois matchs ou plus sans programme adapté : repos complet. Cas non prévu : rien n'est posé.
- **Physique**, **Semi-pro**, **Jeunes** : toujours le même programme.
- **Désactivé** : le mod ne touche pas à cette équipe.

Semi-pro : le programme `SEMI PRO` est installé avec le paquet. Si vous mettez le vôtre, gardez ce nom exact.

**Contrôle après envoi** : le mod vérifie les semaines posées et repose un programme disparu (2 fois au plus). Ce n'est pas un verrou : vous gardez la main.

⚠️ Sauvegardez la partie pour garder les programmes.

Les programmes sont dans `Documents\Sports Interactive\Football Manager 27\schedules`.

## Onglet « Colonnes et pastilles »

- Cochez les colonnes voulues : **Note (NA ou GEN)**, **Potentiel (MMAX / POT)**, **Rang (RG)**
- **Ajouter les colonnes d'elles-mêmes** aux tableaux de joueurs
- **Colorer les cellules** de ces colonnes
- **Aperçu rapide au survol** et **pastilles sur la fiche** : activables à part, avec Note, Potentiel et Rang au choix

Une colonne décochée est retirée. Recochée, elle revient à côté des autres ; sinon, **F11**.

## Onglet « Vue tactique »

Pour les joueurs du terrain et pour l'encadré « Remplaçants », choisissez séparément : afficher ou non, la note, le rang.

Une case « Afficher » décochée au lancement du jeu ne reprend effet qu'au lancement suivant.

## Onglet « Couleurs »

- **NA** : la couleur dépend du percentile du joueur (99 = parmi les 1 % meilleurs)
- **GEN** : couleurs par tranches de note
- **RG** : seuils d'origine S 95, A 85, B 60, C 35, D 15 (centiles dans le championnat), E en dessous
- **Conversion NA → GEN** : la correspondance entre les deux échelles
- **Remettre les couleurs d'origine** pour annuler vos essais

## Onglet « État et touches »

- **F9** : lancer ou arrêter le calcul des notes
- **F11** : ajouter nos colonnes au tableau affiché
- **Ne pas afficher la fenêtre BepInEx** : la fenêtre noire ne s'ouvre plus (le journal reste écrit)
- Vous y lisez le dernier calcul, le prochain, le nombre de joueurs notés et les programmes préparés pour l'équipe B et les jeunes
- **Actualiser** et **Ouvrir le journal du jeu**

## Petits soucis

- **Pas de colonnes** : vérifiez que la Vue n'est pas « Désactivé », puis F11 devant un tableau de joueurs.
- **Pas de notes** : ouvrez une liste de joueurs, appuyez sur F9, patientez, puis regardez l'onglet « État et touches ».
- **Aucun programme posé** : case d'entraînement cochée ? « Appliquer » cliqué ? Équipe pas sur « Désactivé » ?
- **Tout remettre** : bouton « Valeurs recommandées » (il ne change ni l'entraînement ni les couleurs), puis « Appliquer ».
