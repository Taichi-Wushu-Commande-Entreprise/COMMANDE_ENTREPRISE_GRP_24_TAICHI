using System.Collections.Generic;
using UnityEngine;

// PIEDS FIXES au moment d'émettre la force (ex. Ban Lan Chui : le coup de poing).
//
// Dans la capture, les pieds glissent un peu pendant l'émission de force ; dans la forme, ils restent posés.
// Cette feature repère l'émission (le pic de vitesse d'une main vers l'avant) et, pendant une fenêtre autour, fixe les
// deux pieds là où ils étaient au début de la fenêtre : les jambes sont recalculées (IK à deux os) et la pose du pied est
// conservée ; hors de la fenêtre, le mouvement n'est pas modifié. Les transitions sont adoucies.
// Le reste du corps reste animé par la capture.
//
// Feature : se désactive avec la case de « Features > Pieds_Fixes ».
[DefaultExecutionOrder(-100)]   // avant les features qui lisent les os des pieds (halos, spirale, fleuve)
public class PiedsFixes : MonoBehaviour
{
    [Header("Repérer l'émission de force (relancer le Play après un changement)")]
    [Tooltip("Une émission est un pic de vitesse de la main vers l'avant qui atteint cette part du plus grand pic de la prise")]
    [Range(0.2f, 0.95f)] public float seuilGeste = 0.5f;
    [Tooltip("Vitesse minimale (m/s, par rapport au bassin) d'une émission")]
    public float vitesseMinimale = 0.8f;
    [Tooltip("Temps minimal (s) entre deux émissions")]
    public float ecartGestes = 1.5f;
    [Tooltip("Temps (s) ignoré après la réception du saut de synchronisation")]
    public float apresSaut = 1f;

    [Header("Fenêtre où les pieds sont fixes")]
    [Tooltip("Secondes avant le pic de l'émission")]
    public float avant = 0.7f;
    [Tooltip("Secondes après le pic de l'émission")]
    public float apres = 0.5f;
    [Tooltip("Durée (s) de la transition au début et à la fin")]
    public float rampe = 0.25f;

    [Header("Réglage à la main (remplace la détection)")]
    public bool fenetresManuelles;
    [Tooltip("Pour chaque ligne : x = début, y = fin (s, temps du mouvement)")]
    public List<Vector2> fenetres = new List<Vector2>();

    struct Fenetre { public float debut, fin; public Vector3 posG, posD; public Quaternion rotG, rotD; }   // poses dans le repère du personnage

    Animator animator;
    InsolePlayback semelles;
    Transform cuisseG, jambeG, piedG, cuisseD, jambeD, piedD;
    readonly List<Fenetre> liste = new List<Fenetre>();
    bool analyse;

