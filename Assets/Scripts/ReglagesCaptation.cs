using UnityEngine;

/// <summary>
/// Réglages d'une captation, au même endroit : le mouvement, le fichier des semelles et le fichier EMG.
/// Pour changer de prise (par exemple mettre celle du professionnel), il suffit de modifier ces champs
/// sur l'objet « REGLAGES_CAPTATION » de la scène Captation, puis d'appuyer sur Play.
/// </summary>
[DefaultExecutionOrder(-100)]   // avant les lecteurs, qui chargent leurs fichiers au Start
public class ReglagesCaptation : MonoBehaviour
{
    [Header("LA PRISE (à changer pour une nouvelle captation)")]
    [Tooltip("Animation de la capture (le clip contenu dans le FBX, importé en Rig > Humanoid)")]
    public AnimationClip mouvement;
    [Tooltip("Fichier des semelles Moticon, dans Assets/StreamingAssets (avec l'extension)")]
    public string fichierSemelles = "";
    [Tooltip("Fichier EMG des avant-bras (t_s,adc1_brut,adc2_brut), dans Assets/StreamingAssets (avec l'extension)")]
    public string fichierEMG = "";

    [Header("Placement")]
    [Tooltip("Remonte le personnage (m) si les pieds s'enfoncent dans le sol, valeur négative pour le descendre. " +
             "Réglable pendant le Play.")]
    [Range(-0.2f, 0.2f)] public float hauteurPersonnage = 0.03f;
    float hauteurAppliquee;

    [Header("Synchronisation")]
    [Tooltip("temps_EMG = temps_animation + décalage (s). À régler pour chaque prise.")]
    public float decalageEMG = 0f;
    [Tooltip("Coché : le décalage EMG est lu dans StreamingAssets/DonneesPro/decalages_emg.csv (calculé à partir des " +
             "mouvements des poignets). Décoché : la valeur ci-dessus est utilisée telle quelle.")]
    public bool decalageEMGAuto = true;
    [Tooltip("Ajustement fin (s) des semelles, ajouté à la synchro automatique sur le saut")]
    public float ajustementSemelles = 0f;
    [Tooltip("Coché : la synchro des semelles est lue dans StreamingAssets/DonneesPro/decalages_semelles.csv. " +
             "Décoché : elle est cherchée au Play sur le saut (plus fragile).")]
    public bool synchroSemellesAuto = true;

    [Header("Gestes de synchronisation (début de la prise)")]
    [Tooltip("Instant (s d'animation) où finissent les gestes de synchronisation (trois tours de poignet puis le saut) : " +
             "la version navigateur peut commencer là, et le bouton « Début » du Play saute jusque-là. " +
             "-1 : trouvé automatiquement (réception du saut, voir decalages_semelles.csv). Mettre une valeur si l'automatique se trompe.")]
    public float finSynchro = -1f;
    /// <summary>Le mouvement reprend un peu après la réception du saut : marge ajoutée à la réception (s).</summary>
    public const float MargeApresSaut = 0.5f;

    /// <summary>Fin des gestes de synchronisation (s d'animation), ou -1 si inconnue. Valable après le Start des semelles.</summary>
    public float FinSynchro
    {
        get
        {
            if (finSynchro >= 0f) return finSynchro;
            if (semelles != null && semelles.MocapJumpLanding >= 0f) return semelles.MocapJumpLanding + MargeApresSaut;
            return -1f;
        }
    }

    [Header("Liens (déjà remplis, ne pas toucher)")]
    public Animator animator;
    public InsolePlayback semelles;
    public LecteurEMG_Dual emg;
    [Tooltip("Duos seulement : le second personnage, sans capteurs")]
    public Animator partenaire;

