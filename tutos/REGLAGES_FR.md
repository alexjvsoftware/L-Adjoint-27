# Tuto 2 : régler L'Adjoint 27

Version d'essai v255 · Football Manager 27 version 27.2.0 · Windows

Tout se règle dans `Adjoint 27 - Reglages.exe`, dans le dossier du jeu. Au premier lancement, choisissez la langue (Français / English), puis trois questions préparent vos réglages (« Passer » est possible).

## La fenêtre

- **En haut** : le dossier du jeu (« Changer »), le lien « Nouvelle version » quand il y en a une, et la **recherche** : tapez un mot, par exemple « gardien », « calendrier » ou « f9 ». Les accents et les majuscules sont ignorés. Les réglages trouvés sont surlignés, un compteur apparaît sur chaque page concernée. **Échap** vide la recherche.
- **À gauche**, les pages : Entraînement, Calendrier, Notes, Seuils RG, Affichage dans le jeu, Couleurs, Force des équipes, État et touches, Crédits. Dessous : le thème (Comme Windows, Clair, Sombre) et la langue (Français / English).
- **En bas** : « Tout est appliqué » (vert) ou le nombre de changements à appliquer, puis **Fermer** et **Appliquer**. Rien n'est écrit tant que vous n'avez pas cliqué sur **Appliquer**.
- Jeu ouvert : les changements sont pris en compte en quelques secondes.

## Page « Entraînement »

Les réglages de cette page sont ceux de **la carrière chargée dans le jeu** (son nom est affiché) : chaque carrière garde les siens.

- **Entraînement automatique** : décochez-le en fin de saison.
- **Cette semaine** : pour chaque équipe, le programme de la semaine en cours et de la suivante, pourquoi (style, pré-saison, réglage…) et l'état (« Vérifié », « Posé, sans preuve »…), en direct. Jeu fermé : le dernier état connu.
- **Équipe 1** et **Équipe 2 (B / réserve)** : Match (suit les matchs), Physique, Semi-pro (saison ou préparation), Pré-saison (semaine 1, semaine 2, semaines 3 à 6) ou Désactivé
- **Jeunes (U18 à U23)** : Jeunes, Jeunes : mon programme, Physique, Semi-pro, Pré-saison ou Désactivé. Toutes les équipes de jeunes suivent le même choix.

Ce que font les choix :

- **Match** : le programme dépend du dernier match de la semaine précédente et des jours de match de la semaine. Trois matchs ou plus sans programme adapté : repos complet. Cas non prévu : rien n'est posé.
- **Physique**, **Semi-pro**, **Pré-saison**, **Jeunes** : toujours le même programme.
- **Désactivé** : le mod ne touche pas à cette équipe.

Les programmes SEMI PRO, SEMI PRO PREPA et les trois de pré-saison (PREP … AJV) sont installés avec le paquet. Pour « Jeunes : mon programme », créez dans le jeu un programme nommé exactement `MON YOUTH`.

**Style des semaines de match** (choix séparé pour l'équipe 1 et pour l'équipe 2 + jeunes) :

- **Progression maximale** : programmes Belle fiche, numérotés
- **Progression + victoire** : mêmes numéros, noms commençant par DEV

Il ne concerne que les équipes réglées sur « Match ».

**Pré-saison (équipe 1)** :

