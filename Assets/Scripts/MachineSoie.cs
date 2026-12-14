using System.Collections.Generic;
using UnityEngine;

// MACHINE À ENROULER LA SOIE : « Enrouler la soie » (Chan Si Gong).
//
// Une petite roue à dévider, comme celles qu'on utilisait pour enrouler le fil de soie, se tient à côté du personnage.
// Les deux mains lui envoient chacune un fil (ambre pour la gauche, bleu pour la droite) et la roue tourne d'autant que
// les doigts ont parcouru de chemin : plus les mains bougent, plus la roue enroule ; une bande de soie s'épaissit sur sa
// jante au fil du mouvement.
//   MESURÉ     : le chemin parcouru par le bout des doigts de chaque main (capture de mouvement).
//   INTERPRÉTÉ : l'image de la machine, qui rend visible le « fil » que les mains enroulent.
// La machine est petite, semi-transparente et respire doucement (variation lente de l'opacité), pour que le mouvement
// reste visible derrière. Tout est calculé à partir de l'instant dans le mouvement : pause, ralenti et bouclage
// fonctionnent ; la roue repart de zéro au début de chaque tour.
//
// Feature : se désactive avec la case de « Features > Machine_Soie ».
[DefaultExecutionOrder(165)]
public class MachineSoie : MonoBehaviour
{
    [Header("Emplacement (repère du personnage : x = sa droite, z = devant)")]
    public Vector3 decalage = new Vector3(1.25f, 0f, -0.1f);
    [Tooltip("Rayon de la roue (m)")]
    [Range(0.12f, 0.6f)] public float rayon = 0.3f;
    [Tooltip("Hauteur (m) de l'axe de la roue")]
    public float hauteurAxe = 0.7f;
    [Tooltip("+1 ou -1 : sens de rotation de la roue")]
    public float sens = -1f;

    [Header("Apparence")]
    [Range(0.1f, 1f)] public float opacite = 0.55f;
    [Tooltip("La machine respire : l'opacité varie lentement autour de la valeur ci-dessus")]
    public bool clignote = true;
    [Range(0f, 0.6f)] public float amplitude = 0.25f;
    public float periode = 3f;
    public Color couleurBois = new Color(0.42f, 0.25f, 0.1f);
    public Color couleurSoie = new Color(1f, 0.93f, 0.7f);
    public Color couleurFilGauche = new Color(0.95f, 0.5f, 0.05f);
    public Color couleurFilDroit = new Color(0.1f, 0.5f, 1f);
    [Range(0.002f, 0.03f)] public float largeurFil = 0.014f;

    [Header("Soie enroulée")]
    [Tooltip("Longueur (m) de fil parcourue par les doigts à partir de laquelle la bande de soie est presque pleine")]
    public float longueurPleine = 14f;
    [Range(0.005f, 0.08f)] public float epaisseurMax = 0.035f;

    [Header("Départ")]
    [Tooltip("Temps (s) ignoré après la réception du saut de synchronisation")]
    public float apresSaut = 1f;

    Animator animator;
    InsolePlayback semelles;
    Transform boutG, boutD;
    Transform machine, roue;
    LineRenderer filG, filD;
    Material matBois, matSoie, matFilG, matFilD;
    MeshFilter bandeSoie;
    float[] longueurG, longueurD;
    float pas = 1f / 60f;
    bool analyse;
    float epaisseurAffichee = -1f;
    const int Segments = 48;
    const float AngleContact = 160f * Mathf.Deg2Rad;   // où les fils touchent la jante (côté des mains)

    void Start()
    {
        var reglages = FindAnyObjectByType<ReglagesCaptation>();
        animator = reglages != null ? reglages.animator : null;
        semelles = reglages != null ? reglages.semelles : null;
        if (animator == null) { Debug.LogError($"{name} : personnage introuvable (REGLAGES_CAPTATION).", this); enabled = false; return; }
        boutG = Pointe(true);
        boutD = Pointe(false);
        if (boutG == null || boutD == null)
        { Debug.LogError($"{name} : os des mains introuvables (Avatar Humanoid requis).", this); enabled = false; return; }
        Construire();
    }

