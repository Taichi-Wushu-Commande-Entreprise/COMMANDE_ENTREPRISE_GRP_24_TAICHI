# Mettre la visualisation 3D sur votre site
### NB: Procédure non-testée.

La visualisation (choix du mouvement, caméra, choix et réglages des effets, export vidéo) n'est pas une vidéo : c'est un petit
programme qui tourne dans le navigateur. Elle se compose de fichiers, livrés dans un zip (`TaiChi_Web_itchio_vX.zip`, environ
80 Mo), que l'on dépose sur le serveur du site, puis que l'on affiche dans une page existante.

Ce guide est écrit pour un site hébergé chez **Hostinger** (cas de wushubrest.fr), mais la méthode est la même chez tout
hébergeur qui donne accès aux fichiers du site (gestionnaire de fichiers ou FTP).

## 1. Déposer les fichiers (une fois, puis à chaque nouvelle version)

1. Se connecter à **hPanel** (Hostinger) → **Sites web** → **Gestionnaire de fichiers**.
2. Ouvrir le dossier **`public_html`** (celui qui contient `index.html` et le dossier `pages` du site).
3. Créer un dossier **`taichi`** et entrer dedans.
4. **Téléverser** le zip, puis clic droit sur le zip → **Extraire** (dans ce même dossier). Supprimer ensuite le zip.
5. Vérifier que `index.html` et le dossier `Build` sont **directement** dans `taichi` (et pas dans un sous-dossier). Sinon,
   déplacer le contenu du sous-dossier d'un cran vers le haut.
6. Ouvrir **https://www.wushubrest.fr/taichi/** : la visualisation doit se charger (barre de progression, puis le dojo).

Si le gestionnaire de fichiers refuse un fichier aussi gros, faire la même chose avec un logiciel FTP (FileZilla, identifiants
FTP dans hPanel → *Fichiers* → *Comptes FTP*).

## 2. L'afficher dans une page existante

Dans le gestionnaire de fichiers, ouvrir la page voulue avec **Modifier**, par exemple
`public_html/pages/principales/taiji.html`. Coller le bloc ci-dessous **entre deux sections** de la page (avant une ligne
`<section …>` ou après une ligne `</section>`), là où la visualisation doit apparaître, puis enregistrer.

```html
<section class="wb-fullbleed" aria-labelledby="taichi3d-titre" style="padding:3rem 1rem">
  <div style="max-width:1100px; margin:0 auto">
    <h2 id="taichi3d-titre">Les mouvements en 3D</h2>
    <p>Captation réelle : appuis des pieds, effort des avant-bras. Cliquez dans le cadre, puis utilisez la souris pour tourner autour.</p>
    <iframe src="/taichi/" title="Mouvements de Tai Chi en 3D"
            style="width:100%; aspect-ratio:16/10; border:0; border-radius:8px; background:#000"
            allow="fullscreen; autoplay" allowfullscreen loading="lazy"></iframe>
    <p><a href="/taichi/" target="_blank">Ouvrir en plein écran</a></p>
  </div>
</section>
```

- `loading="lazy"` : la visualisation (80 Mo) ne se charge que si le visiteur descend jusqu'à elle.
- Le titre, le texte et les marges peuvent être changés librement ; les styles `style="…"` peuvent être remplacés par ceux
  du site.
- Pour un simple lien à la place du cadre : `<a href="/taichi/" target="_blank">Voir les mouvements en 3D</a>`.

## 3. Bon à savoir

- **Ordinateur** : la caméra se commande à la souris et au clavier. Sur téléphone, préférer le lien « Ouvrir en plein écran ».
- **Clavier** : cliquer d'abord dans le cadre, sinon les touches font défiler la page.
- **Molette** : au-dessus du cadre, elle zoome la caméra au lieu de faire défiler la page.
- **Largeur** : les boutons de la visualisation ont une taille fixe ; en dessous d'environ 800 pixels de large, ils se
  chevauchent. Le bloc ci-dessus prend toute la largeur de la page (jusqu'à 1100 pixels).
- **Nouvelle version** : vider le dossier `taichi`, refaire l'étape 1. Les visiteurs peuvent avoir besoin de recharger la page
  (Ctrl+F5).
- Le mode d'emploi de la visualisation elle-même (boutons, caméra, export vidéo) est dans `GUIDE_SITE.md`.
