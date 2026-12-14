using UnityEngine;

// TAILLE (DANTIAN) : « c'est la taille qui mène » (style Chen).
//
// Dans le style Chen, l'enroulement de la soie (chan si jin) naît de la rotation de la taille (le dantian) : le bassin tourne,
// le tronc le suit, puis les bras. La feature montre cette rotation :
//   - un anneau doré, horizontal, autour du bassin ; un sillage lumineux y glisse dans le sens où le bassin tourne
//     (court quand il est presque immobile, long et plus vif quand il tourne vite : l'émission de force) ;
//   - un second anneau, bleuté, plus fin, à hauteur des épaules, avec le même principe : l'écart entre les deux sillages
//     est la torsion du tronc, ce que le geste enroule.
//   MESURÉ     : l'orientation du bassin (hanches) et des épaules, à chaque instant de la prise.
//   INTERPRÉTÉ : l'idée que la taille « mène » le geste (modèle d'enseignement ; sur StyleChen2 la rotation du bassin est bien
//                corrélée à la vitesse des mains, avec le bassin légèrement en avance).
// Sobre : traits fins, couleurs douces, pas d'éclat fort. Rien n'apparaît pendant les gestes de synchronisation du début de la prise.
// Tout est calculé à partir de l'instant du mouvement : ni historique à vider, ni dépendance à la fréquence d'image.
//
// Feature : se désactive avec la case de « Features > Taille_Dantian ».
[DefaultExecutionOrder(160)]
public class TailleDantian : MonoBehaviour
{
    [Header("Anneaux")]
    [Tooltip("Rayon de l'anneau de la taille (m)")]
    public float rayon = 0.30f;
    [Tooltip("Rayon de l'anneau des épaules (m)")]
    public float rayonEpaules = 0.27f;
    [Range(0.002f, 0.05f)] public float largeur = 0.026f;
    public Color couleurTaille = new Color(1f, 0.78f, 0.25f);
    public Color couleurEpaules = new Color(0.55f, 0.8f, 1f);
    public bool afficherEpaules = true;
    [Range(0.05f, 1f)] [Tooltip("Opacité de l'anneau au repos")] public float opaciteAnneau = 0.4f;
    [Range(0.1f, 1f)] [Tooltip("Opacité du sillage")] public float opacite = 0.95f;

    [Header("Sillage")]
    [Tooltip("Durée (s) de rotation visible derrière le repère")]
    public float fenetre = 0.6f;
    [Tooltip("Vitesse de rotation (°/s) pour laquelle le sillage est à pleine intensité")]
    public float vitesseReference = 120f;

    [Header("Départ")]
    [Tooltip("Temps (s) ignoré après la réception du saut de synchronisation (les poignets y tournent)")]
    public float apresSaut = 1f;

    const int PointsAnneau = 72;

    class Anneau
    {
        public LineRenderer cercle, sillage;
        public Color couleur;
        public float rayon;
        public float[] lacet;           // orientation (°, continue, sans saut de 360°) à chaque instant du clip
        public bool epaules;
    }

    Animator animator;
    InsolePlayback semelles;
    Anneau taille, epaules;
    Material materiau;
    float debutUtile, pas = 1f / 60f;
    bool analyse;
    readonly Gradient degrade = new Gradient();
    readonly Vector3[] tampon = new Vector3[64];

    void Start()
    {
        var reglages = FindAnyObjectByType<ReglagesCaptation>();
        animator = reglages != null ? reglages.animator : null;
        semelles = reglages != null ? reglages.semelles : null;
        if (animator == null) { Debug.LogError($"{name} : personnage introuvable (REGLAGES_CAPTATION).", this); enabled = false; return; }
        if (animator.GetBoneTransform(HumanBodyBones.Hips) == null || animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) == null
            || animator.GetBoneTransform(HumanBodyBones.RightUpperArm) == null)
        { Debug.LogError($"{name} : os du bassin et des épaules introuvables (Avatar Humanoid requis).", this); enabled = false; return; }