    Transform Pointe(bool g)
    {
        var doigt = animator.GetBoneTransform(g ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal);
        return doigt != null ? doigt : animator.GetBoneTransform(g ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
    }

    void OnEnable() { if (machine != null) machine.gameObject.SetActive(true); }
    void OnDisable() { if (machine != null) machine.gameObject.SetActive(false); }

    void OnDestroy()
    {
        foreach (var m in new[] { matBois, matSoie, matFilG, matFilD }) if (m != null) Destroy(m);
    }

    // ---------------------------------------------------------------- analyse : chemin parcouru par les doigts

    void Analyser()
    {
        var e = AnalyseMouvement.Echantillonner(animator, semelles, apresSaut);
        if (e == null) { Debug.LogWarning($"{name} : mouvement non analysable.", this); return; }
        pas = e.pas;
        longueurG = Cumul(e.boutG, e.debutUtile, e.pas);
        longueurD = Cumul(e.boutD, e.debutUtile, e.pas);
        Debug.Log($"{name} : chemin des doigts sur la prise : gauche {longueurG[longueurG.Length - 1]:F1} m, droite {longueurD[longueurD.Length - 1]:F1} m.", this);
    }

    // Longueur cumulée du trajet, mesurée tous les 0,05 s (les 60 images par seconde de la capture ajoutent du bruit)
    static float[] Cumul(Vector3[] p, float debut, float pas)
    {
        var c = new float[p.Length];
        int saut = Mathf.Max(1, Mathf.RoundToInt(0.05f / pas));
        int i0 = Mathf.CeilToInt(debut / pas);
        float total = 0f;
        for (int i = 0; i < p.Length; i++)
        {
            if (i > i0 && i % saut == 0 && i - saut >= i0) total += Vector3.Distance(p[i], p[i - saut]);
            c[i] = total;
        }
        return c;
    }

    // ---------------------------------------------------------------- modèle de la machine

    void Construire()
    {
        matBois = Materiau("Machine_bois", couleurBois);
        matSoie = Materiau("Machine_soie", couleurSoie);
        matFilG = Materiau("Machine_fil_gauche", couleurFilGauche);
        matFilD = Materiau("Machine_fil_droit", couleurFilDroit);

        machine = new GameObject("Machine").transform;
        machine.SetParent(transform, false);

        // Bâti : une base, un montant et l'axe
        Pave("Base", machine, new Vector3(0f, 0.015f, 0f), new Vector3(0.5f, 0.03f, 0.2f), matBois);
        Pave("Montant", machine, new Vector3(0f, hauteurAxe * 0.5f, -0.05f), new Vector3(0.04f, hauteurAxe, 0.04f), matBois);
        Pave("Montant_avant", machine, new Vector3(0f, hauteurAxe * 0.5f, 0.05f), new Vector3(0.04f, hauteurAxe, 0.04f), matBois);
        var axe = Primitive("Axe", PrimitiveType.Cylinder, machine, new Vector3(0f, hauteurAxe, 0f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.03f, 0.07f, 0.03f), matBois);

        // Roue : jante, rayons, moyeu, manivelle, bande de soie
        roue = new GameObject("Roue").transform;
        roue.SetParent(machine, false);
        roue.localPosition = new Vector3(0f, hauteurAxe, 0f);
        var jante = new GameObject("Jante");
        jante.transform.SetParent(roue, false);
        jante.AddComponent<MeshFilter>().sharedMesh = Anneau(rayon, 0.012f, Segments, 8);
        jante.AddComponent<MeshRenderer>().sharedMaterial = matBois;
        for (int k = 0; k < 6; k++)
        {
            float a = k * 60f;
            var rayonRoue = Pave("Rayon_" + k, roue, Vector3.zero, new Vector3(rayon, 0.012f, 0.012f), matBois);
            rayonRoue.localRotation = Quaternion.Euler(0f, 0f, a);
            rayonRoue.localPosition = Quaternion.Euler(0f, 0f, a) * new Vector3(rayon * 0.5f, 0f, 0f);
        }
        Primitive("Moyeu", PrimitiveType.Cylinder, roue, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(0.05f, 0.03f, 0.05f), matBois);
        Primitive("Manivelle", PrimitiveType.Sphere, roue, new Vector3(rayon * 0.75f, 0f, 0.05f), Quaternion.identity, Vector3.one * 0.035f, matBois);

        var bande = new GameObject("Soie_enroulee");
        bande.transform.SetParent(roue, false);
        bandeSoie = bande.AddComponent<MeshFilter>();
        bandeSoie.sharedMesh = new Mesh { name = "Bande_soie" };
        bande.AddComponent<MeshRenderer>().sharedMaterial = matSoie;
        MajBande(0.004f);

        filG = Fil("Fil_Gauche", matFilG);
        filD = Fil("Fil_Droit", matFilD);
        machine.gameObject.SetActive(true);
    }

    Material Materiau(string nom, Color c)
    {
        var m = new Material(Shader.Find("Sprites/Default")) { name = nom };
        m.color = new Color(c.r, c.g, c.b, opacite);
        return m;
    }

    Transform Pave(string nom, Transform parent, Vector3 pos, Vector3 echelle, Material mat)
        => Primitive(nom, PrimitiveType.Cube, parent, pos, Quaternion.identity, echelle, mat);

    Transform Primitive(string nom, PrimitiveType type, Transform parent, Vector3 pos, Quaternion rot, Vector3 echelle, Material mat)
    {
        var g = GameObject.CreatePrimitive(type);
        g.name = nom;
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = rot;
        g.transform.localScale = echelle;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        g.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return g.transform;
    }

    LineRenderer Fil(string nom, Material mat)
    {
        var g = new GameObject(nom);
        g.transform.SetParent(machine, false);
        var l = g.AddComponent<LineRenderer>();
        l.useWorldSpace = true;
        l.positionCount = 2;
        l.sharedMaterial = mat;
        l.widthMultiplier = largeurFil;
        l.numCapVertices = 3;
        l.alignment = LineAlignment.View;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        l.receiveShadows = false;
        return l;
    }

    // Anneau (jante) : tore de rayon « R » et de section « r »
    static Mesh Anneau(float R, float r, int segments, int cotes)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int i = 0; i < segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            Vector3 centre = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * R;
            for (int j = 0; j < cotes; j++)
            {
                float b = j * Mathf.PI * 2f / cotes;
                Vector3 normale = new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(b));
                v.Add(centre + normale * r);
            }
        }
        for (int i = 0; i < segments; i++)
            for (int j = 0; j < cotes; j++)
            {
                int a = i * cotes + j, b = i * cotes + (j + 1) % cotes;
                int c = ((i + 1) % segments) * cotes + j, d = ((i + 1) % segments) * cotes + (j + 1) % cotes;
                t.AddRange(new[] { a, c, b, b, c, d });
            }
        var m = new Mesh { name = "Jante" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateBounds();
        return m;
    }

    // Bande de soie sur la jante : de la jante (rayon « rayon ») jusqu'à « rayon + epaisseur », sur toute la largeur
    void MajBande(float epaisseur)
    {
        epaisseurAffichee = epaisseur;
        float ri = rayon - 0.006f, re = rayon + epaisseur, w = 0.035f;
        var m = bandeSoie.sharedMesh;
        var v = new Vector3[Segments * 4];
        for (int i = 0; i < Segments; i++)
        {
            float a = i * Mathf.PI * 2f / Segments;
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            v[i] = new Vector3(d.x * re, d.y * re, w);                 // extérieur, avant
            v[Segments + i] = new Vector3(d.x * re, d.y * re, -w);     // extérieur, arrière
            v[2 * Segments + i] = new Vector3(d.x * ri, d.y * ri, w);  // intérieur, avant
            v[3 * Segments + i] = new Vector3(d.x * ri, d.y * ri, -w); // intérieur, arrière
        }
        var t = new List<int>();
        for (int i = 0; i < Segments; i++)
        {
            int n = (i + 1) % Segments;
            AjouterQuad(t, i, n, Segments + i, Segments + n);                          // dessus (extérieur)
            AjouterQuad(t, 2 * Segments + i, 2 * Segments + n, 3 * Segments + i, 3 * Segments + n);   // dessous (intérieur)
            AjouterQuad(t, i, n, 2 * Segments + i, 2 * Segments + n);                  // côté avant
            AjouterQuad(t, Segments + i, Segments + n, 3 * Segments + i, 3 * Segments + n);           // côté arrière
        }
        m.Clear();
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateBounds();
    }

    static void AjouterQuad(List<int> t, int a, int b, int c, int d) => t.AddRange(new[] { a, b, c, b, d, c });

    // ---------------------------------------------------------------- à chaque image

    void LateUpdate()
    {
        if (!AnalyseMouvement.TempsCourant(animator, out float t)) return;
        if (!analyse) { Analyser(); analyse = true; }
        if (longueurG == null) return;

        Transform racine = animator.transform;
        machine.position = racine.TransformPoint(decalage);
        machine.rotation = racine.rotation;

        // Roue : elle tourne d'autant que les doigts ont parcouru de chemin (moyenne des deux mains)
        int i = Mathf.Clamp(Mathf.RoundToInt(t / pas), 0, longueurG.Length - 1);
        float longueur = 0.5f * (longueurG[i] + longueurD[i]);
        float angle = sens * longueur / Mathf.Max(0.05f, rayon) * Mathf.Rad2Deg;
        roue.localRotation = Quaternion.Euler(0f, 0f, angle);

        // Soie enroulée : la bande s'épaissit avec la longueur
        float epaisseur = Mathf.Lerp(0.004f, epaisseurMax, 1f - Mathf.Exp(-longueur / Mathf.Max(1f, longueurPleine)));
        if (Mathf.Abs(epaisseur - epaisseurAffichee) > 0.0005f) MajBande(epaisseur);

        // Fils : du bout des doigts au point où ils touchent la jante
        Vector3 contact = roue.position + machine.rotation * (new Vector3(Mathf.Cos(AngleContact), Mathf.Sin(AngleContact), 0f) * (rayon + epaisseur));
        Vector3 decalageFils = machine.rotation * new Vector3(0f, 0f, 0.02f);
        bool actif = t >= 0f && longueur > 0.02f;
        filG.enabled = filD.enabled = actif;
        if (actif)
        {
            filG.SetPosition(0, boutG.position); filG.SetPosition(1, contact - decalageFils);
            filD.SetPosition(0, boutD.position); filD.SetPosition(1, contact + decalageFils);
        }

        // La machine respire : l'opacité varie lentement
        float respiration = clignote ? 1f + amplitude * Mathf.Sin(Time.time * 2f * Mathf.PI / Mathf.Max(0.5f, periode)) : 1f;
        float a = Mathf.Clamp01(opacite * respiration);
        Teinte(matBois, couleurBois, a); Teinte(matSoie, couleurSoie, Mathf.Clamp01(a * 1.4f));
        Teinte(matFilG, couleurFilGauche, Mathf.Clamp01(a * 1.7f)); Teinte(matFilD, couleurFilDroit, Mathf.Clamp01(a * 1.7f));
    }

    static void Teinte(Material m, Color c, float alpha) => m.color = new Color(c.r, c.g, c.b, alpha);
}
