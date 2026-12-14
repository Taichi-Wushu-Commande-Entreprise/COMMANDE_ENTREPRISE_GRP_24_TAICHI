using UnityEngine;

// CORRECTION D'UN POIGNET mal capté (marqueurs de la main mal lus), sur un intervalle du mouvement.
//
// Exemple : dans Duo_PingYuan, à partir de 28 s, le poignet droit de Mathias (le partenaire) part en torsion (environ 60°
// puis 77° alors que l'autre main reste à moins de 20°) : la main rentre dans la hanche. Sur l'intervalle choisi, la main
// est ramenée doucement vers l'axe de l'avant-bras (poignet droit) ; hors de l'intervalle, le mouvement capté est intact.
// C'est une correction de données, pas un effet : elle se désactive comme les autres ajouts, sous « Features ».
[DefaultExecutionOrder(-90)]   // après l'animation, avant les features qui lisent les mains
public class CorrectionPoignet : MonoBehaviour
{
    public enum Personnage { Principal, Partenaire }
    public enum Cote { Droite, Gauche }

    public Personnage personnage = Personnage.Partenaire;
    public Cote main = Cote.Droite;
    [Tooltip("Début de la correction (s, temps du mouvement)")]
    public float debut = 28f;
    [Tooltip("Fin de la correction (s) ; négatif = jusqu'à la fin du mouvement")]
    public float fin = -1f;
    [Tooltip("Durée (s) de la transition au début et à la fin")]
    public float rampe = 0.4f;
    [Tooltip("1 = poignet ramené dans l'axe de l'avant-bras ; 0,5 = à mi-chemin")]
    [Range(0f, 1f)] public float force = 1f;

    Animator animator;
    Transform avantBras, osMain;

    void Start()
    {
        var reglages = FindAnyObjectByType<ReglagesCaptation>();
        animator = reglages == null ? null : personnage == Personnage.Partenaire ? reglages.partenaire : reglages.animator;
        if (animator == null) { Debug.LogWarning($"{name} : personnage introuvable ({personnage}).", this); enabled = false; return; }
        avantBras = animator.GetBoneTransform(main == Cote.Droite ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
        osMain = animator.GetBoneTransform(main == Cote.Droite ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
        if (avantBras == null || osMain == null) { Debug.LogWarning($"{name} : os du bras introuvables.", this); enabled = false; }
    }

    void LateUpdate()
    {
        var clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0) return;
        float duree = clips[0].clip.length;
        float t = Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f) * duree;
        float f = fin < 0f ? duree + rampe : fin;

        float entree = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(debut - rampe, debut, t));
        float sortie = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(f, f + rampe, t));
        float w = Mathf.Min(entree, sortie) * force;
        if (w <= 0.001f) return;

        // Rotation de la main par rapport à l'avant-bras, ramenée vers « aucune rotation » (poignet dans l'axe)
        Quaternion relative = Quaternion.Inverse(avantBras.rotation) * osMain.rotation;
        osMain.rotation = avantBras.rotation * Quaternion.Slerp(relative, Quaternion.identity, w);
    }
}
