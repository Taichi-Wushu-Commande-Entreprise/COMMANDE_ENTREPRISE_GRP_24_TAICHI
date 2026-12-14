using UnityEngine;
using UnityEngine.Playables;

// SOURCE DE DONNÉES : activité de chaque partie du corps, calculée à partir de la capture de mouvement.
// Aucun effet visuel ici (les effets lisent Activite()).
//
// Au lancement, le mouvement est parcouru une fois en entier et l'activité est mémorisée. Avantages pour une relecture :
//  - le lissage est centré : il n'ajoute AUCUN retard, donc il ne fausse pas l'ordre pieds → mains ;
//  - pause, ralenti, retour en arrière et bouclage fonctionnent sans à-coups ;
//  - chaque partie est normalisée par sa propre valeur forte sur la prise (95e centile).
// Pour passer au temps réel, il suffira d'une autre source offrant Activite().
[DefaultExecutionOrder(50)]   // après InsolePlayback, qui parcourt lui aussi l'animation au Start
public class SourceActiviteCorps : MonoBehaviour
{
    public enum Partie { GenouG, GenouD, Bassin, Taille, EpauleG, EpauleD, CoudeG, CoudeD, MainG, MainD }
    const int NbParties = 10;

    [Tooltip("Animator (Humanoid) du personnage")]
    public Animator animator;
    [Tooltip("À remplir seulement si l'animation est jouée par une Timeline")]
    public PlayableDirector timeline;
    [Tooltip("Lissage (s) des vitesses. Centré : n'ajoute pas de retard")]
    [Range(0.03f, 0.5f)] public float lissage = 0.15f;

    public bool Pret { get; private set; }

    const int MaxEchantillons = 4000;   // borne le temps de préparation des très longues prises
    float pas;
    float[][] activite;                 // [partie][échantillon], 0..1

    void Start()
    {
        if (animator == null)   // prefab de Assets/Features : personnage trouvé au démarrage
        {
            var reglages = FindAnyObjectByType<ReglagesCaptation>();
            if (reglages != null) { animator = reglages.animator; if (timeline == null) timeline = reglages.semelles.timeline; }
        }
        if (animator == null || !animator.isHuman)
        {
            Debug.LogError($"{name} : SourceActiviteCorps a besoin d'un Animator Humanoid.", this);
            return;
        }
        Preparer();
    }

    /// <summary>Activité de la partie à l'instant courant : 0 = immobile, 1 = forte pour cette prise.</summary>
    public float Activite(Partie p)
    {
        if (!Pret) return 0f;
        float[] s = activite[(int)p];
        float x = Mathf.Clamp(TempsCourant() / pas, 0f, s.Length - 1);
        int i = Mathf.Min((int)x, s.Length - 2);
        return Mathf.Lerp(s[i], s[i + 1], x - i);
    }

