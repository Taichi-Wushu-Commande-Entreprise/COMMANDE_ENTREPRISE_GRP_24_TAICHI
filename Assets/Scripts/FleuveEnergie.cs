using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// FLEUVE D'ÉNERGIE : pied → genou → hanche → dantian → buste → épaule → coude → main.
//
// MESURÉ     : l'éclat de chaque portion, à l'instant présent, sans aucun retard ajouté.
//              Jambes : poids porté par le pied (semelles) et mouvement de la jambe.
//              Taille, bras, mains : vitesse (capture de mouvement).
// INTERPRÉTÉ : le tracé, les flèches, leur sens (des pieds vers les mains) et leur vitesse, selon la tradition du Tai chi.
//
// Pour qu'on lise D'OÙ part l'énergie et OÙ elle va :
//   - un foyer s'allume au pied qui porte le poids (départ) et dans la paume (arrivée) ;
//   - des flèches lumineuses, pointe en avant et traîne derrière, vont de l'un à l'autre ;
//   - la couleur change en chemin : ambre au pied, vert jade à la taille, cyan à la main.
//   Un pied qui ne porte presque rien n'émet aucune flèche.
//
// Pendant les « phases inversées » (absorber, par exemple Lü), les flèches vont des MAINS vers les PIEDS.
// Ces phases sont une interprétation : elles sont saisies à la main dans l'Inspector, en temps d'animation.
//
// Touche G : afficher / masquer.
[DefaultExecutionOrder(200)]   // après l'animation et le placement du personnage
public class FleuveEnergie : MonoBehaviour
{
    [Header("Sources")]
    public Animator animator;
    [Tooltip("Semelles : poids porté par chaque pied")]
    public InsolePlayback insoles;
    public SourceActiviteCorps activite;

    [Header("Apparence")]
    [Tooltip("Matériau utilisant le shader TaiChi/FleuveEnergie")]
    public Material materiau;
    public bool afficher = true;
    [Tooltip("Couleur au départ (pied), à la taille et à l'arrivée (main)")]
    public Color couleurPied = new Color(1.00f, 0.26f, 0.01f);
    public Color couleurTaille = new Color(0.10f, 0.85f, 0.12f);
    public Color couleurMain = new Color(0.01f, 0.50f, 1.00f);
    [Tooltip("Éclat minimal, pour que le tracé reste devinable")]
    [Range(0f, 0.5f)] public float eclatMin = 0.3f;
    [Tooltip("Rayon (m) d'une portion calme / très active")]
    public float rayonMin = 0.02f, rayonMax = 0.055f;

    [Tooltip("Rayon (m) des foyers de départ (pied) et d'arrivée (main)")]
    public float rayonFoyer = 0.075f;

    [Header("Flèches (interprété)")]
    [Tooltip("Durée (s) du trajet d'une flèche du pied à la main, corps immobile / très actif")]
    public float dureeCalme = 4f, dureeActive = 2f;
    [Tooltip("Part du poids du corps en dessous de laquelle un pied n'émet rien / au-dessus de laquelle il émet pleinement")]
    [Range(0f, 1f)] public float chargeMin = 0.15f, chargePleine = 0.5f;

    [System.Serializable]
    public class PhaseInversee
    {
        public string nom;
        [Tooltip("Début et fin (s), en temps d'animation (affiché dans la légende)")]
        public float debut, fin;
    }

    [Header("Phases inversées : mains vers pieds (interprété)")]
    [Tooltip("Moments où l'on absorbe au lieu d'émettre. Liste vide = toujours des pieds vers les mains")]
    public PhaseInversee[] phasesInversees = new PhaseInversee[0];
    [Tooltip("Durée (s) de l'effacement des flèches avant et après un changement de sens")]
    [Range(0.05f, 1f)] public float transition = 0.3f;

    [Header("Légende")]
    public bool afficherLegende = true;

