using UnityEngine;

// FIL DE SOIE : « Enrouler la soie » (Chan Si Gong, le fil de soie qu'on dévide d'un cocon).
//
// Un fil fin et doux suit le bout des doigts de chaque main : en tournant, les deux mains dessinent des spirales qui
// s'enroulent et se déroulent comme un fil de soie, puis s'effacent lentement. Le fil est continu, sans à-coup, comme
// le geste doit l'être dans la tradition.
//   MESURÉ     : la position des doigts (capture de mouvement).
//   INTERPRÉTÉ : l'image du fil de soie, qui rend visible le trajet des mains.
// Sobre : trait fin, couleur douce, pas d'éclat fort. Un fil par main (doré à gauche, bleuté à droite).
// Rien n'apparaît pendant les gestes de synchronisation du début de la prise, et le fil est vidé quand le mouvement reboucle.
// Le fil est dessiné par ce script (historique des positions) : il ne dépend pas du rendu image par image.
//
// Feature : se désactive avec la case de « Features > Fil_De_Soie ».
[DefaultExecutionOrder(160)]
public class FilDeSoie : MonoBehaviour
{
    [Header("Fil")]
    [Tooltip("Durée de vie du fil (s) : plus long = plus de tours visibles")]
    public float duree = 3.5f;
    [Range(0.002f, 0.06f)] public float largeur = 0.035f;
    [Tooltip("Distance minimale (m) entre deux points du fil")]
    public float pasMinimal = 0.012f;
    public Color couleurGauche = new Color(0.95f, 0.5f, 0.05f);
    public Color couleurDroite = new Color(0.1f, 0.5f, 1f);
    [Range(0.1f, 1f)] public float opacite = 1f;

    [Header("Départ")]
    [Tooltip("Temps (s) ignoré après la réception du saut de synchronisation (les poignets y tournent)")]
    public float apresSaut = 1f;

    class Fil
    {
        public Transform pointe;
        public LineRenderer ligne;
        public Vector3[] trajet;                 // positions du bout des doigts à chaque instant du clip, dans le repère du personnage
        public Vector3[] tampon = new Vector3[0];
    }

    Animator animator;
    InsolePlayback semelles;
    Fil gauche, droit;
    Material materiau;
    float debutUtile, pas = 1f / 60f;
    bool analyse;
    float tPrecedent = -1f;

    void Start()
    {
        var reglages = FindAnyObjectByType<ReglagesCaptation>();
        animator = reglages != null ? reglages.animator : null;
        semelles = reglages != null ? reglages.semelles : null;
        if (animator == null) { Debug.LogError($"{name} : personnage introuvable (REGLAGES_CAPTATION).", this); enabled = false; return; }

        var pg = Pointe(true);
        var pd = Pointe(false);
        if (pg == null || pd == null)
        { Debug.LogError($"{name} : os des mains introuvables (Avatar Humanoid requis).", this); enabled = false; return; }

        materiau = new Material(Shader.Find("Sprites/Default")) { name = "Fil_de_soie" };
        gauche = Creer("Fil_Gauche", pg, couleurGauche);
        droit = Creer("Fil_Droit", pd, couleurDroite);
    }

    // Bout du majeur si l'avatar a des doigts, sinon la main
    Transform Pointe(bool g)
    {
        var doigt = animator.GetBoneTransform(g ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal);
        return doigt != null ? doigt : animator.GetBoneTransform(g ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
    }

    Fil Creer(string nom, Transform pointe, Color c)
    {
        var go = new GameObject(nom);
        go.transform.SetParent(transform, false);
        var l = go.AddComponent<LineRenderer>();
        l.useWorldSpace = true;
        l.sharedMaterial = materiau;
        l.alignment = LineAlignment.View;
        l.numCornerVertices = 3;
        l.numCapVertices = 3;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        l.receiveShadows = false;
        l.widthMultiplier = largeur;
        // De l'ancien bout (début de la ligne, fin et transparent) au bout des doigts (épais et net)
        l.widthCurve = new AnimationCurve(new Keyframe(0f, 0.15f), new Keyframe(0.5f, 0.6f), new Keyframe(1f, 1f));
        var degrade = new Gradient();
        degrade.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                        new[] { new GradientAlphaKey(0.1f, 0f), new GradientAlphaKey(opacite * 0.85f, 0.5f), new GradientAlphaKey(opacite, 1f) });
        l.colorGradient = degrade;
        l.positionCount = 0;
        return new Fil { pointe = pointe, ligne = l };
    }

    void OnEnable() { tPrecedent = -1f; Vider(gauche); Vider(droit); }
    void OnDisable() { Vider(gauche); Vider(droit); }
    void OnDestroy() { if (materiau != null) Destroy(materiau); }

    static void Vider(Fil f) { if (f != null) f.ligne.positionCount = 0; }

    void Analyser()
    {
        var e = AnalyseMouvement.Echantillonner(animator, semelles, apresSaut);
        if (e == null) { Debug.LogWarning($"{name} : mouvement non analysable.", this); return; }
        pas = e.pas;
        debutUtile = e.debutUtile;
        Transform racine = animator.transform;
        gauche.trajet = new Vector3[e.n];
        droit.trajet = new Vector3[e.n];
        for (int i = 0; i < e.n; i++)
        {
            gauche.trajet[i] = racine.InverseTransformPoint(e.boutG[i]);
            droit.trajet[i] = racine.InverseTransformPoint(e.boutD[i]);
        }
    }

    void LateUpdate()
    {
        if (!AnalyseMouvement.TempsCourant(animator, out float t)) return;
        if (!analyse) { Analyser(); analyse = true; }
        if (gauche.trajet == null) return;

        // Le fil est lu dans le trajet déjà parcouru par les doigts : il ne dépend ni de la fréquence d'image, ni d'une
        // pause ou d'un ralenti. Au bouclage il repart de zéro (pas de trait à travers la salle).
        tPrecedent = t;
        Tracer(gauche, t);
        Tracer(droit, t);
    }

    void Tracer(Fil f, float t)
    {
        float debut = Mathf.Max(t - duree, debutUtile);
        int i0 = Mathf.CeilToInt(debut / pas), i1 = Mathf.FloorToInt(t / pas);
        if (t < debutUtile || i1 - i0 < 1) { f.ligne.positionCount = 0; return; }

        Transform racine = animator.transform;
        var liste = f.tampon.Length >= (i1 - i0 + 2) ? f.tampon : (f.tampon = new Vector3[(i1 - i0 + 2) * 2]);
        int n = 0;
        Vector3 dernier = Vector3.zero;
        for (int i = i0; i <= i1 && i < f.trajet.Length; i++)
        {
            Vector3 p = racine.TransformPoint(f.trajet[i]);
            if (n == 0 || (p - dernier).sqrMagnitude >= pasMinimal * pasMinimal) { liste[n++] = p; dernier = p; }
        }
        // Le bout du fil est la position réelle des doigts à cet instant
        if (n > 0) liste[n - 1] = f.pointe.position;
        if (n < 2) { f.ligne.positionCount = 0; return; }
        f.ligne.positionCount = n;
        f.ligne.SetPositions(liste.Length == n ? liste : Sub(liste, n));
    }

    static Vector3[] Sub(Vector3[] a, int n)
    {
        var r = new Vector3[n];
        System.Array.Copy(a, r, n);
        return r;
    }
}
