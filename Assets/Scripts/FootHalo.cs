using UnityEngine;

// Halo lumineux posé au sol sous un pied.
// Taille et opacité = force normalisée ; position = centre de pression (COP) des semelles, du talon vers les orteils.
[RequireComponent(typeof(MeshRenderer))]
public class FootHalo : MonoBehaviour
{
    public InsolePlayback insoles;
    public Animator animator;
    public bool isLeftFoot = true;

    [Header("Apparence")]
    public Color color = new Color(1f, 0.55f, 0.15f);
    public float minSize = 0.15f;   // diamètre (m) sans appui
    public float maxSize = 0.8f;    // diamètre (m) avec tout le poids
    [Range(0f, 1f)] public float minAlpha = 0.05f;

    [Header("Sol")]
    [Tooltip("Cherche le sol sous le pied par un rayon vers le bas (nécessite un Collider sur le sol)")]
    public bool autoGround = true;
    [Tooltip("Hauteur utilisée si aucun sol n'est trouvé (ou si Auto Ground est décoché)")]
    public float groundHeight = 0.005f;
    [Tooltip("Petit décalage au-dessus du sol pour éviter le scintillement")]
    public float groundOffset = 0.005f;

    public enum ModeCOP { Reel, Amplifie }

    [Header("Centre de pression (COP)")]
    public bool useCOP = true;
    [Tooltip("Reel = position mesurée (en Tai chi le COP bouge peu, surtout talon / milieu du pied).\n" +
             "Amplifie = étendue habituelle du COP sur la prise (5e → 95e centile) étirée sur toute la longueur du pied.")]
    public ModeCOP modeCOP = ModeCOP.Amplifie;
    [Tooltip("Mode Amplifie : part de la longueur du pied parcourue (0.8 = de 10 % à 90 % de la longueur)")]
    [Range(0.2f, 1f)] public float amplitude = 0.8f;
    [Tooltip("Distance (m) entre la cheville et l'arrière du talon")]
    public float heelBack = 0.06f;
    [Tooltip("Distance (m) entre l'os des orteils et le bout du pied")]
    public float toeForward = 0.04f;
    [Tooltip("Largeur de la semelle (m) : COP x = ±0.5 correspond à ± la moitié de cette largeur")]
    public float footWidth = 0.10f;
    [Tooltip("Inverser si le halo va vers le talon quand le poids passe sur l'avant du pied")]
    public bool invertCopY = false;
    [Tooltip("Inverser si le halo part du mauvais côté (intérieur/extérieur du pied)")]
    public bool invertCopX = false;

    Transform foot, toes;
    MeshRenderer rend;
    MaterialPropertyBlock mpb;
    float currentGroundY;
    bool ready;

    // Dernières positions calculées, pour l'affichage de debug dans la vue Scene
    Vector3 dbgHeel, dbgToe, dbgCop;