    void Start()
    {
        var reglages = FindAnyObjectByType<ReglagesCaptation>();
        animator = reglages != null ? reglages.animator : null;
        semelles = reglages != null ? reglages.semelles : null;
        if (animator == null) { Debug.LogError($"{name} : personnage introuvable (REGLAGES_CAPTATION).", this); enabled = false; return; }
        cuisseG = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg); jambeG = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg); piedG = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        cuisseD = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg); jambeD = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg); piedD = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        if (cuisseG == null || jambeG == null || piedG == null || cuisseD == null || jambeD == null || piedD == null)
        { Debug.LogError($"{name} : os des jambes introuvables (Avatar Humanoid requis).", this); enabled = false; }
    }

    void LateUpdate()
    {
        if (!AnalyseMouvement.TempsCourant(animator, out float t)) return;
        if (!analyse) { Analyser(); analyse = true; }

        // Poids de fixation à cet instant (0 = animation, 1 = pieds fixes)
        float poids = 0f;
        int k = -1;
        for (int i = 0; i < liste.Count; i++)
        {
            float entree = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(liste[i].debut - rampe, liste[i].debut, t));
            float sortie = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(liste[i].fin, liste[i].fin + rampe, t));
            float w = Mathf.Min(entree, sortie);
            if (w > poids) { poids = w; k = i; }
        }
        if (k < 0 || poids <= 0.001f) return;

        var f = liste[k];
        Transform racine = animator.transform;
        PlacerPied(cuisseG, jambeG, piedG, racine.TransformPoint(f.posG), racine.rotation * f.rotG, poids);
        PlacerPied(cuisseD, jambeD, piedD, racine.TransformPoint(f.posD), racine.rotation * f.rotD, poids);
    }

    void Analyser()
    {
        liste.Clear();
        var e = AnalyseMouvement.Echantillonner(animator, semelles, apresSaut);
        if (e == null) { Debug.LogWarning($"{name} : mouvement non analysable.", this); return; }
        Transform racine = animator.transform;

        var intervalles = new List<Vector2>();
        if (fenetresManuelles) intervalles.AddRange(fenetres);
        else
        {
            var v = new float[e.n];
            for (int i = 0; i < e.n; i++) v[i] = Mathf.Max(e.vitesseAvantG[i], e.vitesseAvantD[i]);
            foreach (int i in AnalyseMouvement.TrouverPics(v, e.pas, e.debutUtile, seuilGeste, vitesseMinimale, ecartGestes))
                intervalles.Add(new Vector2(i * e.pas - avant, i * e.pas + apres));
        }

        foreach (var iv in intervalles)
        {
            int i = e.Indice(Mathf.Max(0f, iv.x));
            liste.Add(new Fenetre
            {
                debut = iv.x, fin = iv.y,
                posG = racine.InverseTransformPoint(e.piedG[i]), posD = racine.InverseTransformPoint(e.piedD[i]),
                rotG = Quaternion.Inverse(racine.rotation) * e.rotPiedG[i], rotD = Quaternion.Inverse(racine.rotation) * e.rotPiedD[i],
            });
            Debug.Log($"{name} : pieds fixes de {iv.x:F2} s à {iv.y:F2} s.", this);
        }
        if (liste.Count == 0) Debug.LogWarning($"{name} : aucune émission de force trouvée (baisser « Seuil Geste »).", this);
    }

    // Place le pied sur la cible (IK à deux os : cuisse, jambe) avec un poids de 0 à 1 ; le genou garde son sens de pliage
    static void PlacerPied(Transform cuisse, Transform jambe, Transform pied, Vector3 cible, Quaternion rotation, float poids)
    {
        Vector3 hanche = cuisse.position, genou = jambe.position, cheville = pied.position;
        float l1 = Vector3.Distance(hanche, genou), l2 = Vector3.Distance(genou, cheville);
        if (l1 < 1e-4f || l2 < 1e-4f) return;

        Vector3 visee = Vector3.Lerp(cheville, cible, poids) - hanche;
        float d = Mathf.Clamp(visee.magnitude, 0.05f, (l1 + l2) * 0.999f);
        Vector3 dir = visee.normalized;

        // Sens de pliage du genou : celui de l'animation (perpendiculaire à l'axe hanche → cheville)
        Vector3 axe = (cheville - hanche).normalized;
        Vector3 pole = genou - hanche;
        pole -= axe * Vector3.Dot(pole, axe);
        pole -= dir * Vector3.Dot(pole, dir);
        if (pole.sqrMagnitude < 1e-8f) pole = Vector3.Cross(dir, Vector3.right);
        pole.Normalize();

        float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
        float sinA = Mathf.Sqrt(1f - cosA * cosA);
        Vector3 nouveauGenou = hanche + dir * (cosA * l1) + pole * (sinA * l1);

        cuisse.rotation = Quaternion.FromToRotation(genou - hanche, nouveauGenou - hanche) * cuisse.rotation;
        Vector3 g = jambe.position;
        jambe.rotation = Quaternion.FromToRotation(pied.position - g, hanche + dir * d - g) * jambe.rotation;
        pied.rotation = Quaternion.Slerp(pied.rotation, rotation, poids);
    }
}
