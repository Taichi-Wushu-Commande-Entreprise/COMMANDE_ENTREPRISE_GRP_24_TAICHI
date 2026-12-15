using System.Collections.Generic;
using UnityEngine;

// OISEAU SUR LA MAIN : « Saisir la queue de l'oiseau » (Lan Que Wei).
//
// Un petit oiseau se pose sur la main qui avance, reste posé pendant le geste, et s'envole au moment où la force est
// relâchée (la poussée de la main vers l'avant). Il revient se poser avant la poussée suivante.
//   MESURÉ     : l'instant du relâchement (pic de vitesse de la main vers l'avant) et la main qui pousse (capture).
//   INTERPRÉTÉ : l'oiseau lui-même, qui illustre le « moineau » du nom du mouvement ; son envol dit « la force est partie ».
// L'oiseau est un modèle fabriqué par ce script (corps, tête, bec, queue, deux ailes qui battent), sans fichier externe.
// Tout est calculé à partir de l'instant dans le mouvement : pause, ralenti et bouclage fonctionnent.
//
// Feature : se désactive avec la case de « Features > Oiseau_Main ».
[DefaultExecutionOrder(150)]   // après l'animation et le placement du personnage
public class OiseauMain : MonoBehaviour
{
    public enum Choix { Auto, Gauche, Droite }

    [Header("Repérer le relâchement (relancer le Play après un changement)")]
    public Choix main = Choix.Auto;
    [Tooltip("Main sur laquelle l'oiseau se pose. Auto : la main qui pousse. Gauche/Droite : imposée, sans changer l'instant de l'envol")]
    public Choix mainPosee = Choix.Auto;
    [Range(0.2f, 0.95f)] public float seuilGeste = 0.5f;
    public float vitesseMinimale = 0.6f;
    [Tooltip("Temps minimal (s) entre deux relâchements")]
    public float ecartGestes = 2f;
    public float apresSaut = 1f;

    [Header("Réglage à la main (remplace la détection)")]
    public bool relachementsManuels;
    [Tooltip("Instants de relâchement (s, temps du mouvement)")]
    public List<float> relachements = new List<float>();

    [Header("Vol")]
    [Tooltip("Durée (s) pendant laquelle l'oiseau est posé avant le relâchement, arrivée comprise. Très grand : posé dès le début utile de la prise (après les gestes de synchronisation)")]
    public float dureePose = 60f;
    [Tooltip("Durée (s) de l'arrivée sur la main")]
    public float dureeArrivee = 0.8f;
    public float dureeVol = 3f;
    [Tooltip("Vitesse (m/s) de l'envol")]
    public float vitesseVol = 0.9f;
    [Tooltip("Gain d'altitude pendant l'envol")]
    public float montee = 0.3f;

    [Header("Oiseau")]
    [Tooltip("Taille de l'oiseau (m, longueur du corps) : réglable dans l'Inspector, aussi pendant le Play")]
    [Range(0.05f, 1f)] public float taille = 0.15f;
    [Tooltip("Hauteur (m) du ventre de l'oiseau au-dessus de la main")]
    public float hauteurSurMain = 0.07f;
    public Color couleurCorps = new Color(0.93f, 0.9f, 0.82f);
    public Color couleurAiles = new Color(0.8f, 0.82f, 0.88f);

    struct Cycle { public float pose, relache; public bool gauche; public Vector3 posLocale, dirLocale; }

    Animator animator;
    InsolePlayback semelles;
    Transform osMainG, osMainD, osCuisseG, osCuisseD;
    readonly List<Cycle> cycles = new List<Cycle>();
    bool analyse;

    GameObject oiseau;
    Transform ailes_G, ailes_D;
    Material matCorps, matAiles;
    Vector3 lisse;
    float tPrecedent = -1f;

