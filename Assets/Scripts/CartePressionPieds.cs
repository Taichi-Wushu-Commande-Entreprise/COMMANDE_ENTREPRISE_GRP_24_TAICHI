using System.Collections.Generic;
using UnityEngine;

// Avatar des deux pieds, vus de dessus, en bas à gauche de l'écran (vue Game) :
//  - la couleur montre la pression sous le pied, reconstituée à partir des 16 capteurs de chaque semelle Moticon ;
//  - le point blanc est le centre de pression (COP), avec sa trace sur la dernière seconde ;
//  - sous chaque pied : la part du poids du corps qu'il porte.
// C'est une vue « mesure » : positions réelles, sans amplification (contrairement aux halos).
// Les données viennent d'InsolePlayback ; aucun objet UI à créer, tout est dessiné par ce script.
// S'ajoute tout seul au Play si la scène a un InsolePlayback et pas encore de CartePressionPieds.
public class CartePressionPieds : MonoBehaviour
{
    public InsolePlayback insoles;
    [Tooltip("Coché : la carte garde la même part de l'écran quelle que soit sa taille (les dimensions sont données pour un écran de « Hauteur Reference » pixels)")]
    public bool tailleSelonEcran = true;
    public float hauteurReference = 1600f;
    public bool afficher = true;

    [Header("Place à l'écran")]
    [Tooltip("Hauteur de chaque pied à l'écran (pixels)")]
    public float hauteurPied = 320f;
    [Tooltip("Distance au bord gauche et au bord bas de l'écran (pixels)")]
    public float marge = 16f;
    [Tooltip("Écart entre les deux pieds (pixels)")]
    public float ecart = 24f;
    [Tooltip("Longueur du pied divisée par sa largeur")]
    public float rapportLongueurLargeur = 2.6f;

    [Header("Carte de pression")]
    [Tooltip("Couleur selon la pression : à gauche = aucune pression, à droite = pression forte de la prise")]
    public Gradient palette = PaletteParDefaut();
    [Tooltip("Étalement de la tache de chaque capteur (en largeur de pied). Plus grand = carte plus douce")]
    [Range(0.08f, 0.5f)] public float etalement = 0.2f;
    [Tooltip("Résolution horizontale de l'image de chaque pied (pixels de texture)")]
    [Range(24, 128)] public int resolution = 56;
    [Tooltip("Afficher les 16 capteurs, chacun coloré selon sa pression (même palette que la carte)")]
    public bool afficherCapteurs = true;
    [Tooltip("Diamètre d'un capteur, en part de la largeur du pied")]
    [Range(0.05f, 0.3f)] public float tailleCapteur = 0.16f;
    [Tooltip("Écrire la pression (N/cm²) sur chaque capteur, à la place de son numéro")]
    public bool afficherValeurs = false;

    [Header("Centre de pression")]
    public bool afficherTrace = true;
    [Tooltip("Durée de la trace du COP (s)")]
    public float dureeTrace = 1.0f;
    public Color couleurCOP = Color.white;
    [Tooltip("Diamètre du point COP, en part de la largeur du pied à l'écran (suit automatiquement la taille des pieds)")]
    [Range(0.05f, 0.8f)] public float tailleCOP = 0.15f;
    [Tooltip("Diamètre des points de la trace, en part de la largeur du pied")]
    [Range(0.02f, 0.4f)] public float tailleTrace = 0.12f;

    // Contour de la semelle : demi-largeur côté EXTÉRIEUR et côté INTÉRIEUR, selon la position talon (-0.5) → orteils (+0.5)
    static readonly float[] ContourV   = { -0.50f, -0.46f, -0.38f, -0.25f, -0.10f, 0.05f, 0.20f, 0.30f, 0.40f, 0.47f, 0.50f };
    static readonly float[] ContourExt = {  0.02f,  0.28f,  0.36f,  0.38f,  0.42f, 0.46f, 0.50f, 0.48f, 0.40f, 0.25f, 0.05f };
    static readonly float[] ContourInt = {  0.02f,  0.28f,  0.34f,  0.34f,  0.30f, 0.36f, 0.45f, 0.47f, 0.42f, 0.32f, 0.10f };

