using System.Collections.Generic;
using UnityEngine;

// MONTÉE EN PUISSANCE : juste avant le relâchement d'une force (poussée des mains vers l'avant), une lueur douce part de
// l'épaule, descend le long de chaque bras et accélère vers la main ; elle s'éteint quand la force est relâchée.
//   MESURÉ     : l'instant du relâchement (pic de vitesse de la main vers l'avant) et la position des bras (capture).
//   INTERPRÉTÉ : la lueur illustre l'énergie qui monte des bras vers les mains (rien ne la mesure).
// Sobre par construction : trait fin, couleur douce, pas d'éclat fort (retour client : l'éclat fatigue l'œil).
// Va bien avec l'oiseau (« Oiseau_Main ») : la lueur monte, l'oiseau part à la main.
//
// Feature : se désactive avec la case de « Features > Montee_Puissance ».
[DefaultExecutionOrder(160)]
public class MonteePuissance : MonoBehaviour
{
    [Header("Repérer le relâchement (relancer le Play après un changement)")]
    [Range(0.2f, 0.95f)] public float seuilGeste = 0.5f;
    public float vitesseMinimale = 0.6f;
    public float ecartGestes = 2f;
    public float apresSaut = 1f;

    [Header("Réglage à la main (remplace la détection)")]
    public bool relachementsManuels;
    public List<float> relachements = new List<float>();

    [Header("Apparence")]
    [Tooltip("Durée (s) de la montée avant le relâchement")]
    public float duree = 1.3f;
    [Tooltip("Durée (s) de l'extinction après le relâchement")]
    public float extinction = 0.35f;
    [Tooltip("Longueur de la traînée de lueur, en part du bras")]
    [Range(0.1f, 1f)] public float traine = 0.45f;
    public Color couleur = new Color(1f, 0.62f, 0.12f);
    [Range(0.004f, 0.06f)] public float largeur = 0.04f;
    [Tooltip("Distance (m) entre la lueur et le bras, pour qu'elle ne soit pas cachée par le corps")]
    public float ecart = 0.06f;

    const int Points = 24;

    Animator animator;
    InsolePlayback semelles;
    readonly List<float> relaches = new List<float>();
    bool analyse;
    Material materiau;
    Transform epauleG, coudeG, mainG, epauleD, coudeD, mainD, colonne;
    LineRenderer ligneG, ligneD;
    readonly Vector3[] pts = new Vector3[Points];