    void Awake()
    {
        if (animator == null || semelles == null || emg == null)
        {
            Debug.LogError("[Captation] Un lien est vide sur ReglagesCaptation.", this);
            return;
        }

        // Remplace le clip du contrôleur par celui choisi, sans modifier le contrôleur sur le disque
        if (mouvement != null && animator.runtimeAnimatorController != null)
        {
            var remplacement = new AnimatorOverrideController(animator.runtimeAnimatorController);
            var origine = remplacement.animationClips[0];
            remplacement[origine] = mouvement;
            animator.runtimeAnimatorController = remplacement;
        }

        if (decalageEMGAuto) LireDecalageEMG();
        AppliquerHauteur();
        semelles.fileName = fichierSemelles;
        semelles.syncFineTune = ajustementSemelles;
        semelles.offsetSeconds = ajustementSemelles;   // reste appliqué si aucun saut de synchro n'est trouvé
        if (synchroSemellesAuto) LireSynchroSemelles();
        emg.nomFichier = fichierEMG;
        emg.decalage = decalageEMG;
    }

    void LireSynchroSemelles()
    {
        var c = LigneDe("DonneesPro/decalages_semelles.csv", fichierSemelles);
        if (c == null || c.Length < 3 || !Nombre(c[1], out float d) || !Nombre(c[2], out float reception)) return;
        semelles.ImposerSynchro(d + ajustementSemelles, reception);
        string fiabilite = c.Length > 3 ? c[3].Trim() : "";
        Debug.Log($"[Captation] Synchro semelles {d:+0.00;-0.00} s ({fiabilite}) lue dans decalages_semelles.csv.", this);
        if (fiabilite == "incertain")
            Debug.LogWarning("[Captation] Synchro semelles incertaine : à vérifier, corriger avec « Ajustement Semelles ».", this);
    }

    // Ligne d'un fichier « nom;valeurs… » de StreamingAssets correspondant au fichier de données donné
    static string[] LigneDe(string table, string fichier)
    {
        var lignes = DonneesFichiers.Lignes(table);   // lu aussi dans la version navigateur
        if (lignes == null) return null;
        string nom = System.IO.Path.GetFileName(fichier);
        foreach (var ligne in lignes)
        {
            var c = ligne.Split(';');
            if (c[0].Trim() == nom) return c;
        }
        return null;
    }

    static bool Nombre(string s, out float v) => float.TryParse(s, System.Globalization.NumberStyles.Float,
                                                                  System.Globalization.CultureInfo.InvariantCulture, out v);

    void Update()
    {
        // Permet de régler le décalage EMG pendant le Play
        if (emg != null) emg.decalage = decalageEMG;
        if (animator != null) AppliquerHauteur();
    }

    void LireDecalageEMG()
    {
        var lignes = DonneesFichiers.Lignes("DonneesPro/decalages_emg.csv");   // lu aussi dans la version navigateur
        if (lignes == null) return;
        string nom = System.IO.Path.GetFileName(fichierEMG);
        foreach (var ligne in lignes)
        {
            var c = ligne.Split(';');
            if (c.Length < 2 || c[0].Trim() != nom) continue;
            if (!float.TryParse(c[1], System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out float d)) return;
            decalageEMG = d;
            string fiabilite = c.Length > 2 ? c[2].Trim() : "";
            Debug.Log($"[Captation] Décalage EMG {d:+0.00;-0.00} s ({fiabilite}) lu dans decalages_emg.csv.", this);
            if (fiabilite == "incertain")
                Debug.LogWarning("[Captation] Décalage EMG incertain : à vérifier, et à régler à la main au besoin " +
                                 "(décocher « Decalage EMG Auto »).", this);
            return;
        }
    }

    // On n'ajoute que la différence : le mouvement (root motion) continue de déplacer le personnage
    void AppliquerHauteur()
    {
        Vector3 ecart = Vector3.up * (hauteurPersonnage - hauteurAppliquee);
        animator.transform.position += ecart;
        if (partenaire != null) partenaire.transform.position += ecart;
        hauteurAppliquee = hauteurPersonnage;
    }
}