    class Pied
    {
        public bool gauche;
        public Texture2D texture;
        public Color32[] pixels;
        public float[] masque;      // 0 = hors du pied, 1 = dans le pied
        public float[] poids;       // influence de chaque capteur sur chaque pixel [pixel * 16 + capteur],
                                    // déjà divisée par max(somme des influences, 1) : moyenne pondérée près des capteurs,
                                    // qui s'estompe loin d'eux (et ne dépasse jamais la pression mesurée)
        public readonly Queue<(Vector2 cop, float temps)> trace = new();
    }

    Pied piedG, piedD;
    Color32[] lut;                 // palette pré-calculée (256 couleurs)
    Texture2D rond;
    int largeurTex, hauteurTex;
    Vector2[] capteursUtilises;
    float etalementUtilise;
    bool pret;

    // Ajout automatique au lancement : évite d'avoir à modifier la scène
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AjouterAuto()
    {
        if (FindAnyObjectByType<CartePressionPieds>(FindObjectsInactive.Include) != null) return;
        foreach (var ip in FindObjectsByType<InsolePlayback>())
            if (ip.isActiveAndEnabled)
            {
                new GameObject("CartePression").AddComponent<CartePressionPieds>().insoles = ip;
                return;
            }
    }

    void Start()
    {
        if (insoles == null) { Debug.LogError($"{name} : le champ 'Insoles' de CartePressionPieds est vide.", this); return; }
        rond = CreerRond(32);
    }

    // Construit (ou reconstruit) les images et les influences des capteurs
    void Preparer()
    {
        largeurTex = resolution;
        hauteurTex = Mathf.RoundToInt(resolution * rapportLongueurLargeur);
        capteursUtilises = insoles.SensorPositions;
        etalementUtilise = etalement;
        lut = new Color32[256];
        for (int i = 0; i < 256; i++) lut[i] = palette.Evaluate(i / 255f);
        if (piedG != null) Destroy(piedG.texture);   // anciennes images (en cas de reconstruction)
        if (piedD != null) Destroy(piedD.texture);
        piedG = CreerPied(true);
        piedD = CreerPied(false);
        pret = true;
    }

    Pied CreerPied(bool gauche)
    {
        int n = largeurTex * hauteurTex, c = InsolePlayback.SensorCount;
        var p = new Pied
        {
            gauche = gauche,
            texture = new Texture2D(largeurTex, hauteurTex, TextureFormat.RGBA32, false)
                      { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp },
            pixels = new Color32[n],
            masque = new float[n],
            poids = new float[n * c],
        };
        float deuxSigma2 = 2f * etalementUtilise * etalementUtilise;
        for (int y = 0; y < hauteurTex; y++)
        for (int x = 0; x < largeurTex; x++)
        {
            int i = y * largeurTex + x;
            Vector2 uv = TexVersPied(gauche, (x + 0.5f) / largeurTex, (y + 0.5f) / hauteurTex);
            p.masque[i] = Masque(uv);
            float somme = 0f;
            for (int s = 0; s < c; s++)
            {
                // Distance en « largeurs de pied » (l'axe talon → orteils est rapportLongueurLargeur fois plus long)
                float du = uv.x - capteursUtilises[s].x;
                float dv = (uv.y - capteursUtilises[s].y) * rapportLongueurLargeur;
                float g = Mathf.Exp(-(du * du + dv * dv) / deuxSigma2);
                p.poids[i * c + s] = g;
                somme += g;
            }
            float norme = 1f / Mathf.Max(somme, 1f);
            for (int s = 0; s < c; s++) p.poids[i * c + s] *= norme;
        }
        return p;
    }

    // Image (0..1, de gauche à droite et de bas en haut) → repère du pied (x = intérieur +, y = orteils +).
    // Vu de dessus, l'intérieur du pied gauche est à droite de l'image, celui du pied droit à gauche.
    static Vector2 TexVersPied(bool gauche, float sx, float sy)
    {
        float u = sx - 0.5f;
        return new Vector2(gauche ? u : -u, sy - 0.5f);
    }