- **Pré-saison automatique de l'équipe 1** : le mod pose semaine 1, semaine 2, puis semaines 3 à 6, calées sur le premier match officiel de l'équipe 1 lu dans le jeu (il commence après la trêve de l'effectif, au plus six semaines avant ce match). Avec cinq semaines, la semaine 2 est sautée ; avec quatre ou moins, seulement les semaines 3 à 6. Dès la semaine du premier match officiel, le style choisi reprend. Semi-pro : SEMI PRO PREPA.
- **Début à la main (facultatif)** : une date JJ/MM/AAAA l'emporte toujours sur l'automatique. Une date trop ancienne bloque l'automatique (message en rouge) : videz-la pour revenir à l'automatique. Un début en dimanche ouvre la semaine suivante. La fatigue n'est pas prise en compte : si elle est forte, repoussez le début.
- **Garde** (éteinte au départ) : garde le programme du style si un match tombe un jour que la prépa ne prévoit pas (semaines 1 et 2 : aucun match ; semaines 3 à 6 : mercredi et dimanche).
- Si un des trois programmes manque dans le dossier des programmes, la fenêtre le dit.

**Contrôle après envoi** : le mod vérifie les semaines posées et repose un programme disparu (2 fois au plus). Ce n'est pas un verrou : vous gardez la main. Les programmes de pré-saison, semi-pro et les vôtres sont confirmés par leur nom, lu dans le calendrier du jeu.

Après le chargement d'une partie, le mod attend de reconnaître la carrière (12 à 90 secondes) avant de poser un programme.

⚠️ Sauvegardez la partie pour garder les programmes.

Les programmes sont dans `Documents\Sports Interactive\Football Manager 27\schedules`.

## Page « Calendrier »

Pour qu'une équipe suive un programme précis entre deux dates du jeu, quel que soit le style choisi dans « Entraînement ».

1. En haut, la **frise de la saison** : une ligne par équipe, chaque phase en bloc nommé, la date du jeu.
2. Choisissez l'**équipe**, puis cliquez (ou glissez) du **premier** au **dernier jour** dans les deux mois affichés. Les dates peuvent aussi se taper (JJ/MM/AAAA, fin comprise).
3. Choisissez le **programme** (et le **style** pour « semaines de match »), puis **Ajouter la phase**, puis **Appliquer**.
4. Une phase posée est une barre nommée : un clic l'ouvre pour la **modifier** (« Enregistrer les changements ») ou la **supprimer**. « Effacer les phases de la carrière choisie » et « Tout effacer » vident la liste.

Clavier : flèches, Entrée, Page préc./suiv., Origine (date du jeu), Échap.

Bon à savoir :

- Une phase s'applique aux semaines de lundi à dimanche qu'elle touche : les jours ajoutés sont hachurés.
- Deux phases de la même équipe ne peuvent pas se chevaucher.
- Une phase de l'équipe 1 l'emporte sur la pré-saison (hachurée elle aussi) ; un avertissement le signale.
- Sans phase, rien ne change. L'entraînement automatique doit être activé et l'équipe ne doit pas être sur « Désactivé ».
- Les programmes cités doivent exister dans le dossier des programmes du jeu.
- Les phases sont écrites dans `fm27_calendrier.txt` (dossier `BepInEx\config`).

## Page « Notes »

- **Calcul en cours** : barre d'avancement, temps restant et heure de fin (aussi dans le titre de la fenêtre).
- **Vue** : NA (note sur 20), GEN (note sur 99) ou Désactivé
- **Moteur de calcul** : « HG22 (test du 05/12) + Purity (recommandé) » ou « HG22 (ancien test) + Purity + CAIOGRACO »
- **Gardiens** : « FM Match Lab (recommandé) » ou « Historique »
- **Calculer les notes automatiquement** : décoché, le calcul ne part qu'avec F9
- **Rythme** : chaque semaine, toutes les 2 semaines, chaque mois, tous les 3 mois, tous les 6 mois ou chaque année (temps du jeu)
- **Jour** : le jour du jeu où le calcul revient
- **Attendre avant de lancer** : de 5 à 60 secondes
- **Calcul discret** : ralentit pendant que vous utilisez la souris ou le clavier ; décoché, il est vraiment coupé (pleine vitesse)

Le calcul part aussi au premier lancement, sur une autre carrière ou si la date du jeu recule.

💡 Grande base ou simulation rapide ? Passez à « chaque mois » : un calcul peut durer 6 à 11 minutes.

**Effectif relu chaque jour** (éteint au départ) : chaque jour de jeu, quand le jeu est au repos, les notes de votre équipe 1 sont relues et fusionnées dans le dernier calcul complet, sans tout recalculer. Les rangs RG sont recalculés.

- **Relire les notes de mon effectif chaque jour de jeu**
- **Championnat relu** : chaque semaine, chaque jour (plus long), seulement avec le calcul complet, ou manuellement (Maj+F9 dans le jeu)
- **Calcul complet imposé après** : 2 à 12 semaines
- **Relire aussi les autres équipes du club** (réserve, jeunes)
- **Colonne de condition (%)** de mon effectif

Un premier calcul complet est nécessaire d'abord (F9 ou automatique). Changer de carrière ou de réglages du calcul en demande un nouveau.

## Page « Seuils RG »

Le RG compare chaque joueur aux joueurs de son championnat qui ont le **même meilleur poste** (un poste de moins de 30 joueurs est comparé avec ses voisins).

- **Seuils RG de votre championnat** : la NA qu'il faut, poste par poste, pour chaque lettre (S, A, B, C, D), dans le championnat de l'équipe 1.
- **Niveau de l'équipe 1 par poste** : RG moyen, meilleur RG et NA moyenne de vos joueurs à chaque poste. Un poste à C ou moins est le premier à renforcer.
- **Joueurs placés à un autre poste** : choisissez un **joueur du club** (équipe 1, équipe B, jeunes ; joueurs de champ) et le **poste où il joue**. Il est classé parmi les joueurs de ce poste, sans changer le RG des autres. Case « Recalculer aussi la note, la NA et le POT au poste choisi » cochée d'office. La liste se remplit après le premier calcul complet.

Ces seuils valent pour le championnat de l'équipe 1 : pour un joueur de l'équipe B, un jeune ou un autre championnat, comparez sa NA.

## Page « Affichage dans le jeu »

- **Colonnes dans les tableaux** : Note (NA ou GEN), Potentiel (MMAX / POT), Rang (RG)
- **Titres des colonnes** : Français (NA, GEN, RG) ou Anglais (CUR, OVR, RNK ; POT ne change pas), pris en compte au lancement suivant du jeu
- **Ajouter les colonnes d'elles-mêmes** aux tableaux de joueurs ; **Colorer les cellules** de ces colonnes
- **Aperçu rapide** et **Fiche du joueur** (pastilles) : activables à part, avec Note, Potentiel et Rang au choix
- **Vue tactique** : pour les joueurs du terrain et pour l'encadré « Remplaçants », afficher ou non la note et le rang

Une colonne décochée est retirée. Recochée, elle revient à côté des autres ; sinon, **F11**. Une case « Afficher » décochée au lancement du jeu ne reprend effet qu'au lancement suivant.

**Colonne COND** : la condition (%) de votre effectif, de 0 à 100. Ajoutez-la depuis le menu des colonnes du jeu (catégorie « L'Adjoint 27 »), après avoir coché la case de condition dans la page « Notes ». Elle ne montre que votre effectif.

Nos colonnes se déplacent à la souris et gardent leur place au lancement suivant. **F11** les remet au début.

## Page « Couleurs »

- **NA** : la couleur dépend du percentile du joueur (99 = parmi les 1 % meilleurs)
- **GEN** : couleurs par tranches de note
- **RG** : seuils d'origine S 95, A 85, B 60, C 35, D 15 (centiles), E en dessous
- **Conversion NA → GEN** : la correspondance entre les deux échelles
- **Remettre les couleurs d'origine** pour annuler vos essais

## Page « Force des équipes »

Les équipes du championnat de chaque équipe du club, classées par la note moyenne de leur meilleur onze (4-3-3, chaque joueur à la place où il vaut le plus), avec les remplaçants et l'âge du onze. Votre club est surligné. Le classement apparaît après le prochain calcul complet, puis se met à jour à chacun.

## Page « État et touches »

- **Besoin d'aide ?** : **Copier le rapport pour l'aide** (court résumé, nom, chemins et adresses masqués, à coller vous-même sur Discord) et **Rapport complet (zip)…** (tous les journaux, masqués, montrés avant l'enregistrement). Rien n'est envoyé.
- **Touches dans le jeu** : **F9** lance ou arrête le calcul (Maj+F9 : championnat ; Ctrl+F9 : condition) ; **Touche du calcul** : F5 à F9 si F9 est pris par un autre mod ; **F11** ajoute nos colonnes au tableau affiché.
- **Vacances par touches** (voir plus bas)
- **Fenêtre BepInEx (la console noire)** : « Ne pas afficher la fenêtre BepInEx » (le journal reste écrit)
- **Notes** : le dernier calcul, le prochain, le nombre de joueurs notés ; **Actualiser** et **Ouvrir le journal du jeu**
- **Dossier et valeurs d'origine** : **Ouvrir le dossier des réglages** et **Valeurs recommandées** (notes et affichage d'origine ; ni l'entraînement ni les couleurs ; puis « Appliquer »)
- **Mises à jour** : « Chercher une nouvelle version à l'ouverture » (une seule demande à GitHub ; le jeu, lui, ne se connecte jamais)

## Vacances par touches (page « État et touches »)

- La case pour les activer, puis les touches de chaque durée (AltGr = Alt de droite)
- **Offres de transfert** : refusées au départ ; ou au prix demandé, ou toutes acceptées
- Joueurs listés seulement, tactique actuelle, sélection d'équipe : au choix
- Les touches ne postulent jamais à un poste
- Deux appuis : le premier affiche la date de retour, le second fait partir ; rien ne part le jour d'un match

## Petits soucis

- **Pas de colonnes** : vérifiez que la Vue n'est pas « Désactivé », puis F11 devant un tableau de joueurs.
- **Pas de notes** : appuyez sur F9, patientez, puis regardez la page « Notes ».
- **F9 ne fait rien, ou lance aussi un autre mod** : « Touche du calcul » sur F5 à F8.
- **Aucun programme posé** : case d'entraînement cochée ? « Appliquer » cliqué ? Équipe pas sur « Désactivé » ? Bonne carrière chargée ? Regardez « Cette semaine ».
- **La pré-saison ne part pas** : une date « Début à la main » trop ancienne bloque l'automatique : videz-la.
- **Calendrier sans effet** : l'entraînement automatique est-il coché ? Les dates sont-elles celles du jeu ? Le programme existe-t-il dans le dossier des programmes ?
- **Programmes absents, « Aucune sauv. créée » pour une tactique** : Windows bloque peut-être Documents ; le jeu et l'Adjoint utilisent alors `C:\Users\<vous>\Sports Interactive\Football Manager 27` (vos tactiques doivent y être).
- **Un jeune dépasse son POT** : normal pour environ 1 joueur sur 10. **Gardien sans POT** : normal avant 22 ans.
- **Tout remettre** : bouton « Valeurs recommandées » (il ne change ni l'entraînement ni les couleurs), puis « Appliquer ».
