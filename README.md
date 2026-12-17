# Tai Chi : visualisation 3D de captations (mocap, semelles, EMG)

Projet Unity de l'équipe **COMMANDE ENTREPRISE, groupe 24** (IMT, 2026-2027). Il rejoue en 3D des mouvements de Tai Chi
captés sur une personne experte, et y superpose ce que les capteurs ont mesuré :

- **mouvement** du corps entier (capture OptiTrack, rejouée sur un avatar) ;
- **pression sous les pieds** (semelles Moticon, 16 capteurs par pied) : halos au sol et carte de pression ;
- **activité des muscles des avant-bras** (EMG, deux voies) : couleur des avant-bras ;
- **illustrations** demandées par le client pour certains mouvements (oiseau sur la main, fil de soie, spirales du pied à
  la main, pieds fixes au moment d'émettre la force…). Chaque illustration se coche ou se décoche.

Version navigateur (caméra libre, pause, barre de temps, export vidéo) : <https://taichi-3d.itch.io/taichi-captation>,
mode d'emploi dans [`docs/GUIDE_SITE.md`](docs/GUIDE_SITE.md) ; pour la mettre sur un autre site (par exemple celui du client) :
[`docs/INTEGRER_SUR_UN_SITE.md`](docs/INTEGRER_SUR_UN_SITE.md).

**Reproduire nos résultats** (nouvelle captation, vidéos, mesures, site) : voir [`docs/REPRODUIRE.md`](docs/REPRODUIRE.md).

> Les captations sont celles d'une personne réelle, confiées par le client.
> Elles servent à reproduire ce projet : ne pas les réutiliser ailleurs (`Assets/DonneesPro`, `Assets/StreamingAssets/DonneesPro`)
> sans l'accord du client.

---

## 1. Installation

| Outil | Version | Pour quoi |
|---|---|---|
| [Unity Hub](https://unity.com/download) + **Unity 6000.6.5f1** (module *WebGL Build Support* pour le site) | exactement celle-ci | ouvrir le projet |
| [Git](https://git-scm.com/) et **[Git LFS](https://git-lfs.com/)** | récentes | les modèles 3D, mouvements et textures sont stockés avec Git LFS |
| Python 3 + `pip install pillow imageio-ffmpeg` | 3.10 ou plus | facultatif : assembler les vidéos MP4 |

```powershell
git lfs install
git clone https://github.com/daumariecolin-cheeFLame/COMMANDE_ENTREPRISE_GRP_24_TAICHI.git
```

Puis, dans Unity Hub : **Add > Add project from disk**, choisir le dossier cloné, l'ouvrir avec Unity 6000.6.5f1.
La première ouverture prend plusieurs minutes (Unity reconstruit son dossier `Library`).

Si les modèles apparaissent roses ou absents, ou si Unity signale des fichiers FBX illisibles : Git LFS n'était pas installé au
moment du clone. Lancer `git lfs pull` dans le dossier du projet, puis rouvrir Unity.

## 2. Utilisation dans Unity

1. Ouvrir un mouvement avec le menu **`Mouvements`** (barre de menus de Unity).
2. Appuyer sur **Play**. Le mouvement tourne en boucle.

| Commande (pendant le Play) | Effet |
|---|---|
| Bouton **Pause** en haut à droite, ou **Espace** | pause / lecture ; la caméra reste libre en pause |
| Bouton **Début** (sous Pause) | montrer ou sauter les gestes de synchronisation du début (tours de poignet, saut) |
| Bouton **Effets visuels** | masquer toutes les features (mouvement brut) ou les réafficher |
| Bouton **Choisir les effets...** | une case par feature du mouvement affiché (même effet que les cases de la hiérarchie) |
| Bouton **Réglages...** | un curseur par feature réglable (taille, épaisseur, réactivité) ; ne modifie pas la scène, voir `Assets/Scripts/ReglagesEffets.cs` |
| **Barre de temps** en bas | aller directement à un instant du mouvement |
| Clic droit + glisser | tourner autour de la personne |
| Molette / clic molette + glisser | zoomer / déplacer le point visé |
| **1** face, **2** profil droit, **3** dos, **4** profil gauche, **5** dessus | vues prédéfinies |
| F / Tab | recentrer / suivre ou non la personne |
| **H** | aide complète de la caméra |
| **M** | menu des mouvements (en haut de l'écran) |

Tout marche aussi en pause. Cliquer d'abord dans la vue *Game* pour que le clavier y soit pris en compte.

Pour faire une vidéo d'un mouvement : outil `ExportImages` ([`docs/REPRODUIRE.md`](docs/REPRODUIRE.md), section 5).

### Les mouvements (`Assets/Scenes/Captation`)

Banlanchui, Duo_PingYuan, Duo_SiZhengShou, EnroulerLaSoie, OiseauQuiSEtire, SaisieLaQueueDeLOiseau, StyleChen, StyleWu,
StyleYang24. Un mouvement capté deux fois existe en deux scènes (`Banlanchui` et `Banlanchui2`…) : **la « 2 » est la
meilleure prise**, c'est celle sur laquelle les illustrations ont été faites. Dans les duos, seule la personne principale
porte les capteurs ; le partenaire n'a que le mouvement.

### Les illustrations (« features »)

Dans chaque scène, tout ce qui s'affiche en plus du personnage est un enfant de l'objet **`Features`** (hiérarchie). Décocher
un enfant fait disparaître tout son effet, avant comme pendant le Play.

| Feature | Ce qu'elle montre |
|---|---|
| `Halos_Pieds` | halo au sol sous chaque pied, selon la force d'appui et le centre de pression |
| `Carte_Pression` | les 16 capteurs de chaque semelle (en bas à gauche de l'écran) |
| `Couleurs_EMG_Bras` | couleur des avant-bras selon l'activité musculaire |
| `Spirale_PiedMain` | spirale du pied d'appui vers la main opposée |
| `Fleuve_Energie` | flèches lumineuses du pied vers la main |
| `Pieds_Fixes` | pieds immobiles au moment d'émettre la force (Banlanchui2) |
| `Oiseau_Main`, `Montee_Puissance` | oiseau posé sur la main qui s'envole au relâchement, lueur qui monte vers les mains (Saisir la queue de l'oiseau) |
| `Fil_De_Soie`, `Machine_Soie` | fil qui suit le bout des doigts, roue qui l'enroule (Enrouler la soie 2) |
| `Taille_Dantian` | anneaux autour du bassin et des épaules |
| `Vue_Double` | écran partagé avec un second angle de vue |
| `Correction_Poignet_Mathias` | corrige le poignet mal capté du partenaire à la fin de Duo_PingYuan |

Les réglages de chaque feature sont dans l'Inspector (prefab dans `Assets/Features`, ou objet de la scène pour un réglage
propre à un mouvement).

## 3. Organisation du projet

| Dossier | Contenu |
|---|---|
| `Assets/Scenes/Captation` | une scène par mouvement |
| `Assets/DonneesPro/Optitrack` | mouvements captés (FBX OptiTrack), importés automatiquement par `Assets/Editor/ImportOptitrackPro.cs` |
| `Assets/DonneesPro/Controleurs` | un contrôleur d'animation par mouvement |
| `Assets/StreamingAssets/DonneesPro` | semelles (`Moticon/*.txt`), EMG (`EMG/*.csv`), tables de synchronisation (`decalages_*.csv`) |
| `Assets/Scripts` | scripts du Play (lecteurs de données, features, caméra, commandes de lecture) |
| `Assets/Editor` | outils d'éditeur (menus `Tai Chi` et `Mouvements`, exports en ligne de commande) |
| `Assets/Features` | un prefab par feature |
| `Assets/Modeles` | avatars : Sophie (personne principale), Andrew (partenaire des duos) |
| `Assets/Dojo` | décor (salle de Tai Chi) |
| `Outils` | script Python d'assemblage des vidéos MP4 |
| `docs` | documentation pour reproduire nos productions |

Chaque scène a un objet **`REGLAGES_CAPTATION`** (script `ReglagesCaptation`) qui réunit le mouvement, le fichier des semelles,
le fichier EMG, la hauteur du personnage et les décalages de synchronisation. Tous les lecteurs de données et les features le
lisent : pour changer de prise, c'est le seul endroit à modifier.

### Données disponibles pour une nouvelle feature

| Source | Accès | Contenu |
|---|---|---|
| Squelette | `ReglagesCaptation.animator` (et `.partenaire` dans les duos) | Avatar Humanoid : `GetBoneTransform(HumanBodyBones.…)`, en mètres, sol à `y = 0` |
| Semelles | `ReglagesCaptation.semelles` (`InsolePlayback`) | force et part du poids de chaque pied, centre de pression, 16 pressions par pied, fin du saut de synchro |
| EMG | `ReglagesCaptation.emg` (`LecteurEMG_Dual`) | activité des avant-bras gauche et droit (unités brutes, maximum de la prise pour normaliser) |

Règles pour une nouvelle feature : la faire en **prefab** dans `Assets/Features`, trouver le personnage au démarrage par
`FindAnyObjectByType<ReglagesCaptation>()`, tout créer comme enfant du prefab, remettre en état dans `OnDisable` ce qu'elle
modifie ailleurs, et l'ajouter à une scène avec **`Tai Chi > Ajouter une feature à la scène ouverte...`**.

### Menus de l'éditeur

| Menu | Rôle |
|---|---|
| `Mouvements > …` | ouvrir la scène d'un mouvement |
| `Tai Chi > Ajouter une feature à la scène ouverte...` | poser un prefab de `Assets/Features` sous `Features` |
| `Tai Chi > Ranger les Features (toutes les scènes)` | ranger sous `Features` les ajouts qui n'y sont pas |
| `Tai Chi > Version navigateur (WebGL)` | choisir les scènes du site (choix retenu), puis construire le site et son zip pour itch.io (`Builds/TaiChi_Web_itchio.zip`) |

Les outils qui ont transformé toutes les scènes une fois pour toutes (avatar Sophie, illustrations du client, cadrage,
couleurs des duos) ne sont plus dans le menu : ils sont déjà appliqués. Leur code reste dans `Assets/Editor` et se relance en
ligne de commande (voir `docs/REPRODUIRE.md`, section 9). Les exports d'images et de mesures sont aussi en ligne de commande
(sections 5 à 7).

## 4. Gestion de versions

Le projet vit à deux endroits :

| Où | Pour qui | Contenu |
|---|---|---|
| **Unity Version Control** (dépôt `My project (1)/Commande_Entreprise`, organisation Unity Cloud de l'équipe) | l'équipe, au quotidien | tout le projet, essais compris |
| **Ce dépôt git** (GitHub, privé) | livraison, reprise du projet par d'autres | seulement ce qui sert aux scènes de captation |

### 4.1 Rejoindre le projet sur Unity Version Control

1. **Être invité** : un membre de l'équipe ouvre <https://cloud.unity.com>, choisit l'organisation du projet, puis
   *Administration > Members > Add members*, avec l'adresse du compte Unity de la personne. Il lui donne ensuite accès au dépôt :
   *DevOps > Version Control > Repositories > Commande_Entreprise > Permissions*, rôle au moins *Contributor*.
2. **Installer** [Unity Hub](https://unity.com/download), se connecter avec ce compte Unity, et installer **Unity 6000.6.5f1**
   (onglet *Installs*).
3. **Récupérer le projet** : dans Unity Hub, *Projects > Add > Add project from repository*. Choisir l'organisation et le dépôt
   `Commande_Entreprise`, puis un dossier local. Hub télécharge le projet et l'ouvre. Autre possibilité : l'application
   **Unity Version Control** (client « Plastic ») installée à part, *Workspaces > New workspace* sur le même dépôt.
4. **Au quotidien**, dans Unity : *Window > Unity Version Control* (ou l'application Unity Version Control) :
   - **Update workspace** avant de commencer, pour avoir le travail des autres ;
   - **Check in** seulement les fichiers liés à son travail, avec un commentaire clair, jamais « tout » sans regarder ;
   - ne pas modifier un fichier `.unity` ou `.prefab` à la main pendant que Unity est ouvert ;
   - un conflit sur une scène se règle en gardant l'une des deux versions puis en refaisant l'autre modification dans Unity :
     les scènes ne se fusionnent pas bien.

Le fichier `ignore.conf` (à la racine) dit à Unity Version Control quoi ignorer : `Library`, `Temp`, les compilations… et le
dossier `.git`.

### 4.2 Mettre à jour ce dépôt git

Ce dépôt est une copie propre du projet : il ne contient que ce qui sert aux scènes de captation (pas les scènes d'essai
GetStarted / MarcoTest1, ni les tutoriels Unity). Après un *Update workspace* qui apporte des changements à livrer, dans le
dossier du projet :

```powershell
git add .
git commit -m "Ce qui a changé"
git push
```

Le `.gitignore` liste précisément ce qui est gardé : **un nouveau dossier sous `Assets` doit y être ajouté**
(`!/Assets/<dossier>/`), sinon git l'ignore. Les nouveaux scripts, features et scènes de captation sont pris automatiquement.
Vérifier avec `git status` avant chaque commit.

## 5. Crédits

- Captations : réalisées par l'équipe avec le client (mocap OptiTrack, semelles Moticon, EMG).
- Avatar **Sophie** : modèle [Mixamo](https://www.mixamo.com/) (Adobe), découpé dans le projet (avant-bras, pieds).
- Avatar **Andrew** et décor du dojo : *à compléter (origine et licence)*.
- Moteur : Unity 6, Universal Render Pipeline, Input System.