    static Vector2 PiedVersTex(bool gauche, Vector2 uv)
    {
        return new Vector2((gauche ? uv.x : -uv.x) + 0.5f, uv.y + 0.5f);
    }

    // Contour de la semelle, avec un bord adouci
    static float Masque(Vector2 uv)
    {
        if (uv.y <= -0.5f || uv.y >= 0.5f) return 0f;
        float demi = Interpoler(uv.x >= 0f ? ContourInt : ContourExt, uv.y);
        return Mathf.Clamp01((demi - Mathf.Abs(uv.x)) / 0.035f);
    }

    static float Interpoler(float[] valeurs, float v)
    {
        for (int k = 1; k < ContourV.Length; k++)
            if (v <= ContourV[k])
                return Mathf.Lerp(valeurs[k - 1], valeurs[k], Mathf.InverseLerp(ContourV[k - 1], ContourV[k], v));
        return valeurs[^1];
    }

    void LateUpdate()
    {
        if (!afficher || insoles == null) return;
        // Première image, ou réglage / disposition des capteurs changés : on reconstruit
        if (!pret || resolution != largeurTex || !Mathf.Approximately(etalement, etalementUtilise) ||
            capteursUtilises != insoles.SensorPositions)
            Preparer();

        Peindre(piedG, insoles.LeftPressures);
        Peindre(piedD, insoles.RightPressures);
        MemoriserTrace(piedG, insoles.LeftCOP,  insoles.LeftNorm);
        MemoriserTrace(piedD, insoles.RightCOP, insoles.RightNorm);
    }

    void Peindre(Pied p, float[] pressions)
    {
        int c = InsolePlayback.SensorCount;
        float echelle = insoles.HasPressureMap ? 255f / insoles.PressureMax : 0f;
        for (int i = 0; i < p.masque.Length; i++)
        {
            float m = p.masque[i];
            if (m <= 0f) { p.pixels[i] = default; continue; }
            float f = 0f;
            int b = i * c;
            for (int s = 0; s < c; s++) f += p.poids[b + s] * pressions[s];
            Color32 col = lut[Mathf.Clamp((int)(f * echelle), 0, 255)];
            col.a = (byte)(col.a * m);
            p.pixels[i] = col;
        }
        p.texture.SetPixels32(p.pixels);
        p.texture.Apply(false);
    }

    void MemoriserTrace(Pied p, Vector2 cop, float charge)
    {
        float maintenant = Time.time;
        if (afficherTrace && charge >= insoles.copMinNorm) p.trace.Enqueue((cop, maintenant));
        while (p.trace.Count > 0 && maintenant - p.trace.Peek().temps > dureeTrace) p.trace.Dequeue();
    }

    // ---------------------------------------------------------------- Dessin
    // La carte se dessine à l'écran (OnGUI) ; DessinerDans la dessine aussi dans une image, pour les vidéos faites sans fenêtre
    // (ExportImages), qui ne voient pas OnGUI. Les deux passent par Image() et Texte() : même rendu.

    bool horsGUI;                    // vrai pendant DessinerDans : Graphics.DrawTexture au lieu de GUI
    float echelle = 1f;              // échelle de la carte (voir tailleSelonEcran)
    Color couleur = Color.white;     // couleur des prochains dessins (équivalent de GUI.color)
    static Font police;

    void OnGUI()
    {
        if (!afficher || !pret) return;
        horsGUI = false;
        Dessiner(Screen.height);
    }

    /// <summary>Dessine la carte dans une image (par exemple le rendu d'une caméra), en bas à gauche, comme à l'écran.</summary>
    public void DessinerDans(RenderTexture rt)
    {
        if (!afficher || !pret || !isActiveAndEnabled || rt == null) return;
        var avant = RenderTexture.active;
        RenderTexture.active = rt;
        GL.PushMatrix();
        GL.LoadPixelMatrix(0, rt.width, rt.height, 0);   // pixels, origine en haut à gauche, comme à l'écran
        horsGUI = true;
        try { Dessiner(rt.height); }
        finally { horsGUI = false; couleur = Color.white; GL.PopMatrix(); RenderTexture.active = avant; }
    }