    void Start()
    {
        var reglages = FindAnyObjectByType<ReglagesCaptation>();
        animator = reglages != null ? reglages.animator : null;
        semelles = reglages != null ? reglages.semelles : null;
        if (animator == null) { Debug.LogError($"{name} : personnage introuvable (REGLAGES_CAPTATION).", this); enabled = false; return; }
        epauleG = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm); coudeG = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm); mainG = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        epauleD = animator.GetBoneTransform(HumanBodyBones.RightUpperArm); coudeD = animator.GetBoneTransform(HumanBodyBones.RightLowerArm); mainD = animator.GetBoneTransform(HumanBodyBones.RightHand);
        colonne = animator.GetBoneTransform(HumanBodyBones.Spine);
        if (epauleG == null || coudeG == null || mainG == null || epauleD == null || coudeD == null || mainD == null || colonne == null)
        { Debug.LogError($"{name} : os des bras introuvables (Avatar Humanoid requis).", this); enabled = false; return; }

        var shader = Shader.Find("Sprites/Default");
        materiau = new Material(shader) { name = "Montee_Puissance" };
        ligneG = Creer("Bras_Gauche");
        ligneD = Creer("Bras_Droit");
    }

    void OnDisable()
    {
        if (ligneG != null) ligneG.enabled = false;
        if (ligneD != null) ligneD.enabled = false;
    }

    void OnEnable()
    {
        if (ligneG != null) ligneG.enabled = true;
        if (ligneD != null) ligneD.enabled = true;
    }

    void OnDestroy() { if (materiau != null) Destroy(materiau); }

    LineRenderer Creer(string nom)
    {
        var g = new GameObject(nom);
        g.transform.SetParent(transform, false);
        var l = g.AddComponent<LineRenderer>();
        l.useWorldSpace = true;
        l.positionCount = Points;
        l.sharedMaterial = materiau;
        l.numCapVertices = 4;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        l.receiveShadows = false;
        l.alignment = LineAlignment.View;
        return l;
    }

    void LateUpdate()
    {
        if (!AnalyseMouvement.TempsCourant(animator, out float t)) return;
        if (!analyse) { Analyser(); analyse = true; }

        // Phase en cours : p va de 0 (début de la montée) à 1 (relâchement) ; ensuite la lueur s'éteint
        float p = -1f, fondu = 1f;
        foreach (float r in relaches)
        {
            if (t >= r - duree && t <= r) { p = (t - (r - duree)) / duree; break; }
            if (t > r && t <= r + extinction) { p = 1f; fondu = 1f - (t - r) / extinction; break; }
        }
        if (p < 0f) { ligneG.positionCount = 0; ligneD.positionCount = 0; return; }

        Dessiner(ligneG, epauleG, coudeG, mainG, p, fondu);
        Dessiner(ligneD, epauleD, coudeD, mainD, p, fondu);
    }

    void Dessiner(LineRenderer l, Transform epaule, Transform coude, Transform main, float p, float fondu)
    {
        // Trajet épaule → coude → main, écarté du corps
        Vector3 axe = colonne.position;
        for (int i = 0; i < Points; i++)
        {
            float s = i / (float)(Points - 1);
            Vector3 q = s < 0.5f ? Vector3.Lerp(epaule.position, coude.position, s * 2f) : Vector3.Lerp(coude.position, main.position, (s - 0.5f) * 2f);
            Vector3 dehors = q - axe; dehors.y = 0f;
            pts[i] = q + (dehors.sqrMagnitude > 1e-6f ? dehors.normalized : Vector3.up) * ecart;
        }
        l.positionCount = Points;
        l.SetPositions(pts);

        // La tête de la lueur accélère vers la main ; sa traînée s'allonge et devient plus vive avec la montée
        float tete = Mathf.Lerp(0.05f, 1f, p * p);
        float queue = Mathf.Max(0f, tete - traine);
        float intensite = Mathf.Lerp(0.25f, 1f, p) * fondu;

        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(couleur, 0f), new GradientColorKey(Color.Lerp(couleur, Color.white, 0.7f), 1f) },
            new[]
            {
                new GradientAlphaKey(0f, Mathf.Clamp01(queue)),
                new GradientAlphaKey(intensite, Mathf.Clamp01(Mathf.Max(tete - 0.02f, queue + 0.01f))),
                new GradientAlphaKey(0f, Mathf.Clamp01(tete + 0.03f)),
            });
        l.colorGradient = g;
        l.widthMultiplier = largeur * Mathf.Lerp(0.6f, 1.3f, p);
        l.enabled = true;
    }

    void Analyser()
    {
        relaches.Clear();
        var e = AnalyseMouvement.Echantillonner(animator, semelles, apresSaut);
        if (e == null) { Debug.LogWarning($"{name} : mouvement non analysable.", this); return; }
        if (relachementsManuels) relaches.AddRange(relachements);
        else
        {
            var v = new float[e.n];
            for (int i = 0; i < e.n; i++) v[i] = Mathf.Max(e.vitesseAvantG[i], e.vitesseAvantD[i]);
            foreach (int i in AnalyseMouvement.TrouverPics(v, e.pas, e.debutUtile, seuilGeste, vitesseMinimale, ecartGestes))
                relaches.Add(i * e.pas);
        }
        foreach (float r in relaches) Debug.Log($"{name} : montée en puissance, relâchement à {r:F2} s.", this);
        if (relaches.Count == 0) Debug.LogWarning($"{name} : aucun relâchement trouvé (baisser « Seuil Geste »).", this);
    }
}