        materiau = new Material(Shader.Find("Sprites/Default")) { name = "Taille_Dantian" };
        taille = Creer("Anneau_Taille", couleurTaille, rayon, false);
        epaules = Creer("Anneau_Epaules", couleurEpaules, rayonEpaules, true);
    }

    Anneau Creer(string nom, Color c, float r, bool pourEpaules)
    {
        var a = new Anneau { couleur = c, rayon = r, epaules = pourEpaules };
        a.cercle = NouvelleLigne(nom, true);
        a.sillage = NouvelleLigne(nom + "_Sillage", false);
        a.sillage.widthCurve = new AnimationCurve(new Keyframe(0f, 0.15f), new Keyframe(0.6f, 0.7f), new Keyframe(1f, 1f));
        return a;
    }

    LineRenderer NouvelleLigne(string nom, bool boucle)
    {
        var go = new GameObject(nom);
        go.transform.SetParent(transform, false);
        var l = go.AddComponent<LineRenderer>();
        l.useWorldSpace = true;
        l.loop = boucle;
        l.sharedMaterial = materiau;
        l.alignment = LineAlignment.View;
        l.numCornerVertices = 2;
        l.numCapVertices = 3;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        l.receiveShadows = false;
        l.widthMultiplier = largeur;
        l.positionCount = 0;
        return l;
    }

    void OnEnable() { Vider(taille); Vider(epaules); }
    void OnDisable() { Vider(taille); Vider(epaules); }
    void OnDestroy() { if (materiau != null) Destroy(materiau); }

    static void Vider(Anneau a)
    {
        if (a == null) return;
        a.cercle.positionCount = 0;
        a.sillage.positionCount = 0;
    }

    void Analyser()
    {
        var e = AnalyseMouvement.Echantillonner(animator, semelles, apresSaut);
        if (e == null) { Debug.LogWarning($"{name} : mouvement non analysable.", this); enabled = false; return; }
        pas = e.pas;
        debutUtile = e.debutUtile;
        taille.lacet = Lacet(e.avant);
        epaules.lacet = Lacet(e.avantEpaules);
    }

    // Orientation de chaque instant en degrés, continue (le saut de ±180° est supprimé) et un peu lissée (bruit de la capture)
    static float[] Lacet(Vector3[] avant)
    {
        int n = avant.Length;
        var brut = new float[n];
        float cumul = 0f, precedent = 0f;
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.Atan2(avant[i].x, avant[i].z) * Mathf.Rad2Deg;
            cumul = i == 0 ? a : cumul + Mathf.DeltaAngle(precedent, a);
            precedent = a;
            brut[i] = cumul;
        }
        var lisse = new float[n];
        const int demi = 3;
        for (int i = 0; i < n; i++)
        {
            float s = 0f; int k = 0;
            for (int j = Mathf.Max(0, i - demi); j <= Mathf.Min(n - 1, i + demi); j++) { s += brut[j]; k++; }
            lisse[i] = s / k;
        }
        return lisse;
    }

    static float Echantillon(float[] v, float indice)
    {
        indice = Mathf.Clamp(indice, 0f, v.Length - 1f);
        int i = Mathf.FloorToInt(indice);
        int j = Mathf.Min(i + 1, v.Length - 1);
        return Mathf.Lerp(v[i], v[j], indice - i);
    }

    void LateUpdate()
    {
        if (!AnalyseMouvement.TempsCourant(animator, out float t)) return;
        if (!analyse) { Analyser(); analyse = true; if (!enabled) return; }
        if (taille.lacet == null) return;

        if (t < debutUtile) { Vider(taille); Vider(epaules); return; }

        Transform bassin = animator.GetBoneTransform(HumanBodyBones.Hips);
        Vector3 centreTaille = bassin.position;
        Vector3 epauleG = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm).position;
        Vector3 epauleD = animator.GetBoneTransform(HumanBodyBones.RightUpperArm).position;
        Vector3 centreEpaules = (epauleG + epauleD) * 0.5f;

        Tracer(taille, centreTaille, t, true);
        Tracer(epaules, centreEpaules, t, afficherEpaules);
    }

    void Tracer(Anneau a, Vector3 centre, float t, bool visible)
    {
        if (!visible) { Vider(a); return; }

        float indice = t / pas;
        float t0 = Mathf.Max(t - fenetre, debutUtile);
        float tete = Echantillon(a.lacet, indice), queue = Echantillon(a.lacet, t0 / pas);
        float balayage = tete - queue;
        float vitesse = t - t0 > 1e-3f ? Mathf.Abs(balayage) / (t - t0) : 0f;
        float k = Mathf.Clamp01(vitesse / vitesseReference);

        // Anneau : fin et discret, un peu plus présent quand le corps tourne vite
        float opAnneau = Mathf.Lerp(opaciteAnneau, Mathf.Min(1f, opaciteAnneau * 1.7f), k);
        a.cercle.positionCount = PointsAnneau;
        for (int i = 0; i < PointsAnneau; i++)
        {
            float ang = i * 360f / PointsAnneau * Mathf.Deg2Rad;
            a.cercle.SetPosition(i, centre + new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * a.rayon);
        }
        Teinte(a.cercle, a.couleur, opAnneau, opAnneau);
        a.cercle.widthMultiplier = largeur * (a.epaules ? 0.7f : 1f);

        // Sillage : de la position du repère il y a « fenetre » secondes à sa position actuelle (au moins 8° pour qu'il se voie à l'arrêt)
        const float minimum = 8f;
        if (Mathf.Abs(balayage) < minimum) queue = tete - (balayage >= 0f ? minimum : -minimum);
        int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(tete - queue) / 3f) + 1, 2, tampon.Length);
        for (int i = 0; i < n; i++)
        {
            float ang = Mathf.Lerp(queue, tete, i / (float)(n - 1)) * Mathf.Deg2Rad;
            tampon[i] = centre + new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * a.rayon;
        }
        a.sillage.positionCount = n;
        a.sillage.SetPositions(tampon);
        float opSillage = opacite * Mathf.Lerp(0.7f, 1f, k);
        Teinte(a.sillage, Color.Lerp(a.couleur, Color.white, 0.2f + 0.3f * k), 0.05f, opSillage);
        a.sillage.widthMultiplier = largeur * (a.epaules ? 0.9f : 1.2f) * Mathf.Lerp(1.3f, 2.6f, k);
    }

    void Teinte(LineRenderer l, Color c, float alphaDebut, float alphaFin)
    {
        degrade.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                        new[] { new GradientAlphaKey(alphaDebut, 0f), new GradientAlphaKey(alphaFin, 1f) });
        l.colorGradient = degrade;
    }
}