    void Dessiner(float hauteurEcran)
    {
        // Échelle : 1 sur un écran de hauteurReference pixels (la carte ne mange plus la moitié d'un petit écran)
        float k = tailleSelonEcran ? Mathf.Clamp(hauteurEcran / Mathf.Max(1f, hauteurReference), 0.4f, 2f) : 1f;
        echelle = k;
        float hPied = hauteurPied * k, lPied = hPied / rapportLongueurLargeur;
        float titre = 20f * k, legende = 20f * k, bord = 10f * k, m = marge * k, e = ecart * k;
        float largeur = 2 * lPied + e + 2 * bord, hauteur = titre + hPied + legende + 2 * bord;
        var cadre = new Rect(m, hauteurEcran - m - hauteur, largeur, hauteur);

        // Fond sombre semi-transparent
        couleur = new Color(0f, 0f, 0f, 0.45f);
        Image(cadre, Texture2D.whiteTexture);
        couleur = Color.white;

        Texte(new Rect(cadre.x, cadre.y + bord - 4 * k, cadre.width, titre), "Pression plantaire", 12, Color.white, false);

        float yPied = cadre.y + bord + titre;
        var rectG = new Rect(cadre.x + bord, yPied, lPied, hPied);
        var rectD = new Rect(rectG.xMax + e, yPied, lPied, hPied);
        DessinerPied(piedG, rectG, insoles.LeftPressures,  insoles.LeftCOP,  insoles.LeftNorm);
        DessinerPied(piedD, rectD, insoles.RightPressures, insoles.RightCOP, insoles.RightNorm);

        Texte(new Rect(rectG.x - 6 * k, rectG.yMax + 2 * k, lPied + 12 * k, legende), $"G  {insoles.LeftNorm:P0}", 12, Color.white, false);
        Texte(new Rect(rectD.x - 6 * k, rectD.yMax + 2 * k, lPied + 12 * k, legende), $"D  {insoles.RightNorm:P0}", 12, Color.white, false);
        couleur = Color.white;
    }

    // Un rond par capteur, coloré selon SA pression mesurée, avec son numéro ou sa valeur
    void DessinerCapteurs(Pied p, Rect r, float[] pressions)
    {
        float d = tailleCapteur * r.width;
        for (int s = 0; s < capteursUtilises.Length; s++)
        {
            float echelle = insoles.HasPressureMap ? pressions[s] / insoles.PressureMax : 0f;
            Color32 col = lut[Mathf.Clamp((int)(echelle * 255f), 0, 255)];
            couleur = new Color(1f, 1f, 1f, 0.8f);
            Point(r, p.gauche, capteursUtilises[s], d + 2f);   // liseré clair : le capteur se détache de la carte
            couleur = new Color32(col.r, col.g, col.b, 255);
            Point(r, p.gauche, capteursUtilises[s], d);

            // Texte noir sur les couleurs claires, blanc sur les foncées
            Color c = col;
            couleur = Color.white;
            Vector2 t = PiedVersTex(p.gauche, capteursUtilises[s]);
            var zone = new Rect(r.x + t.x * r.width - 15f * echelle, r.yMax - t.y * r.height - 8f * echelle, 30f * echelle, 16f * echelle);
            Texte(zone, afficherValeurs ? pressions[s].ToString("F0") : (s + 1).ToString(), 9,
                  c.grayscale > 0.55f ? Color.black : Color.white, true);
        }
    }

    void DessinerPied(Pied p, Rect r, float[] pressions, Vector2 cop, float charge)
    {
        couleur = Color.white;
        Image(r, p.texture);

        if (afficherCapteurs) DessinerCapteurs(p, r, pressions);

        if (insoles.HasCOP)
        {
            // Trace : petits points qui s'effacent avec le temps
            if (afficherTrace)
                foreach (var (c, t) in p.trace)
                {
                    float age = Mathf.Clamp01((Time.time - t) / Mathf.Max(dureeTrace, 0.01f));
                    couleur = new Color(couleurCOP.r, couleurCOP.g, couleurCOP.b, 0.5f * (1f - age));
                    Point(r, p.gauche, c, tailleTrace * r.width);
                }

            // COP : pâle quand le pied est en l'air (sa position est alors figée)
            float alpha = charge >= insoles.copMinNorm ? 1f : 0.25f;
            couleur = new Color(0f, 0f, 0f, 0.6f * alpha);
            float d = tailleCOP * r.width;
            Point(r, p.gauche, cop, d * 1.3f);   // contour sombre, pour qu'il se détache sur le blanc des fortes pressions
            couleur = new Color(couleurCOP.r, couleurCOP.g, couleurCOP.b, alpha);
            Point(r, p.gauche, cop, d);
        }
        couleur = Color.white;
    }

