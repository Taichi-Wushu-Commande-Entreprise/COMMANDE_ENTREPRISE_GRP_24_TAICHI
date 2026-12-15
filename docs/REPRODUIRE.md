# Reproduire nos productions

Ce document explique comment refaire, à partir de ce dépôt, tout ce que l'équipe a produit :

1. [la captation d'un mouvement](#1-captation) (mocap, semelles, EMG) ;
2. [l'intégration des données dans Unity](#2-intégrer-une-prise-dans-unity) et leur synchronisation ;
3. [une scène de mouvement](#3-créer-la-scène-dun-nouveau-mouvement) et [ses illustrations](#4-ajouter-une-illustration-feature) ;
4. [les vidéos MP4](#5-vidéos-mp4-du-mouvement-entier) envoyées au client, et [des captures d'écran](#6-captures-décran-à-des-instants-précis) ;
5. [les mesures chiffrées d'un mouvement](#7-mesures-chiffrées-dun-mouvement-csv) (CSV) ;
6. [le site web](#8-site-web-version-navigateur) (version navigateur sur itch.io).

Prérequis : l'installation du [README](../README.md#1-installation) (Unity 6000.6.5f1, Git LFS, Python pour les vidéos).

```
 Séance de captation                     Fichiers                                   Unity
 ───────────────────                     ────────                                   ─────
 OptiTrack (mocap)  ── export FBX ──►  Assets/DonneesPro/Optitrack/<prise>.fbx   ─┐
 Semelles Moticon   ── export TXT ──►  StreamingAssets/DonneesPro/Moticon/*.txt  ─┼─► REGLAGES_CAPTATION ─► scène
 EMG avant-bras     ── CSV        ──►  StreamingAssets/DonneesPro/EMG/*.csv      ─┘    (+ décalages de synchro)
                                                                                         │
                                       vidéos MP4 ◄── ExportImages + Outils/mp4.py ◄──────┤
                                       mesures CSV ◄── ExportMesures ◄────────────────────┤
                                       site itch.io ◄── Tai Chi > Version navigateur ◄────┘
```

---

## 1. Captation

Trois enregistrements sont faits **en même temps** sur la même personne, chacun avec son propre logiciel. Ils ne partagent pas
d'horloge : c'est le protocole de début de prise qui permet de les aligner ensuite.

### 1.1 Protocole d'une prise

1. Démarrer les trois enregistrements (mocap, semelles, EMG).
2. **Trois tours de poignet**, les deux bras ensemble : ils marquent l'EMG (contraction nette des avant-bras) et le mocap.
3. **Un saut**, pieds joints : il marque les semelles (pic de force à la réception) et le mocap (chevilles qui montent).
4. Le mouvement de Tai Chi, puis l'arrêt des trois enregistrements.

Ces gestes restent dans la prise : les illustrations ignorent tout ce qui précède la réception du saut (plus une seconde).
Sur Banlanchui2, par exemple : tours de poignet de 1 à 4,3 s, saut de 5,1 à 5,4 s.

### 1.2 Matériel et export

> **À compléter par l'équipe** : modèles, logiciels et réglages exacts utilisés pendant la séance.

| Capteur | Matériel / logiciel | Ce qu'il faut exporter | Format attendu par le projet |
|---|---|---|---|
| Mocap | OptiTrack, logiciel *Motive* (*à compléter : version, nombre de caméras, jeu de marqueurs*) | le squelette de chaque personne, en **FBX** | squelette OptiTrack standard (le projet impose sa pose de repos en T, voir 2.1) |
| Semelles | Moticon (*à compléter : modèle, application, fréquence*) | la prise en **texte** (`.txt`) | export texte Moticon : temps, 16 pressions par pied, forces totales, centre de pression |
| EMG | *à compléter : carte d'acquisition, électrodes et muscles* | un **CSV** par prise | `t_s,adc1_brut,adc2_brut` : temps en s, puis la valeur brute des deux voies (avant-bras gauche et droit), ici à 1000 Hz |

Nommer les fichiers de façon cohérente entre les trois capteurs (`Renping_Balanchui2.fbx`, `Renping_Balanchui2.txt`,
`Renping_banlanchui2.csv`…). La correspondance se règle ensuite dans la scène, donc les noms n'ont pas besoin d'être identiques.

---

## 2. Intégrer une prise dans Unity

Unity doit être **fermé** pendant qu'on copie des fichiers dans `Assets`, ou alors il faut attendre la fin de l'import avant de
toucher à la scène.

### 2.1 Mouvement (FBX)

Copier le FBX dans **`Assets/DonneesPro/Optitrack`**. Le script `Assets/Editor/ImportOptitrackPro.cs` règle l'import tout seul :

- squelette **Humanoid** (le mouvement se joue sur n'importe quel avatar Humanoid, ici Sophie et Andrew) ;
- positions d'origine conservées, pour que les deux personnes d'un duo restent placées l'une par rapport à l'autre ;
- **pose de référence imposée** : la pose en T du squelette OptiTrack. Sans ce réglage, Unity prendrait la première image de la
  capture comme pose de repos, et toute la prise serait décalée (poignets retournés). Ne pas la modifier dans *Rig > Configure* ;
- petits doigts reliés s'ils manquent.

Puis créer un **Animator Controller** dans `Assets/DonneesPro/Controleurs` (clic droit > *Create > Animator Controller*), y
glisser le clip du FBX comme état par défaut, et cocher *Loop Time* sur le clip (onglet *Animation* du FBX) pour qu'il tourne
en boucle.

### 2.2 Semelles et EMG

Copier le `.txt` des semelles dans **`Assets/StreamingAssets/DonneesPro/Moticon`** et le `.csv` EMG dans
**`Assets/StreamingAssets/DonneesPro/EMG`**. Ces fichiers sont lus pendant le Play (`InsolePlayback`, `LecteurEMG_Dual`), et
copiés automatiquement dans la version navigateur.

### 2.3 Synchronisation

Le décalage entre l'animation et chaque capteur est lu dans deux tables, une ligne par prise :

| Table | Colonnes | Signification |
|---|---|---|
| `StreamingAssets/DonneesPro/decalages_semelles.csv` | `fichier;decalage_s;reception_saut_s;fiabilite` | `temps_semelles = temps_animation + decalage_s` ; `reception_saut_s` = fin du saut dans l'animation |
| `StreamingAssets/DonneesPro/decalages_emg.csv` | `fichier;decalage_s;fiabilite` | `temps_EMG = temps_animation + decalage_s` |

Méthode utilisée pour les remplir :

- **Semelles** : on repère la réception du saut dans les deux enregistrements. Dans le FBX, c'est le moment où les chevilles
  retombent ; dans les semelles, c'est le pic de force. Le décalage est la différence des deux instants. On contrôle ensuite que
  chaque lever de pied du mocap tombe sur une décharge de la semelle. *Fiable* : saut net des deux côtés et contrôle d'accord ;
  *probable* : un seul des deux nets ; *incertain* : pas de saut dans les semelles (StyleChen).
- **EMG** : on compare l'activité EMG de chaque avant-bras (enveloppe du signal) aux mouvements des poignets et des mains dans le
  mocap (tours de poignet surtout), et on retient le décalage qui les fait le mieux coïncider. *Fiable* : les deux bras donnent
  la même valeur ; *incertain* : à vérifier à l'œil.

Pour une nouvelle prise, ajouter sa ligne dans chaque table. Si la valeur est douteuse, on peut la régler à la main dans la scène
(voir 3) : décocher `decalageEMGAuto` puis régler `decalageEMG`, ou bien régler `ajustementSemelles` (ou décocher
`synchroSemellesAuto` pour revenir à la détection du saut au Play). Pour vérifier une synchro, utiliser la pause et la barre de
temps pendant le Play : au moment du saut, les deux halos doivent s'allumer quand les pieds touchent le sol.

Réserves connues : `EnroulerLaSoie` a un EMG beaucoup plus court que le mouvement ; le partenaire des duos n'a aucun capteur ;
dans `Duo_PingYuan`, le poignet droit du partenaire est mal capté après 28 s (corrigé par la feature
`Correction_Poignet_Mathias`).

---

### 2.4 Fin des gestes de synchronisation

Les tours de poignet et le saut du début (1.1) ne servent qu'à la synchronisation. Pendant le Play et sur le site, le bouton
**« Début : gestes de synchro montrés / sautés »** (sous Pause) permet de les sauter : la lecture commence alors, et reprend à
chaque boucle, à la fin de ces gestes, et la barre de temps commence là. Sur le site, c'est le visiteur qui choisit avec ce
bouton ; l'outil du site (section 8) ne fixe que l'état au chargement.

Cette fin est trouvée automatiquement : **réception du saut + 0,5 s** (la réception est dans `decalages_semelles.csv`, ou
cherchée au Play) : le saut vient toujours après les tours de poignet. Une prise sans saut n'a pas de fin automatique (le
bouton « Début » n'apparaît pas) : la régler à la main, voir ci-dessous. Après le saut, la personne reste souvent immobile quelques secondes dans la posture de départ : cela fait partie du
mouvement, ce n'est pas coupé.

Pour corriger une scène où l'automatique se trompe : objet `REGLAGES_CAPTATION`, champ **Fin Synchro** (en secondes
d'animation ; `-1` = automatique). Repérer l'instant avec la pause et la barre de temps.

**Gestes de synchronisation à la fin d'une prise.** Certaines prises refont les tours de poignet (bras écartés) après le
mouvement : ils ne servent à rien et sont **coupés à l'import du FBX**, ce qui les retire partout (Play, site, vidéos, analyses
des features). La coupe se règle dans la table `Fins` de `Assets/Editor/ImportOptitrackPro.cs` (nom du FBX, fin en secondes),
puis augmenter le numéro de `GetVersion()` pour faire réimporter les captures. **Ne pas couper dans l'Inspector du FBX** : cet
outil reconstruit le clip à chaque import et effacerait la coupe. Le clip reste le même, les contrôleurs et les scènes le
retrouvent sans rien changer. Les données des semelles et de l'EMG n'ont pas à être coupées.

| Prise | Fin d'origine | Coupée à | Ce qui a été retiré |
|---|---|---|---|
| `Renping_Banlanchui2` | 32,9 s (image 3949) | 24,0 s (image 2880) | tours de poignet bras écartés, de 24,4 s à la fin |

Vérifié le 14/12/2026 sur les 10 prises du site (captures de la fin et mesure de la torsion des avant-bras) : seule
`Banlanchui2` en avait. À la fin de `OiseauQuiSEtire2` et `StyleChen2`, la personne sort de la zone en marchant : ce n'est
pas de la synchronisation, ce n'est pas coupé.

## 3. Créer la scène d'un nouveau mouvement

Les scènes existantes ont été construites une fois pour toutes ; le plus simple est d'en **dupliquer une** proche (solo ou duo).

1. Dans `Assets/Scenes/Captation`, sélectionner une scène (par exemple `Banlanchui2.unity`), **Ctrl+D**, renommer la copie.
2. L'ouvrir, sélectionner l'objet **`REGLAGES_CAPTATION`** et remplir dans l'Inspector :
   - `mouvement` : le clip du nouveau FBX ;
   - `fichierSemelles` et `fichierEMG` : chemins relatifs à `StreamingAssets` (ex. `DonneesPro/Moticon/Renping_X.txt`) ;
   - `hauteurPersonnage` : à ajuster si les pieds flottent ou s'enfoncent dans le sol ;
   - pour un duo : `partenaire` (l'Animator du second personnage).
3. Mettre le nouveau contrôleur d'animation (2.1) sur l'Animator du personnage.
4. Sous `Features`, garder ou décocher les illustrations voulues (voir 4).
5. Ajouter la scène au menu : dans `Assets/Editor/ScenesCaptation.cs`, copier une ligne `[MenuItem("Mouvements/…")]` et
   l'adapter. Le menu `M` du Play liste tout seul les scènes du dossier.
6. Enregistrer (**Ctrl+S**), Play, vérifier la synchro (2.3).

---

## 4. Ajouter une illustration (feature)

Règle du projet : tout ce qui s'affiche en plus du personnage est un **prefab** de `Assets/Features`, posé comme enfant de
l'objet `Features` de la scène, et décocher cet enfant doit faire disparaître tout son effet.

1. Écrire le script dans `Assets/Scripts`. Au démarrage, trouver le personnage avec
   `FindAnyObjectByType<ReglagesCaptation>()` (voir le tableau « Données disponibles » du README). Tout ce qu'il crée est enfant
   de son objet ; ce qu'il modifie ailleurs (matériau, caméra) est remis en état dans `OnDisable`.
2. Créer un objet vide, y mettre le script, le glisser dans `Assets/Features` pour en faire un prefab, le supprimer de la scène.
3. Ouvrir la scène de chaque mouvement concerné, **`Tai Chi > Ajouter une feature à la scène ouverte...`**, choisir le prefab,
   enregistrer.
4. Vérifier en Play : cocher / décocher la feature, attendre que le mouvement reboucle, essayer aussi sur un duo.

Les instants du mouvement utiles aux illustrations (pics de vitesse de la main, phases d'appui) sont calculés au démarrage par
`AnalyseMouvement` : s'en servir plutôt que de figer des temps dans le code, pour que la feature marche sur une autre prise.

---

## 5. Vidéos MP4 du mouvement entier

Les vidéos envoyées au client montrent **toute la prise** (du début jusqu'au rebouclage), à 30 images/s, en 1280 x 720, avec
la carte de pression. Elles se font en deux temps, **Unity fermé**.

### 5.1 Images : outil `ExportImages.Filmer`

Unity est lancé en ligne de commande, ouvre la scène, attend 45 s (fin des tâches de démarrage), lance le Play et enregistre une
image à chaque pas de 1/30 s du mouvement, quelle que soit la vitesse de l'ordinateur, puis se ferme tout seul.

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe" -batchmode -projectPath "<dossier du projet>" -logFile "<dossier>\film.log" -executeMethod ExportImages.Filmer -tcScene Assets/Scenes/Captation/Banlanchui2.unity -tcDebut 0 -tcFin 999 -tcFps 30 -tcLargeur 1600 -tcJpg 1 -tcSortie "<dossier des images>"
```

| Paramètre | Rôle |
|---|---|
| `-tcScene` | scène à filmer (chemin depuis le dossier du projet) |
| `-tcDebut`, `-tcFin` | intervalle du mouvement en secondes ; `0` et `999` = toute la prise |
| `-tcFps` | images par seconde (30 pour nos vidéos) |
| `-tcLargeur` | largeur des images (hauteur en 16:9) ; 1600 puis réduction à 1280 donne des bords plus nets |
| `-tcJpg 1` | images JPG (plus légères) au lieu de PNG |
| `-tcActiver`, `-tcDesactiver` | features à cocher / décocher pour ce film seulement, séparées par des virgules (ex. `-tcDesactiver Fleuve_Energie`) ; la scène n'est pas modifiée |
| `-tcSortie` | dossier des images (`frame_00000.jpg`, ...) |

Ne mettre ni `-quit` ni `-nographics` : l'outil a besoin de la carte graphique et quitte seul (code 0 = fini). Suivre
l'avancement ou chercher une erreur dans le fichier `-logFile` (lignes `[Export]`).

### 5.2 Assemblage : `Outils/mp4.py`

```powershell
pip install pillow imageio-ffmpeg
python Outils/mp4.py "<dossier des images>" banlanchui2.mp4 30 0 "Banlanchui 2" 1280 20
```

Arguments : dossier des images, fichier de sortie, images par seconde, instant de la première image (s, affiché en haut de la
vidéo), légende, largeur finale (1280), qualité `crf` (20 ; plus petit = meilleur et plus lourd). ffmpeg est fourni par
`imageio-ffmpeg`, rien d'autre à installer.

Sans Python, on peut aussi filmer la vue *Game* pendant le Play avec un enregistreur d'écran (*Unity Recorder*, OBS) ; la vidéo
sera moins régulière.

---

## 6. Captures d'écran à des instants précis

Même principe que les vidéos, avec une image par instant demandé :

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe" -batchmode -projectPath "<dossier du projet>" -logFile "<dossier>\captures.log" -executeMethod ExportImages.Capturer -tcScene Assets/Scenes/Captation/SaisieLaQueueDeLOiseau.unity -tcTemps 20,27 -tcSortie "<dossier>"
```

`-tcTemps` : instants du mouvement en secondes, séparés par des virgules. Les images s'appellent `<scène>_<temps>s.png`. Les
paramètres `-tcActiver` / `-tcDesactiver` marchent aussi.

---

## 7. Mesures chiffrées d'un mouvement (CSV)

Pour étudier un mouvement avec des chiffres (rapport, idée d'illustration), `ExportMesures.Exporter` écrit une ligne toutes les
1/30 s, du début de la prise jusqu'au rebouclage :

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe" -batchmode -projectPath "<dossier du projet>" -logFile "<dossier>\mesures.log" -executeMethod ExportMesures.Exporter -tcScene Assets/Scenes/Captation/StyleChen2.unity -tcSortie "<dossier>\stylechen2.csv"
```

| Colonnes | Contenu |
|---|---|
| `t` | instant du mouvement (s) |
| `hx,hy,hz` | position du bassin (m) |
| `yawBassin`, `yawEpaules` | orientation horizontale du bassin et de la ligne des épaules (°) |
| `mgx…mgz`, `mdx…mdz` | position de la main gauche, droite (m) |
| `pgx…pgz`, `pdx…pdz` | position du pied gauche, droit (m) |
| `torsionG`, `torsionD` | rotation de chaque main autour de l'avant-bras (°) |
| `normG`, `normD` | part du poids du corps sur chaque pied (0 à 1 environ) |
| `forceG`, `forceD` | force sous chaque pied (N) |
| `copGx…copDy` | centre de pression de chaque pied (-0,5 à 0,5 ; x vers l'intérieur, y vers les orteils) |
| `saut` | fin du saut de synchronisation dans l'animation (s), la même sur toutes les lignes : ignorer les lignes où `t` est plus petit (gestes de synchronisation) |

Le fichier s'ouvre dans un tableur (séparateur virgule, point décimal) ou en Python (`pandas.read_csv`).

---

## 8. Site web (version navigateur)

Le site <https://taichi-3d.itch.io/taichi-captation> est la version WebGL du projet : les mouvements choisis, avec la caméra
libre, la pause, la barre de temps, le bouton « Début » (montrer ou sauter les gestes de synchronisation), le masquage des
effets et l'export vidéo. Mode d'emploi pour les visiteurs : [`GUIDE_SITE.md`](GUIDE_SITE.md). Mettre le site sur un autre site web (dossier + cadre `<iframe>`) : [`INTEGRER_SUR_UN_SITE.md`](INTEGRER_SUR_UN_SITE.md) ; la page `index.html` est retouchée à chaque construction pour remplir son cadre (`PleinCadre` dans `ConstructionWeb`).

L'export vidéo du site filme l'image du navigateur avec son enregistreur intégré (`MediaRecorder`), en temps réel : MP4 sur
Chrome, Edge et Safari, WebM sur Firefox (`Assets/Plugins/WebGL/EnregistrementVideo.jslib`, appelé par
`ControlesLecture`). Pour des vidéos parfaitement fluides quelle que soit la machine, préférer `ExportImages` (section 5), qui
calcule chaque image.

Une seule fois : installer le module **WebGL Build Support** de Unity 6000.6.5f1 (Unity Hub > *Installs* > roue dentée de
la version > *Add modules*).

1. **Créer le site et son zip** : dans Unity, menu **`Tai Chi > Version navigateur (WebGL)`**. Une fenêtre s'ouvre :
   - **cocher les mouvements** à mettre sur le site (`Banlanchui2` est la scène d'arrivée si elle est cochée). Par défaut :
     les « 2 », plus les deux `Duo_SiZhengShou` et les mouvements qui n'ont qu'une prise ;
   - **« Commencer chaque mouvement après les gestes de synchronisation »** (coché par défaut) : chaque mouvement démarre
     après les tours de poignet et le saut du début (voir 2.4) ; le visiteur peut les remettre avec le bouton « Début » ;
   - *Construire le site*. Compter 5 à 15 minutes (plus la première fois). À la fin, l'Explorateur s'ouvre sur le zip :
     **`Builds/TaiChi_Web_itchio.zip`**.

   Le choix est retenu dans `ProjectSettings/SiteWeb.json` : la fenêtre le retrouve la fois suivante, et il est partagé avec
   l'équipe par la gestion de versions. L'outil fait tout le reste lui-même :
   - il passe en qualité « PC » et règle la compression attendue par itch.io ;
   - il copie les données des capteurs là où le navigateur peut les lire ;
   - il écrit le zip au bon format : `index.html` à la racine, chemins avec des `/` ;
   - il remet le projet sur sa plateforme d'avant (Windows).
2. **Mettre en ligne** sur itch.io (compte du projet) : *Edit game*, supprimer l'ancien zip, *Upload files* avec le nouveau,
   cocher *This file will be played in the browser*, puis *Save*. Le site est à jour quelques secondes après.

Ne pas refaire le zip à la main avec « Compresser » de Windows : il écrit parfois des chemins avec des `\`, et itch.io affiche
alors une page grise.

Variante sans ouvrir l'éditeur (Unity fermé), pour la même chose en une commande, avec le choix retenu dans
`ProjectSettings/SiteWeb.json` :

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe" -batchmode -quit -projectPath "<dossier du projet>" -buildTarget WebGL -executeMethod ConstructionWeb.Construire -logFile "<dossier>\web.log"
```

Tester le site avant de l'envoyer (facultatif, avec Python) : `python -m http.server 8000` dans `Builds/Web`, puis ouvrir
<http://localhost:8000>.

---

## 9. Outils déjà appliqués (ligne de commande)

Ces outils ont modifié toutes les scènes une fois ; elles sont à jour dans le dépôt. Ils ne servent qu'à refaire ces étapes, par
exemple sur une nouvelle scène dupliquée d'une ancienne version. Unity fermé :

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe" -batchmode -quit -projectPath "<dossier du projet>" -logFile "<dossier>\outil.log" -executeMethod <Outil>
```

| `<Outil>` | Ce qu'il fait |
|---|---|
| `AvatarSophie.Auto` | règle l'import de `Modeles/Sophie.fbx`, la découpe (avant-bras pour la couleur EMG, pieds) et la met à la place du personnage dans toutes les scènes, avec tous ses liens |
| `FeaturesClient.Auto` | ajoute les illustrations demandées par le client (pieds fixes, oiseau, montée en puissance, fil et machine de soie) aux scènes concernées, sans toucher aux réglages existants |
| `CadrageClient.Auto` | resserre le cadrage de la caméra et ajoute la feature `Vue_Double` (décochée) |
| `CorrectionsDuos.Auto` | rend ses couleurs au partenaire des duos et pose la correction du poignet dans `Duo_PingYuan` |

---

## 10. Pièges connus

| Problème | Cause | Solution |
|---|---|---|
| Unity refuse de se lancer en ligne de commande | le projet est déjà ouvert dans l'éditeur | fermer l'éditeur (un projet ne s'ouvre pas deux fois) |
| Captures ou vidéo pleines d'erreurs `NullReferenceException` | scripts modifiés pendant que Unity tournait : rechargement en plein Play | ne pas modifier de script pendant un export ; relancer |
| Après un clone, la première capture ou vidéo n'a ni couleurs EMG ni spirale | à la toute première ouverture, Unity recompile pendant le Play (même piège que la ligne précédente) | ouvrir une fois le projet et attendre la fin de l'import, ou relancer l'export : la deuxième fois, tout est en place |
| Personnage figé dans les images | Animator en *Cull Update Transforms* hors écran | les outils d'export passent l'Animator en *Always Animate* ; à faire aussi dans un nouvel outil |
| Poignets retournés, doigts tordus | pose de référence prise sur la première image du FBX | laisser `ImportOptitrackPro` régler l'import (2.1) |
| Halos décalés par rapport aux pas | décalage des semelles faux | corriger `decalages_semelles.csv` ou `ajustementSemelles` (2.3) |
| Modèles roses ou FBX illisibles après un clone | Git LFS absent au moment du clone | `git lfs install` puis `git lfs pull` |
| Page grise sur itch.io | zip refait à la main avec des chemins `\` | envoyer le zip créé par le menu `Tai Chi > Version navigateur` |
