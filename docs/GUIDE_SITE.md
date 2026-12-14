# Guide du site : Tai Chi en 3D

Adresse : <https://taichi-3d.itch.io/taichi-captation>

Le site rejoue en 3D des mouvements de Tai Chi captés sur une personne experte, avec ce que des capteurs ont mesuré pendant
le mouvement : la pression sous les pieds et l'activité des muscles des avant-bras. On peut tourner autour de la personne,
mettre en pause, aller à un instant précis, masquer les effets et enregistrer une vidéo.

---

## 1. Ouvrir le site

- Navigateur conseillé : **Chrome ou Edge** récents, sur un ordinateur (pas sur téléphone). Firefox et Safari marchent aussi.
- Cliquer sur *Run game* si la page le demande. Le premier chargement prend une à quelques minutes (environ 80 Mo) ; les
  suivants sont plus rapides.
- Le bouton en bas à droite de la page d'itch.io met le site **en plein écran** : conseillé, l'image est plus grande et plus
  nette (y compris dans les vidéos enregistrées).
- **Cliquer une fois dans l'image** avant d'utiliser le clavier.

## 2. Ce que l'on voit

| À l'écran | Ce que c'est |
|---|---|
| La personne | le mouvement capté (caméras de capture de mouvement), rejoué sur un avatar |
| Halo au sol sous chaque pied | la force d'appui de ce pied : plus il est grand et lumineux, plus le pied porte de poids ; sa position suit le centre de pression |
| Carte en bas à gauche (« Pression plantaire ») | les 16 capteurs de chaque semelle : jaune / orange = forte pression ; le point blanc = centre de pression ; le pourcentage = part du poids sur ce pied |
| Couleur des avant-bras | l'activité des muscles de l'avant-bras (EMG) : blanc = au repos, rouge = contraction forte |
| Illustrations propres à certains mouvements | spirale du pied à la main, flèches lumineuses, oiseau posé sur la main, fil de soie, anneaux autour du bassin… |