    // Dessine un rond centré sur une position du repère du pied
    void Point(Rect r, bool gauche, Vector2 uv, float taille)
    {
        Vector2 t = PiedVersTex(gauche, uv);
        float x = r.x + t.x * r.width, y = r.yMax - t.y * r.height;   // à l'écran, y va vers le bas
        Image(new Rect(x - taille / 2, y - taille / 2, taille, taille), rond);
    }

    // Une image teintée par « couleur »
    void Image(Rect r, Texture t)
    {
        if (!horsGUI)
        {
            Color avant = GUI.color;
            GUI.color = couleur;
            GUI.DrawTexture(r, t);
            GUI.color = avant;
        }
        else Graphics.DrawTexture(r, t, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0, couleur * 0.5f);   // 0,5 = teinte neutre
    }

    // Un texte centré dans « zone »
    void Texte(Rect zone, string s, int taille, Color col, bool gras)
    {
        taille = Mathf.Max(8, Mathf.RoundToInt(taille * echelle));
        if (!horsGUI)
        {
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = taille };
            if (gras) { style.fontStyle = FontStyle.Bold; style.padding = new RectOffset(); }
            style.normal.textColor = Color.white;
            Color avant = GUI.contentColor;
            GUI.contentColor = col;
            GUI.Label(zone, s, style);
            GUI.contentColor = avant;
            return;
        }

        if (police == null) police = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (police == null) return;
        var fs = gras ? FontStyle.Bold : FontStyle.Normal;
        police.RequestCharactersInTexture(s, taille, fs);
        float w = 0f;
        foreach (char ch in s) if (police.GetCharacterInfo(ch, out CharacterInfo ci, taille, fs)) w += ci.advance;
        float x = zone.x + (zone.width - w) * 0.5f;
        float ligne = zone.y + zone.height * 0.5f + taille * 0.35f;   // ligne de base du texte
        var tex = police.material.mainTexture;
        foreach (char ch in s)
        {
            if (!police.GetCharacterInfo(ch, out CharacterInfo ci, taille, fs)) continue;
            var dst = new Rect(x + ci.minX, ligne - ci.maxY, ci.maxX - ci.minX, ci.maxY - ci.minY);
            Vector2 a = ci.uvBottomLeft, b = ci.uvTopRight;
            Graphics.DrawTexture(dst, tex, new Rect(a.x, a.y, b.x - a.x, b.y - a.y), 0, 0, 0, 0, col, police.material);
            x += ci.advance;
        }
    }

    static Texture2D CreerRond(int taille)
    {
        var tex = new Texture2D(taille, taille, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float rayon = taille / 2f;
        for (int y = 0; y < taille; y++)
        for (int x = 0; x < taille; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(rayon, rayon));
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(rayon - d)));
        }
        tex.Apply();
        return tex;
    }

    static Gradient PaletteParDefaut()
    {
        var g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.16f, 0.18f, 0.24f), 0f),    // pied posé sans pression : gris bleuté
                new GradientColorKey(new Color(0.45f, 0.06f, 0.28f), 0.25f), // pourpre
                new GradientColorKey(new Color(1.00f, 0.42f, 0.10f), 0.55f), // orange (comme les halos)
                new GradientColorKey(new Color(1.00f, 0.85f, 0.30f), 0.80f), // jaune
                new GradientColorKey(Color.white, 1f)                        // pression maximale
            },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    void OnDestroy()
    {
        if (piedG != null) Destroy(piedG.texture);
        if (piedD != null) Destroy(piedD.texture);
        if (rond != null) Destroy(rond);
    }
}