    // Un tube par branche : jambe G, jambe D, tronc, bras G, bras D, puis 4 foyers : pied G, pied D, main G, main D
    const int Cotes = 10, ParPortion = 20, NbTubes = 5, NbBranches = 9;
    class Branche
    {
        public Vector3[] points; public float[] eclat, u;   // aux articulations
        public int debut;                                   // premier anneau dans le maillage
        public bool foyer;                                  // boule de départ / d'arrivée au lieu d'un tube
        public float source = 1f;                           // force des flèches (0 = aucune)
        public Color teinte; public float rayon;            // foyers seulement
        public int Anneaux => (points.Length - 1) * ParPortion + 1;
    }
    readonly Branche[] branches = new Branche[NbBranches];

    Transform bassin, tronc;
    readonly Transform[] pied = new Transform[2], genou = new Transform[2], hanche = new Transform[2],
                         epaule = new Transform[2], coude = new Transform[2], main = new Transform[2];
    Mesh maillage;
    GameObject objet;
    Vector3[] sommets, normales; Color[] couleurs; Vector2[] uvs;
    float phase;
    float sens = 1f, force = 1f;       // sens des flèches et visibilité pendant le changement
    PhaseInversee phaseCourante;
    static readonly int IdPhase = Shader.PropertyToID("_TC_FleuvePhase"), IdFleches = Shader.PropertyToID("_Fleches"),
                        IdSens = Shader.PropertyToID("_TC_FleuveSens"), IdForce = Shader.PropertyToID("_TC_FleuveForce");