Les illustrations aident à voir une idée du mouvement (d'où part la force, où elle va) ; ce ne sont pas des mesures, sauf la
pression et l'activité musculaire.

## 3. Commandes

Tout marche aussi **en pause** (caméra, barre de temps, boutons).

### Boutons (en haut à droite)

| Bouton | Effet |
|---|---|
| **Pause / Lecture** (ou touche **Espace**) | arrête ou relance le mouvement |
| **Début : gestes de synchro sautés / montrés** | au début de chaque prise, la personne fait trois tours de poignet puis un petit saut : ils servent seulement à caler les capteurs entre eux. « Sautés » : chaque mouvement commence juste après ; « montrés » : on voit la prise entière |
| **Effets visuels : affichés / masqués** | « masqués » : il ne reste que la personne et le décor (mouvement brut), sans halos, carte, couleurs ni illustrations |
| **Choisir les effets...** | ouvre la liste des effets du mouvement affiché, avec une case par effet : décocher un effet le masque, le recocher le réaffiche |
| **Réglages...** | un curseur par effet réglable du mouvement affiché (voir ci-dessous) |
| **Exporter une vidéo...** | voir la section 4 |

Les choix « Début » et « Effets visuels » restent valables quand on change de mouvement. Le choix des effets un par un est
retenu pour chaque mouvement : en revenant sur un mouvement, on retrouve ses cases comme on les a laissées (tant que la page
n'est pas rechargée).

### Réglages

Le bouton **Réglages...** ouvre un curseur pour chaque effet du mouvement qui a un réglage. Le nombre affiché est un facteur :
×1 = réglage d'origine, ×2 = deux fois plus, ×0,5 = moitié moins. Le bouton **×1** à droite revient au réglage d'origine.

| Réglage | Effet |
|---|---|
| Réactivité de la couleur des bras | plus haut : les bras rougissent dès les efforts moyens ; plus bas : seulement pour les efforts forts |
| Taille des halos | taille des halos sous les pieds |
| Taille de l'oiseau | taille de l'oiseau posé sur la main |
| Épaisseur de la spirale, des flèches, de la montée, du fil, des anneaux | épaisseur du trait de ces illustrations |
| Opacité de la roue | plus bas : la roue à soie est plus transparente et cache moins le mouvement |

Un réglage suit son effet : la taille des halos, par exemple, reste la même quand on passe à un autre mouvement qui a des
halos. Les réglages sont perdus quand on recharge la page.

### Liste des effets

Effets que l'on peut trouver dans la liste, selon le mouvement :

| Dans la liste | Ce que c'est |
|---|---|
| Halos sous les pieds (appui) | halo au sol, selon la force d'appui de chaque pied |
| Carte de pression des pieds | les 16 capteurs de chaque semelle, en bas à gauche |
| Couleur des avant-bras (muscles) | activité musculaire mesurée (EMG) |
| Spirale du pied à la main | la force qui monte en spirale du pied d'appui à la main opposée |
| Flèches d'énergie (pied vers main) | flux du pied vers la main |
| Pieds fixes au moment de la force | les pieds restent immobiles quand la force est émise |
| Oiseau sur la main, Montée en puissance vers les mains | l'oiseau qui s'envole au relâchement, la lueur qui monte vers les mains |
| Fil de soie au bout des doigts, Roue qui enroule la soie | le fil continu des mains, la roue qui l'enroule |
| Anneaux du bassin et des épaules | rotation du bassin et des épaules |
| Deuxième vue (écran partagé) | un second angle de vue à droite de l'écran (décochée au départ) |

### Barre de temps (en bas)

Glisser le curseur pour aller à un instant du mouvement, en lecture comme en pause. L'instant et la durée sont affichés à
droite, en secondes. Le mouvement tourne en boucle.

### Changer de mouvement

Bouton **« Mouvement : ... »** en haut au milieu : choisir dans la liste. La touche **M** masque ou affiche ce bouton.

### Caméra

| Commande | Effet |
|---|---|
| Clic droit + glisser (ou Alt + clic gauche) | tourner autour de la personne |
| Molette | zoomer / dézoomer |
| Clic molette + glisser | déplacer le point regardé |
| **Z Q S D** (ou W A S D, ou flèches) | déplacer le point regardé à l'horizontale |
| **A / E** | descendre / monter |
| **1** face · **2** profil droit · **3** dos · **4** profil gauche · **5** dessus | vues prédéfinies, par rapport à l'orientation de la personne |
| **F** | recentrer sur la personne |
| **Tab** | la caméra suit la personne / reste sur un point fixe |
| **H** | afficher / masquer l'aide de la caméra (en bas à droite) |

## 4. Enregistrer une vidéo

1. Placer la caméra comme on veut la voir (elle reste pilotable pendant l'enregistrement), choisir d'afficher ou non les
   effets visuels, et de préférence passer en plein écran.
2. Cliquer sur **Exporter une vidéo...**.
3. Choisir la partie à filmer, en secondes :
   - taper le **début** et la **fin** (par exemple `6.5` et `20`) ;
   - ou mettre le mouvement à l'instant voulu avec la barre de temps (en pause), puis cliquer sur **= instant affiché** à
     côté de *Début* ou de *Fin*.
   La partie choisie apparaît en bleu sous la barre de temps.
4. Cliquer sur **Enregistrer la vidéo**. Le mouvement repart au début choisi et se joue normalement : la vidéo est filmée
   **en temps réel**, sans les boutons. Pour arrêter avant la fin : touche **Échap**.
5. À la fin, le navigateur **télécharge la vidéo** (dossier *Téléchargements*), nommée d'après le mouvement et les instants,
   par exemple `Banlanchui2_6.5-20.0s.mp4`.

Format :

| Navigateur | Fichier | Lecture |
|---|---|---|
| Chrome, Edge, Safari (récents) | **MP4** | partout (Windows, Mac, téléphones, PowerPoint) |
| Firefox | **WebM** | navigateurs, VLC ; pour PowerPoint, le convertir en MP4 (par exemple avec VLC : *Média > Convertir*) ou enregistrer plutôt avec Chrome |

Conseils :

- la vidéo a la taille de l'image à l'écran : en plein écran, elle est en haute définition ;
- garder l'onglet visible pendant l'enregistrement : un onglet caché ou une fenêtre réduite ralentit le site et la vidéo
  saccade ;
- sur un ordinateur peu puissant, masquer les effets ou réduire la taille de la fenêtre rend la vidéo plus fluide.

## 5. En cas de problème

| Problème | Solution |
|---|---|
| Page grise ou chargement bloqué | recharger la page ; essayer Chrome ou Edge ; vider le cache du navigateur |
| Le clavier ne fait rien | cliquer une fois dans l'image |
| Image saccadée | fermer les autres onglets, masquer les effets, réduire la fenêtre |
| Pas de bouton *Exporter une vidéo* | le navigateur ne sait pas enregistrer de vidéo : utiliser Chrome ou Edge |
| La vidéo ne se télécharge pas | autoriser les téléchargements pour itch.io dans le navigateur (icône dans la barre d'adresse) |
| Après le saut, la personne reste immobile quelques secondes | c'est la posture de départ du mouvement, elle fait partie de la prise |