    void Start()
    {
        // Messages explicites plutôt qu'une NullReferenceException silencieuse
        if (animator == null) { Debug.LogError($"{name} : le champ 'Animator' de FootHalo est vide.", this); return; }
        if (insoles == null)  { Debug.LogError($"{name} : le champ 'Insoles' de FootHalo est vide.", this); return; }

        foot = animator.GetBoneTransform(isLeftFoot ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
        toes = animator.GetBoneTransform(isLeftFoot ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
        if (foot == null) { Debug.LogError($"{name} : os du pied introuvable (l'Animator doit utiliser un Avatar Humanoid).", this); return; }
        if (toes == null) Debug.LogWarning($"{name} : os des orteils non mappé dans l'Avatar, direction du pied estimée.", this);

        // Le Quad par défaut possède un MeshCollider : on le coupe pour que le rayon vers le sol ne le touche pas
        var col = GetComponent<Collider>();
        if (col != null) col.enabled = false;

        rend = GetComponent<MeshRenderer>();
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // un halo lumineux ne projette pas d'ombre
        rend.receiveShadows = false;
        mpb = new MaterialPropertyBlock();
        mpb.SetTexture("_BaseMap", MakeRadialTexture(128));

        currentGroundY = groundHeight;
        ready = true;
    }

    void LateUpdate()
    {
        if (!ready) return;

        float f = Mathf.Clamp01(isLeftFoot ? insoles.LeftNorm : insoles.RightNorm);

        // --- Repère du pied projeté au sol : talon → bout du pied ---
        Vector3 ankle = foot.position;
        Vector3 forward = toes != null ? toes.position - ankle : animator.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f) forward = animator.transform.forward;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);   // vers la droite du pied

        Vector3 heel = ankle - forward * heelBack;
        Vector3 toeTip = toes != null ? toes.position + forward * toeForward : ankle + forward * 0.18f;
        heel.y = toeTip.y = 0f;

        // --- Position horizontale : COP si disponible, sinon sous la cheville (comportement d'origine) ---
        Vector3 p = ankle;
        if (useCOP && insoles.HasCOP)
        {
            Vector2 cop = isLeftFoot ? insoles.LeftCOP : insoles.RightCOP;
            float y = invertCopY ? -cop.y : cop.y;
            float x = invertCopX ? -cop.x : cop.x;
            if (modeCOP == ModeCOP.Amplifie)
            {
                // Étendue habituelle de ce pied sur la prise, dans le même sens que y / x ci-dessus
                Vector2 p05 = isLeftFoot ? insoles.LeftCopP05 : insoles.RightCopP05;
                Vector2 p95 = isLeftFoot ? insoles.LeftCopP95 : insoles.RightCopP95;
                y = Etirer(y, invertCopY ? -p95.y : p05.y, invertCopY ? -p05.y : p95.y);
                x = Etirer(x, invertCopX ? -p95.x : p05.x, invertCopX ? -p05.x : p95.x);
            }
            // x > 0 = côté intérieur du pied : vers la droite pour le pied gauche, vers la gauche pour le pied droit
            float versDroite = isLeftFoot ? x : -x;
            p = Vector3.Lerp(heel, toeTip, Mathf.Clamp01(y + 0.5f))   // -0.5 = talon, +0.5 = bout du pied
              + right * (Mathf.Clamp(versDroite, -0.5f, 0.5f) * footWidth);
        }

        // --- Hauteur : on cherche le sol sous le pied ---
        if (autoGround &&
            Physics.Raycast(new Vector3(p.x, ankle.y + 0.5f, p.z), Vector3.down, out RaycastHit hit, 3f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            currentGroundY = hit.point.y;
        else if (!autoGround)
            currentGroundY = groundHeight;
        // (si le rayon ne touche rien, on garde la dernière hauteur trouvée)

        p.y = currentGroundY + groundOffset;
        transform.SetPositionAndRotation(p, Quaternion.Euler(90f, 0f, 0f));

        dbgHeel = new Vector3(heel.x, p.y, heel.z);
        dbgToe  = new Vector3(toeTip.x, p.y, toeTip.z);
        dbgCop  = p;

        float s = Mathf.Lerp(minSize, maxSize, f);
        transform.localScale = new Vector3(s, s, 1f);

        Color c = color;
        c.a = Mathf.Lerp(minAlpha, 1f, f);
        mpb.SetColor("_BaseColor", c);
        rend.SetPropertyBlock(mpb);
    }

    // Vue Scene (pendant Play) : ligne talon → orteils et point du COP
    void OnDrawGizmos()
    {
        if (!ready) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(dbgHeel, dbgToe);
        Gizmos.DrawWireSphere(dbgHeel, 0.015f);
        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(dbgCop, 0.02f);
    }

    // Étire la valeur v de [bas ; haut] vers [-amplitude/2 ; +amplitude/2]
    float Etirer(float v, float bas, float haut)
    {
        if (haut - bas < 1e-3f) return v;
        return (Mathf.InverseLerp(bas, haut, v) - 0.5f) * amplitude;
    }

    // Texture de disque au bord doux, générée par le script
    static Texture2D MakeRadialTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f) / size * 2f - 1f;
            float dy = (y + 0.5f) / size * 2f - 1f;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - d);
            a = a * a;   // dégradé plus doux vers le bord
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        return tex;
    }
}