    void Start()
    {
        // Prefab de Assets/Features : les liens vers la scène sont trouvés au démarrage
        var reglages = FindAnyObjectByType<ReglagesCaptation>();
        if (animator == null && reglages != null) animator = reglages.animator;
        if (insoles == null && reglages != null) insoles = reglages.semelles;
        if (activite == null) activite = GetComponent<SourceActiviteCorps>();
        if (animator == null || insoles == null || activite == null || materiau == null)
        {
            Debug.LogError($"{name} : FleuveEnergie a un champ vide (Animator, Insoles, Activite ou Materiau).", this);
            enabled = false; return;
        }
        bassin = animator.GetBoneTransform(HumanBodyBones.Hips);
        tronc = animator.GetBoneTransform(HumanBodyBones.UpperChest);
        if (tronc == null) tronc = animator.GetBoneTransform(HumanBodyBones.Chest);
        if (tronc == null) tronc = animator.GetBoneTransform(HumanBodyBones.Spine);
        for (int c = 0; c < 2; c++)
        {
            pied[c]   = animator.GetBoneTransform(c == 0 ? HumanBodyBones.LeftFoot     : HumanBodyBones.RightFoot);
            genou[c]  = animator.GetBoneTransform(c == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            hanche[c] = animator.GetBoneTransform(c == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            epaule[c] = animator.GetBoneTransform(c == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            coude[c]  = animator.GetBoneTransform(c == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            main[c]   = animator.GetBoneTransform(c == 0 ? HumanBodyBones.LeftHand     : HumanBodyBones.RightHand);
        }
        // Position des articulations le long du trajet (0 = pied, 1 = bout de la main)
        // (proportionnelle aux longueurs du corps : les flèches avancent à vitesse à peu près constante)
        float[] uJambe = { 0f, 0.19f, 0.385f, 0.445f }, uTronc = { 0.445f, 0.60f }, uBras = { 0.60f, 0.71f, 0.84f, 0.955f, 1f };
        branches[0] = Creer(uJambe); branches[1] = Creer(uJambe);
        branches[2] = Creer(uTronc);
        branches[3] = Creer(uBras);  branches[4] = Creer(uBras);
        for (int i = NbTubes; i < NbBranches; i++)
        {
            branches[i] = Creer(new[] { 0f, 1f });
            branches[i].foyer = true;
            branches[i].teinte = i < NbTubes + 2 ? couleurPied : couleurMain;
        }
        ConstruireMaillage();
    }

    static Branche Creer(float[] u) => new Branche { u = u, points = new Vector3[u.Length], eclat = new float[u.Length] };

    void ConstruireMaillage()
    {
        int anneaux = 0, quads = 0;
        foreach (var b in branches) { b.debut = anneaux; anneaux += b.Anneaux; quads += (b.Anneaux - 1) * Cotes; }
        int n = anneaux * Cotes;
        sommets = new Vector3[n]; normales = new Vector3[n]; couleurs = new Color[n]; uvs = new Vector2[n];
        var tri = new int[quads * 6];
        int k = 0;
        foreach (var b in branches)
            for (int a = 0; a < b.Anneaux - 1; a++)
                for (int s = 0; s < Cotes; s++)
                {
                    int i0 = (b.debut + a) * Cotes + s, i1 = (b.debut + a) * Cotes + (s + 1) % Cotes;
                    int j0 = i0 + Cotes, j1 = i1 + Cotes;
                    tri[k++] = i0; tri[k++] = i1; tri[k++] = j0;   // face extérieure (sens horaire)
                    tri[k++] = i1; tri[k++] = j1; tri[k++] = j0;
                }
        maillage = new Mesh { name = "FleuveEnergie" };
        maillage.MarkDynamic();
        maillage.vertices = sommets;
        maillage.triangles = tri;

        // Objet à l'origine du monde : les sommets sont donnés directement en coordonnées monde
        objet = new GameObject("FleuveEnergie_Maillage");
        objet.AddComponent<MeshFilter>().sharedMesh = maillage;
        var r = objet.AddComponent<MeshRenderer>();
        r.sharedMaterial = materiau;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    void LateUpdate()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame) afficher = !afficher;
#endif
        bool visible = afficher && activite.Pret;
        if (objet.activeSelf != visible) objet.SetActive(visible);
        if (!visible) return;

        // Avance des flèches : plus rapide quand le bassin et la taille travaillent (s'arrête avec Time.timeScale = 0)
        float moteur = Mathf.Max(activite.Activite(SourceActiviteCorps.Partie.Bassin), activite.Activite(SourceActiviteCorps.Partie.Taille));
        float fleches = materiau.GetFloat(IdFleches);
        phase = Mathf.Repeat(phase + fleches / Mathf.Max(0.1f, Mathf.Lerp(dureeCalme, dureeActive, moteur)) * Time.deltaTime, 1f);
        Shader.SetGlobalFloat(IdPhase, phase);
        ChoisirSens(activite.TempsCourant());
        Shader.SetGlobalFloat(IdSens, sens);
        Shader.SetGlobalFloat(IdForce, force);

        Mesurer();
        Foyers(fleches);
        for (int i = 0; i < NbBranches; i++) Dessiner(branches[i]);
        maillage.vertices = sommets; maillage.normals = normales; maillage.colors = couleurs; maillage.uv = uvs;
        maillage.RecalculateBounds();
    }

    // Sens des flèches à l'instant t. Il ne dépend que du temps d'animation : pause et retour en arrière sont suivis.
    // Les flèches s'effacent à l'approche d'un changement : on ne les voit jamais se retourner d'un coup.
    void ChoisirSens(float t)
    {
        phaseCourante = null;
        float ecart = float.MaxValue;   // durée (s) jusqu'au changement de sens le plus proche
        foreach (var p in phasesInversees)
        {
            if (p == null || p.fin <= p.debut) continue;
            if (t >= p.debut && t < p.fin) phaseCourante = p;
            ecart = Mathf.Min(ecart, Mathf.Min(Mathf.Abs(t - p.debut), Mathf.Abs(t - p.fin)));
        }
        sens = phaseCourante != null ? -1f : 1f;
        force = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(ecart / transition));
    }

    // Positions et éclats (mesurés) des articulations, à l'instant présent
    void Mesurer()
    {
        float aBassin = activite.Activite(SourceActiviteCorps.Partie.Bassin);
        float aTaille = activite.Activite(SourceActiviteCorps.Partie.Taille);
        float eDantian = Mathf.Max(aBassin, aTaille);
        Vector3 dantian = bassin.position, buste = tronc.position;

        for (int c = 0; c < 2; c++)
        {
            // Jambe : elle ne brille que si son pied porte du poids (jambe « pleine »), davantage si elle travaille
            float charge = Mathf.Clamp01(c == 0 ? insoles.LeftNorm : insoles.RightNorm);
            float aGenou = activite.Activite(SourceActiviteCorps.Partie.GenouG + c);
            Branche j = branches[c];
            j.source = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(chargeMin, chargePleine, charge));
            j.points[0] = pied[c].position;   j.eclat[0] = charge;
            j.points[1] = genou[c].position;  j.eclat[1] = charge * Mathf.Lerp(0.4f, 1f, aGenou);
            j.points[2] = hanche[c].position; j.eclat[2] = charge * Mathf.Lerp(0.4f, 1f, aBassin);
            j.points[3] = dantian;            j.eclat[3] = eDantian;

            Branche b = branches[3 + c];
            float aMain = activite.Activite(SourceActiviteCorps.Partie.MainG + c);
            Vector3 avantBras = main[c].position - coude[c].position;
            b.points[0] = buste;              b.eclat[0] = aTaille;
            b.points[1] = epaule[c].position; b.eclat[1] = activite.Activite(SourceActiviteCorps.Partie.EpauleG + c);
            b.points[2] = coude[c].position;  b.eclat[2] = activite.Activite(SourceActiviteCorps.Partie.CoudeG + c);
            b.points[3] = main[c].position;   b.eclat[3] = aMain;
            b.points[4] = main[c].position + avantBras * 0.4f; b.eclat[4] = aMain;   // vers les doigts
        }
        Branche t = branches[2];
        t.points[0] = dantian; t.eclat[0] = eDantian;
        t.points[1] = buste;   t.eclat[1] = aTaille;
    }

    // Foyers : pied chargé et paumes pulsent quand une flèche en part ou y arrive (selon le sens)
    void Foyers(float fleches)
    {
        float pulsePied = force * Mathf.Exp(-3f * phase);
        float pulseMain = force * Mathf.Exp(-3f * Mathf.Repeat(phase - sens * fleches, 1f));
        Vector3 axe = Camera.main != null ? Camera.main.transform.forward : Vector3.forward;
        for (int c = 0; c < 2; c++)
        {
            Foyer(branches[NbTubes + c], pied[c].position, axe, branches[c].source * Mathf.Lerp(0.35f, 1f, pulsePied));
            float aMain = activite.Activite(SourceActiviteCorps.Partie.MainG + c);
            Vector3 paume = main[c].position + (main[c].position - coude[c].position) * 0.4f;
            Foyer(branches[NbTubes + 2 + c], paume, axe, Mathf.Lerp(0.35f, 1f, aMain) * Mathf.Lerp(0.3f, 1f, pulseMain));
        }
    }

    // Une boule de rayon « force × rayonFoyer » (un tube très court dont le profil est un cercle)
    void Foyer(Branche b, Vector3 centre, Vector3 axe, float force)
    {
        b.rayon = force > 0.01f ? rayonFoyer * Mathf.Lerp(0.4f, 1f, force) : 0f;
        Vector3 demi = axe * Mathf.Max(b.rayon, 1e-3f);
        b.points[0] = centre - demi; b.points[1] = centre + demi;
        b.eclat[0] = b.eclat[1] = force;
    }

    // Couleur du trajet : pied → taille → main
    Color Teinte(float u)
    {
        return u < 0.5f ? Color.Lerp(couleurPied, couleurTaille, u / 0.5f) : Color.Lerp(couleurTaille, couleurMain, (u - 0.5f) / 0.5f);
    }

    void Dessiner(Branche b)
    {
        int m = b.points.Length - 1;
        Vector3 cote = Vector3.zero;
        for (int a = 0; a < b.Anneaux; a++)
        {
            float x = a / (float)ParPortion;
            int i = Mathf.Min((int)x, m - 1);
            float f = x - i;
            Vector3 p = Courbe(b.points, i, f);
            Vector3 axe = (f < 0.99f ? Courbe(b.points, i, f + 0.01f) - p : p - Courbe(b.points, i, f - 0.01f)).normalized;
            if (axe == Vector3.zero) axe = Vector3.up;

            // Repère transporté d'un anneau à l'autre : évite que le tube se torde
            if (a == 0) cote = Vector3.Cross(axe, Mathf.Abs(axe.y) < 0.9f ? Vector3.up : Vector3.right);
            cote = Vector3.ProjectOnPlane(cote, axe).normalized;
            if (cote == Vector3.zero) cote = Vector3.Cross(axe, Mathf.Abs(axe.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 autre = Vector3.Cross(axe, cote);

            float e = Mathf.Lerp(b.eclat[i], b.eclat[i + 1], f);
            float rayon = Mathf.Lerp(rayonMin, rayonMax, e);
            float u = Mathf.Lerp(b.u[i], b.u[i + 1], f);
            Color col = b.foyer ? b.teinte : Teinte(u);
            col.a = b.foyer ? e : Mathf.Lerp(eclatMin, 1f, e);
            Vector2 uv = new Vector2(u, b.source);
            float penche = 0f;   // composante de la normale le long de l'axe (foyers : boule)
            if (b.foyer)
            {
                penche = 2f * f - 1f;
                rayon = b.rayon * Mathf.Sqrt(Mathf.Max(0f, 1f - penche * penche));
                uv = new Vector2(-1f, 1f);
            }
            float autour = Mathf.Sqrt(Mathf.Max(0f, 1f - penche * penche));
            for (int s = 0; s < Cotes; s++)
            {
                float angle = s * 2f * Mathf.PI / Cotes;
                Vector3 nor = Mathf.Cos(angle) * cote + Mathf.Sin(angle) * autre;
                int k = (b.debut + a) * Cotes + s;
                sommets[k] = p + nor * rayon; normales[k] = nor * autour + axe * penche; couleurs[k] = col; uvs[k] = uv;
            }
        }
    }

    // Courbe lisse passant par les articulations (Catmull-Rom)
    static Vector3 Courbe(Vector3[] p, int i, float t)
    {
        Vector3 p1 = p[i], p2 = p[i + 1];
        Vector3 p0 = i > 0 ? p[i - 1] : 2f * p1 - p2;
        Vector3 p3 = i + 2 < p.Length ? p[i + 2] : 2f * p2 - p1;
        return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * (t * t)
                       + (3f * p1 - p0 - 3f * p2 + p3) * (t * t * t));
    }

    void OnGUI()
    {
        if (!afficher || !afficherLegende) return;
        GUI.Box(new Rect(10, 10, 600, 112), GUIContent.none);
        GUI.Label(new Rect(18, 12, 590, 110),
            "Fleuve d'énergie  (G : afficher / masquer)\n" +
            $"Temps : {activite.TempsCourant():F1} s\n" +
            (phaseCourante != null
                ? $"SENS : MAINS (cyan) > taille (vert) > PIEDS (ambre)   absorber : {phaseCourante.nom}\n"
                : "SENS : PIED CHARGÉ (ambre) > taille (vert) > MAINS (cyan)\n") +
            "Mesuré : éclat et épaisseur = poids sur le pied, vitesse du corps\n" +
            "Interprété : le tracé, les flèches, leur sens (et ses inversions) et leur vitesse\n" +
            "Ce n'est pas une mesure physique de l'énergie.");
    }

    // Feature décochée sous « Features » : le maillage (objet à part, à l'origine du monde) disparaît aussi.
    // LateUpdate le réaffiche quand la feature est recochée.
    void OnDisable()
    {
        if (objet != null) objet.SetActive(false);
    }

    void OnDestroy()
    {
        if (objet != null) Destroy(objet);
        if (maillage != null) Destroy(maillage);
    }
}