    /// <summary>Instant (s) dans l'animation. Même règle qu'InsolePlayback.</summary>
    public float TempsCourant()
    {
        if (animator == null) return 0f;
        if (timeline != null) return (float)timeline.time;
        var clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0) return 0f;
        float n = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
        n = clips[0].clip.isLooping ? Mathf.Repeat(n, 1f) : Mathf.Clamp01(n);
        return n * clips[0].clip.length;
    }

    Transform Os(HumanBodyBones b) => animator.GetBoneTransform(b);

    void Preparer()
    {
        Transform bassin = Os(HumanBodyBones.Hips);
        Transform tronc = Os(HumanBodyBones.UpperChest);
        if (tronc == null) tronc = Os(HumanBodyBones.Chest);
        if (tronc == null) tronc = Os(HumanBodyBones.Spine);
        Transform[] cuisse = { Os(HumanBodyBones.LeftUpperLeg), Os(HumanBodyBones.RightUpperLeg) };
        Transform[] jambe  = { Os(HumanBodyBones.LeftLowerLeg), Os(HumanBodyBones.RightLowerLeg) };
        Transform[] bras   = { Os(HumanBodyBones.LeftUpperArm), Os(HumanBodyBones.RightUpperArm) };
        Transform[] avant  = { Os(HumanBodyBones.LeftLowerArm), Os(HumanBodyBones.RightLowerArm) };
        Transform[] main   = { Os(HumanBodyBones.LeftHand), Os(HumanBodyBones.RightHand) };

        // --- 1) Durée et façon de se placer à un instant ---
        float duree; int etat = 0; double avantTimeline = 0;
        bool racine = animator.applyRootMotion;
        var culling = animator.cullingMode;
        // Sinon, sur le site, le personnage pas encore affiché reste figé pendant le parcours (activité nulle)
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        Vector3 position = animator.transform.position; Quaternion rotation = animator.transform.rotation;
        if (timeline != null)
        {
            if (!timeline.playableGraph.IsValid()) timeline.RebuildGraph();
            avantTimeline = timeline.time;
            duree = (float)timeline.duration;
        }
        else
        {
            animator.Update(0f);
            var clips = animator.GetCurrentAnimatorClipInfo(0);
            if (clips.Length == 0) { Debug.LogError($"{name} : aucune animation jouée par l'Animator.", this); return; }
            duree = clips[0].clip.length;
            etat = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            animator.applyRootMotion = false;
        }
        pas = Mathf.Max(1f / 30f, duree / MaxEchantillons);
        int n = Mathf.Max(3, Mathf.FloorToInt(duree / pas));

        // --- 2) Parcours du mouvement : on relève positions et orientations ---
        var pBassin = new Vector3[n]; var rTaille = new Quaternion[n];
        var rGenou = new Quaternion[2, n]; var rEpaule = new Quaternion[2, n]; var rCoude = new Quaternion[2, n];
        var pMain = new Vector3[2, n];
        for (int i = 0; i < n; i++)
        {
            float t = i * pas;
            if (timeline != null) { timeline.time = t; timeline.Evaluate(); }
            else { animator.Play(etat, 0, t / duree); animator.Update(0f); }

            pBassin[i] = bassin.position;
            rTaille[i] = tronc.rotation;
            for (int c = 0; c < 2; c++)
            {
                rGenou[c, i]  = Quaternion.Inverse(cuisse[c].rotation) * jambe[c].rotation;
                rEpaule[c, i] = Quaternion.Inverse(tronc.rotation) * bras[c].rotation;
                rCoude[c, i]  = Quaternion.Inverse(bras[c].rotation) * avant[c].rotation;
                pMain[c, i]   = main[c].position - tronc.position;   // la main par rapport au buste
            }
        }

        // --- 3) Retour au début ---
        if (timeline != null) { timeline.time = avantTimeline; timeline.Evaluate(); }
        else
        {
            animator.Play(etat, 0, 0f);
            animator.Update(0f);
            animator.applyRootMotion = racine;
            animator.cullingMode = culling;
        }
        animator.transform.SetPositionAndRotation(position, rotation);

        // --- 4) Vitesses lissées et normalisées ---
        activite = new float[NbParties][];
        activite[(int)Partie.Bassin] = Normaliser(Vitesse(i => pBassin[i], n));
        activite[(int)Partie.Taille] = Normaliser(Rotation(i => rTaille[i], n));
        for (int c = 0; c < 2; c++)
        {
            int cote = c;
            activite[(int)Partie.GenouG + c]  = Normaliser(Rotation(i => rGenou[cote, i], n));
            activite[(int)Partie.EpauleG + c] = Normaliser(Rotation(i => rEpaule[cote, i], n));
            activite[(int)Partie.CoudeG + c]  = Normaliser(Rotation(i => rCoude[cote, i], n));
            activite[(int)Partie.MainG + c]   = Normaliser(Vitesse(i => pMain[cote, i], n));
        }
        Pret = true;
    }

    // Vitesse (m/s) par différence centrée : symétrique dans le temps, donc sans retard
    float[] Vitesse(System.Func<int, Vector3> p, int n)
    {
        var v = new float[n];
        for (int i = 0; i < n; i++)
        {
            int a = Mathf.Max(i - 1, 0), b = Mathf.Min(i + 1, n - 1);
            v[i] = Vector3.Distance(p(a), p(b)) / ((b - a) * pas);
        }
        return v;
    }

    // Vitesse de rotation (degrés/s), différence centrée
    float[] Rotation(System.Func<int, Quaternion> r, int n)
    {
        var v = new float[n];
        for (int i = 0; i < n; i++)
        {
            int a = Mathf.Max(i - 1, 0), b = Mathf.Min(i + 1, n - 1);
            v[i] = Quaternion.Angle(r(a), r(b)) / ((b - a) * pas);
        }
        return v;
    }

    // Lissage gaussien centré puis division par le 95e centile
    float[] Normaliser(float[] v)
    {
        int n = v.Length, k = Mathf.Max(1, Mathf.CeilToInt(3f * lissage / pas));
        var lisse = new float[n];
        for (int i = 0; i < n; i++)
        {
            float somme = 0f, poids = 0f;
            for (int j = Mathf.Max(0, i - k); j <= Mathf.Min(n - 1, i + k); j++)
            {
                float d = (j - i) * pas / lissage, g = Mathf.Exp(-0.5f * d * d);
                somme += g * v[j]; poids += g;
            }
            lisse[i] = somme / poids;
        }
        var tri = (float[])lisse.Clone();
        System.Array.Sort(tri);
        float fort = Mathf.Max(tri[Mathf.FloorToInt(0.95f * (n - 1))], 1e-4f);
        for (int i = 0; i < n; i++) lisse[i] = Mathf.Clamp01(lisse[i] / fort);
        return lisse;
    }
}