    void Start()
    {
        var reglages = FindAnyObjectByType<ReglagesCaptation>();
        animator = reglages != null ? reglages.animator : null;
        semelles = reglages != null ? reglages.semelles : null;
        if (animator == null) { Debug.LogError($"{name} : personnage introuvable (REGLAGES_CAPTATION).", this); enabled = false; return; }
        osMainG = animator.GetBoneTransform(HumanBodyBones.LeftHand); osMainD = animator.GetBoneTransform(HumanBodyBones.RightHand);
        osCuisseG = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg); osCuisseD = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        if (osMainG == null || osMainD == null || osCuisseG == null || osCuisseD == null)
        { Debug.LogError($"{name} : os introuvables (Avatar Humanoid requis).", this); enabled = false; return; }
        Construire();
    }

    void OnEnable() { tPrecedent = -1f; if (oiseau != null) oiseau.SetActive(false); }
    void OnDisable() { if (oiseau != null) oiseau.SetActive(false); }

    void OnDestroy()
    {
        if (matCorps != null) Destroy(matCorps);
        if (matAiles != null) Destroy(matAiles);
    }

    void LateUpdate()
    {
        if (!AnalyseMouvement.TempsCourant(animator, out float t)) return;
        if (!analyse) { Analyser(); analyse = true; }

        bool saut = tPrecedent < 0f || Mathf.Abs(t - tPrecedent) > 0.5f;   // bouclage, pause reprise, retour en arrière
        tPrecedent = t;

        int k = cycles.FindIndex(c => t >= c.pose && t <= c.relache + dureeVol);
        if (k < 0) { oiseau.SetActive(false); return; }
        var cycle = cycles[k];
        Transform racine = animator.transform;
        Vector3 devant = Devant();

        Vector3 position; Vector3 cap; float echelle = 1f; float battement;
        if (t <= cycle.relache)
        {
            // Posé sur la main (il arrive d'un peu en arrière et au-dessus au début)
            Transform os = cycle.gauche ? osMainG : osMainD;
            Vector3 voulu = os.position + Vector3.up * hauteurSurMain;
            float u = Mathf.Clamp01((t - cycle.pose) / Mathf.Max(0.01f, dureeArrivee));
            float arrivee = 1f - Mathf.SmoothStep(0f, 1f, u);
            voulu += (-devant * 0.45f + Vector3.up * 0.4f) * arrivee;
            if (saut) lisse = voulu;
            lisse = Vector3.Lerp(lisse, voulu, 1f - Mathf.Exp(-14f * ControlesLecture.DeltaLissage));
            position = lisse;
            cap = devant;
            battement = u < 1f ? 1f : 0.08f;        // il bat des ailes en arrivant, puis reste presque immobile
        }
        else
        {
            // Envol : il part dans le sens de la poussée, en prenant de l'altitude, puis disparaît au loin
            float tau = t - cycle.relache;
            Vector3 depart = racine.TransformPoint(cycle.posLocale) + Vector3.up * hauteurSurMain;
            Vector3 dir = racine.TransformDirection(cycle.dirLocale);
            Vector3 cote = Vector3.Cross(Vector3.up, dir).normalized;
            position = depart + dir * (vitesseVol * tau) + Vector3.up * (montee * tau * tau * 0.4f)
                       + cote * (0.15f * Mathf.Sin(tau * 2.2f) * tau);
            Vector3 vitesse = dir * vitesseVol + Vector3.up * (montee * tau * 0.8f) + cote * (0.33f * Mathf.Cos(tau * 2.2f));
            cap = vitesse.sqrMagnitude > 1e-6f ? vitesse.normalized : devant;
            echelle = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(dureeVol - 0.9f, dureeVol, tau));
            battement = 1f;
            lisse = position;
        }

        oiseau.SetActive(echelle > 0.01f);
        oiseau.transform.SetPositionAndRotation(position, Quaternion.LookRotation(cap, Vector3.up));
        oiseau.transform.localScale = Vector3.one * (taille * echelle);

        float angle = battement * 55f * Mathf.Sin(Time.time * (battement > 0.5f ? 6.5f : 2.5f) * 2f * Mathf.PI) + 8f * battement;
        ailes_D.localRotation = Quaternion.Euler(0f, 0f, angle);
        ailes_G.localRotation = Quaternion.Euler(0f, 0f, -angle);
    }

    // Direction « devant » du personnage à cet instant (horizontale)
    Vector3 Devant()
    {
        Vector3 lateral = osCuisseD.position - osCuisseG.position;
        lateral.y = 0f;
        Vector3 d = Vector3.Cross(lateral, Vector3.up);
        return d.sqrMagnitude > 1e-8f ? d.normalized : animator.transform.forward;
    }

    // ---------------------------------------------------------------- analyse de la prise

    void Analyser()
    {
        cycles.Clear();
        var e = AnalyseMouvement.Echantillonner(animator, semelles, apresSaut);
        if (e == null) { Debug.LogWarning($"{name} : mouvement non analysable.", this); return; }
        Transform racine = animator.transform;

        var instants = new List<int>();
        if (relachementsManuels) foreach (float s in relachements) instants.Add(e.Indice(s));
        else
        {
            var v = new float[e.n];
            for (int i = 0; i < e.n; i++)
                v[i] = main == Choix.Gauche ? e.vitesseAvantG[i] : main == Choix.Droite ? e.vitesseAvantD[i] : Mathf.Max(e.vitesseAvantG[i], e.vitesseAvantD[i]);
            instants = AnalyseMouvement.TrouverPics(v, e.pas, e.debutUtile, seuilGeste, vitesseMinimale, ecartGestes);
            // Pour régler les seuils : tous les pics de poussée vers l'avant de la prise
            var tous = AnalyseMouvement.TrouverPics(v, e.pas, e.debutUtile, 0.05f, 0.25f, 0.8f);
            var texte = new System.Text.StringBuilder();
            foreach (int i in tous) texte.Append($"{i * e.pas:F1}s={v[i]:F1}m/s  ");
            Debug.Log($"{name} : durée du mouvement {e.duree:F1} s, début utile {e.debutUtile:F1} s ; pics de poussée : {texte}", this);
        }

        float finPrecedent = e.debutUtile;
        foreach (int i in instants)
        {
            bool pousseGauche = main == Choix.Gauche || (main == Choix.Auto && e.vitesseAvantG[i] > e.vitesseAvantD[i]);
            bool gauche = mainPosee == Choix.Auto ? pousseGauche : mainPosee == Choix.Gauche;
            Vector3[] pos = gauche ? e.mainG : e.mainD;
            // Il part vers l'avant, sur le côté de la main qui pousse et vers le haut : il reste ainsi dans l'image
            Vector3 droite = Vector3.Cross(Vector3.up, e.avant[i]);
            Vector3 dir = e.avant[i] * 0.3f + (gauche ? -droite : droite) * 0.5f + Vector3.up * 0.35f;
            float relache = i * e.pas;
            cycles.Add(new Cycle
            {
                relache = relache,
                pose = Mathf.Max(finPrecedent, relache - dureePose),
                gauche = gauche,
                posLocale = racine.InverseTransformPoint(pos[i]),
                dirLocale = racine.InverseTransformDirection(dir.normalized),
            });
            finPrecedent = relache + dureeVol + 0.3f;
            Debug.Log($"{name} : oiseau posé sur la main {(gauche ? "gauche" : "droite")}, envol à {relache:F2} s.", this);
        }
        if (cycles.Count == 0) Debug.LogWarning($"{name} : aucun relâchement trouvé (baisser « Seuil Geste »).", this);
    }

    // ---------------------------------------------------------------- modèle de l'oiseau

    void Construire()
    {
        matCorps = Materiau(couleurCorps, "Oiseau_corps");
        matAiles = Materiau(couleurAiles, "Oiseau_ailes");

        oiseau = new GameObject("Oiseau");
        oiseau.transform.SetParent(transform, false);
        // Repère : +z vers l'avant, +y vers le haut, longueur du corps = 1 (mise à l'échelle par « taille »)
        Boule("Corps", new Vector3(0f, 0f, 0f), new Vector3(0.42f, 0.4f, 0.7f), matCorps);
        Boule("Tete", new Vector3(0f, 0.24f, 0.36f), new Vector3(0.26f, 0.26f, 0.27f), matCorps);
        var matOeil = Materiau(new Color(0.05f, 0.04f, 0.04f), "Oiseau_oeil");
        Boule("Oeil_G", new Vector3(-0.09f, 0.28f, 0.45f), new Vector3(0.05f, 0.05f, 0.05f), matOeil);
        Boule("Oeil_D", new Vector3(0.09f, 0.28f, 0.45f), new Vector3(0.05f, 0.05f, 0.05f), matOeil);
        Maillage("Bec", Bec(), new Vector3(0f, 0.22f, 0.47f), Quaternion.identity, Vector3.one, Materiau(new Color(0.9f, 0.6f, 0.2f), "Oiseau_bec"));
        Boule("Queue", new Vector3(0f, 0.04f, -0.5f), new Vector3(0.3f, 0.05f, 0.5f), matAiles, Quaternion.Euler(-12f, 0f, 0f));

        var aile = Aile(0.62f, 0.5f, 0.16f);
        ailes_D = Charniere("Aile_D", new Vector3(0.12f, 0.1f, 0.05f), 1f, aile);
        ailes_G = Charniere("Aile_G", new Vector3(-0.12f, 0.1f, 0.05f), -1f, aile);
        oiseau.SetActive(false);
    }

    Material Materiau(Color couleur, string nom)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        var m = new Material(shader) { name = nom };
        m.color = couleur;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);
        return m;
    }

    GameObject Boule(string nom, Vector3 pos, Vector3 echelle, Material mat, Quaternion? rot = null)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        g.name = nom;
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(oiseau.transform, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = rot ?? Quaternion.identity;
        g.transform.localScale = echelle;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        return g;
    }

    GameObject Maillage(string nom, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 echelle, Material mat)
    {
        var g = new GameObject(nom);
        g.transform.SetParent(oiseau.transform, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = rot;
        g.transform.localScale = echelle;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return g;
    }

    Transform Charniere(string nom, Vector3 pos, float cote, Mesh aile)
    {
        var c = new GameObject(nom);
        c.transform.SetParent(oiseau.transform, false);
        c.transform.localPosition = pos;
        c.transform.localScale = new Vector3(cote, 1f, 1f);   // l'aile gauche est le miroir de la droite
        var f = new GameObject("Plume");
        f.transform.SetParent(c.transform, false);
        f.AddComponent<MeshFilter>().sharedMesh = aile;
        f.AddComponent<MeshRenderer>().sharedMaterial = matAiles;
        return c.transform;
    }

    // Aile : bande de quatre tronçons qui s'amincit vers le bout, visible des deux côtés
    static Mesh Aile(float envergure, float cordeBase, float cordeBout)
    {
        const int troncons = 4;
        var v = new List<Vector3>();
        for (int k = 0; k <= troncons; k++)
        {
            float u = k / (float)troncons;
            float x = envergure * u;
            float corde = Mathf.Lerp(cordeBase, cordeBout, Mathf.Pow(u, 1.3f));
            float y = -0.08f * envergure * u * u + 0.04f * Mathf.Sin(Mathf.PI * u);   // léger arrondi
            float recul = -0.18f * u * envergure;                                      // le bout part vers l'arrière
            v.Add(new Vector3(x, y, corde * 0.35f + recul));
            v.Add(new Vector3(x, y, -corde * 0.65f + recul));
        }
        // Dessus et dessous : sommets séparés (sinon les normales s'annulent et l'aile est noire)
        int nv = v.Count;
        var dessus = new List<Vector3>(v);
        var tout = new List<Vector3>(v);
        tout.AddRange(dessus);
        var tri = new List<int>();
        for (int k = 0; k < troncons; k++)
        {
            int a = 2 * k, b = a + 1, c = a + 2, d = a + 3;
            tri.AddRange(new[] { a, c, b, b, c, d });                              // dessus
            tri.AddRange(new[] { nv + a, nv + b, nv + c, nv + b, nv + d, nv + c });   // dessous
        }
        var m = new Mesh { name = "Aile" };
        m.SetVertices(tout);
        m.SetTriangles(tri, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // Bec : petite pyramide qui pointe vers l'avant
    static Mesh Bec()
    {
        var v = new[] { new Vector3(0f, 0f, 0.14f), new Vector3(-0.045f, -0.03f, 0f), new Vector3(0.045f, -0.03f, 0f), new Vector3(0.045f, 0.03f, 0f), new Vector3(-0.045f, 0.03f, 0f) };
        var t = new[] { 0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4, 1, 2, 3, 1, 3, 4 };
        var m = new Mesh { name = "Bec", vertices = v, triangles = t };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
