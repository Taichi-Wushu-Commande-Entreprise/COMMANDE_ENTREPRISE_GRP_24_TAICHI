using System.Collections.Generic;
using UnityEngine;

// Spirale lumineuse, comme le « fil de soie » du Tai Chi :
//  1. elle s'enroule autour de la jambe en partant du pied, quand la personne prend appui (charge du pied qui monte) ;
//  2. elle glisse ensuite dans le dos, du bassin à l'épaule, sans s'enrouler et sans traverser le corps ;
//  3. elle s'enroule à nouveau autour du bras (moins de tours) et atteint la main au moment d'un geste brusque ;
//  4. elle s'efface ensuite en partant du pied, de la même manière qu'elle est montée : l'énergie sort par la main.
// Toute la prise est analysée au début du Play (le saut de synchronisation est ignoré) ; les instants trouvés sont
// écrits dans la Console.
// Ajout du dossier Assets/Features : à désactiver avec la case de « Features > Spirale_PiedMain ».
[RequireComponent(typeof(LineRenderer))]
public class SpiralePiedMain : MonoBehaviour
{
    public enum Choix { Auto, Gauche, Droite }

    [Header("Trajet (Auto = trouvé dans les données)")]
    public Choix piedAppui = Choix.Auto;
    [Tooltip("Auto : main du côté opposé au pied d'appui (pied droit → main gauche)")]
    public Choix mainFrappe = Choix.Auto;

    [Header("Détection (relancer le Play après un changement)")]
    [Tooltip("Un geste est « brusque » si la main atteint cette part de sa plus grande vitesse de la prise")]
    [Range(0.2f, 0.95f)] public float seuilGeste = 0.45f;
    [Tooltip("En dessous de cette vitesse (m/s, par rapport au bassin) un geste n'est jamais considéré brusque")]
    public float vitesseMinimale = 0.8f;
    [Tooltip("Temps minimal (s) entre deux gestes brusques (ex. le côté droit puis le côté gauche)")]
    public float ecartGestes = 1.5f;
    [Tooltip("Jusqu'à combien de secondes avant le geste on cherche la prise d'appui")]
    public float rechercheAppui = 4f;
    [Tooltip("Temps (s) pendant lequel la spirale reste visible après être arrivée à la main (moins si le geste suivant commence)")]
    public float maintien = 1.5f;
    [Tooltip("Durée (s) de la disparition : la spirale s'efface en partant du pied, comme elle est montée, et finit dans la main")]
    public float effacement = 0.9f;
    [Tooltip("Durée minimale (s) de la montée, pour qu'elle reste visible : au besoin elle part un peu avant l'appui")]
    public float monteeMinimale = 1.5f;
    [Tooltip("Temps (s) ignoré après la réception du saut de synchronisation (les bras y bougent vite)")]
    public float apresSaut = 1f;

    [Header("Essais")]
    [Tooltip("Décoché : la hauteur se règle à la main avec « Progression » (pied et main droits si Auto)")]
    public bool automatique = true;
    [Range(0f, 1f)] public float progression;

    [Header("Forme")]
    [Tooltip("Hauteur (m) parcourue le long de la jambe pour un tour : plus grand = moins de tours")]
    public float pasJambe = 0.4f;
    [Tooltip("Nombre de tours autour du bras")]
    [Range(0f, 3f)] public float toursBras = 1.25f;
    public float rayonCheville = 0.13f;
    public float rayonCuisse = 0.12f;
    public float rayonEpaule = 0.08f;
    [Tooltip("Distance (m) entre la colonne et le trajet dans le dos : à augmenter si la spirale rentre dans le corps")]
    public float ecartDos = 0.15f;
    [Range(0.002f, 0.05f)] public float epaisseur = 0.016f;

    const int PointsParSegment = 24;
    const float Pas = 1f / 60f;   // pas d'analyse de la prise (s)

    // Un geste : la spirale part du pied à « appui » et atteint la main à « frappe » (temps dans le clip, s)
    struct Geste { public float appui, frappe, fin; public bool piedGauche, mainGauche; }

    Animator animator;
    InsolePlayback semelles;
    LineRenderer ligne;
    readonly List<Geste> gestes = new();
    bool analyse;

    // Os du trajet en cours
    Transform pied, genou, hanche, bassin, colonne, poitrine, epaule, coude, main;
    Transform hancheG, hancheD, epauleG, epauleD;

    readonly List<Vector3> trajet = new();      // spirale complète, du sol à la main
    readonly List<Vector3> enroulement = new(); // calcul intermédiaire

    void OnEnable()
    {
        ligne = GetComponent<LineRenderer>();
        ligne.useWorldSpace = true;
        ligne.positionCount = 0;
    }

    void Start()
    {
        var reglages = FindAnyObjectByType<ReglagesCaptation>();
        animator = reglages != null ? reglages.animator : null;
        semelles = reglages != null ? reglages.semelles : null;
        if (animator == null) { Debug.LogError($"{name} : personnage introuvable (REGLAGES_CAPTATION).", this); enabled = false; }
    }

    Transform Os(HumanBodyBones b) => animator.GetBoneTransform(b);

    // L'analyse est faite ici, après tous les Start : les semelles sont alors chargées et synchronisées
    void LateUpdate()
    {
        if (animator == null) return;
        var clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0) return;
        float duree = clips[0].clip.length;
        if (!analyse) { Analyser(duree); analyse = true; }

        bool piedGauche = piedAppui == Choix.Gauche, mainGauche = mainFrappe == Choix.Gauche;
        float efface = 0f;   // part déjà effacée de la spirale, depuis le pied (0 = entière)
        if (automatique)
        {
            float t = Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f) * duree;
            int i = gestes.FindIndex(g => t >= g.appui && t <= g.fin);
            if (i < 0) { ligne.positionCount = 0; return; }   // pas de geste en cours : rien à l'écran
            var geste = gestes[i];
            progression = Mathf.InverseLerp(geste.appui, geste.frappe, t);
            float debutEffacement = Mathf.Max(geste.frappe, geste.fin - effacement);
            if (t > debutEffacement) efface = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(debutEffacement, geste.fin, t));
            piedGauche = geste.piedGauche;
            mainGauche = geste.mainGauche;
        }

        if (!ChoisirOs(piedGauche, mainGauche)) return;
        Construire();
        Dessiner(efface);
    }

    bool ChoisirOs(bool pg, bool mg)
    {
        pied     = Os(pg ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
        genou    = Os(pg ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
        hanche   = Os(pg ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
        bassin   = Os(HumanBodyBones.Hips);
        colonne  = Os(HumanBodyBones.Spine);
        poitrine = Os(HumanBodyBones.Chest);
        epaule   = Os(mg ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
        coude    = Os(mg ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
        main     = Os(mg ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        hancheG  = Os(HumanBodyBones.LeftUpperLeg);  hancheD = Os(HumanBodyBones.RightUpperLeg);
        epauleG  = Os(HumanBodyBones.LeftUpperArm);  epauleD = Os(HumanBodyBones.RightUpperArm);
        foreach (var o in new[] { pied, genou, hanche, bassin, colonne, poitrine, epaule, coude, main, hancheG, hancheD, epauleG, epauleD })
            if (o == null) return false;
        return true;
    }

    // ---------------------------------------------------------------- Analyse de la prise

    void Analyser(float duree)
    {
        gestes.Clear();
        int n = Mathf.FloorToInt(duree / Pas);
        if (n < 30) return;
        VitessesMains(duree, n, out float[] gauche, out float[] droite);

        // Rien avant la fin du saut de synchronisation
        float debut = semelles != null && semelles.MocapJumpLanding >= 0f ? semelles.MocapJumpLanding + apresSaut : 0f;

        // Vitesse de la main retenue à chaque instant
        var v = new float[n];
        float max = 0f;
        for (int i = 0; i < n; i++)
        {
            v[i] = mainFrappe == Choix.Gauche ? gauche[i]
                 : mainFrappe == Choix.Droite ? droite[i]
                 : Mathf.Max(gauche[i], droite[i]);
            if (i * Pas >= debut) max = Mathf.Max(max, v[i]);
        }
        float seuil = Mathf.Max(vitesseMinimale, seuilGeste * max);

        // Les pics les plus rapides d'abord, en écartant ceux trop proches d'un pic déjà retenu
        var ordre = new List<int>();
        for (int i = 1; i < n - 1; i++)
            if (i * Pas >= debut + 0.3f && v[i] >= seuil && v[i] >= v[i - 1] && v[i] > v[i + 1]) ordre.Add(i);
        ordre.Sort((a, b) => v[b].CompareTo(v[a]));
        var pics = new List<int>();
        foreach (int i in ordre)
            if (pics.TrueForAll(j => Mathf.Abs(i - j) * Pas >= ecartGestes)) pics.Add(i);
        pics.Sort();

        float finPrecedente = debut;
        foreach (int i in pics)
        {
            var g = new Geste
            {
                frappe = i * Pas,
                mainGauche = mainFrappe == Choix.Gauche || (mainFrappe == Choix.Auto && gauche[i] > droite[i]),
            };
            TrouverAppui(ref g, finPrecedente);
            // Auto : la spirale va du pied d'appui à la main du côté opposé (pied droit → main gauche, et inversement),
            // comme dans le mouvement ; le côté de la main la plus rapide dépend trop des proportions de l'avatar.
            if (mainFrappe == Choix.Auto) g.mainGauche = !g.piedGauche;
            g.appui = Mathf.Min(g.appui, Mathf.Max(finPrecedente, g.frappe - monteeMinimale));
            g.fin = g.frappe + maintien;
            gestes.Add(g);
            finPrecedente = g.frappe + 0.2f;   // le geste suivant peut partir juste après celui-ci
        }
        // Une spirale s'efface quand la suivante part du pied
        for (int k = 0; k + 1 < gestes.Count; k++)
        {
            var g = gestes[k];
            g.fin = Mathf.Min(g.fin, gestes[k + 1].appui);
            gestes[k] = g;
        }

        if (debut > 0f) Debug.Log($"{name} : saut de synchronisation ignoré (jusqu'à {debut:F2} s).", this);
        if (gestes.Count == 0)
            Debug.LogWarning($"{name} : aucun geste brusque trouvé (vitesse max {max:F2} m/s). Baisser les seuils.", this);
        foreach (var g in gestes)
            Debug.Log($"{name} : appui pied {(g.piedGauche ? "gauche" : "droit")} à {g.appui:F2} s → " +
                      $"geste main {(g.mainGauche ? "gauche" : "droite")} à {g.frappe:F2} s", this);
    }

    // Rejoue le clip image par image et mesure la vitesse de chaque main par rapport au bassin
    void VitessesMains(float duree, int n, out float[] gauche, out float[] droite)
    {
        Transform b = Os(HumanBodyBones.Hips), mg = Os(HumanBodyBones.LeftHand), md = Os(HumanBodyBones.RightHand);
        var posG = new Vector3[n];
        var posD = new Vector3[n];

        var etat = animator.GetCurrentAnimatorStateInfo(0);
        bool rootMotion = animator.applyRootMotion;
        var culling = animator.cullingMode;
        animator.applyRootMotion = false;
        // Sinon, sur le site, le personnage pas encore affiché reste figé pendant le parcours (vitesses nulles, aucune spirale)
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        for (int i = 0; i < n; i++)
        {
            animator.Play(etat.fullPathHash, 0, i * Pas / duree);
            animator.Update(0f);
            posG[i] = mg.position - b.position;
            posD[i] = md.position - b.position;
        }
        animator.Play(etat.fullPathHash, 0, etat.normalizedTime);   // retour à l'instant en cours
        animator.Update(0f);
        animator.applyRootMotion = rootMotion;
        animator.cullingMode = culling;

        gauche = Vitesses(posG);
        droite = Vitesses(posD);
    }

    // Vitesse sur une fenêtre de 0,2 s (efface le bruit de la capture)
    static float[] Vitesses(Vector3[] p)
    {
        const int demi = 6;
        var v = new float[p.Length];
        for (int i = demi; i < p.Length - demi; i++)
            v[i] = Vector3.Distance(p[i + demi], p[i - demi]) / (2 * demi * Pas);
        return v;
    }

    // Pied d'appui : celui dont la charge monte le plus avant le geste.
    // Départ : quand sa charge quitte son creux (10 % de la montée).
    void TrouverAppui(ref Geste g, float auPlusTot)
    {
        float debut = Mathf.Max(auPlusTot, g.frappe - rechercheAppui);
        float fin = g.frappe - 0.3f;                      // la montée de la spirale dure au moins 0,3 s
        g.appui = Mathf.Max(auPlusTot, g.frappe - 1.5f);  // valeurs de secours sans semelles
        g.piedGauche = piedAppui == Choix.Gauche;
        if (semelles == null || fin <= debut || !semelles.TryLoadAt(0f, out _, out _)) return;

        float meilleureMontee = 0f;
        foreach (bool gauche in new[] { true, false })
        {
            if (piedAppui != Choix.Auto && gauche != (piedAppui == Choix.Gauche)) continue;

            float creux = float.MaxValue, tCreux = debut;
            for (float t = debut; t <= fin; t += Pas)
            {
                float c = Charge(t, gauche);
                if (c < creux) { creux = c; tCreux = t; }
            }
            float sommet = creux;
            for (float t = tCreux; t <= g.frappe; t += Pas) sommet = Mathf.Max(sommet, Charge(t, gauche));

            if (sommet - creux <= meilleureMontee) continue;
            meilleureMontee = sommet - creux;
            g.piedGauche = gauche;
            float depart = tCreux;
            while (depart < fin && Charge(depart, gauche) < creux + 0.1f * meilleureMontee) depart += Pas;
            g.appui = depart;
        }
    }

    float Charge(float t, bool gauche)
    {
        semelles.TryLoadAt(t, out float l, out float r);
        return gauche ? l : r;
    }

    // ---------------------------------------------------------------- Forme

    // Trajet complet : spirale autour de la jambe, glissade dans le dos, spirale autour du bras
    void Construire()
    {
        trajet.Clear();
        Vector3 dosBassin = Dos(hancheG, hancheD);
        Vector3 dosPoitrine = Dos(epauleG, epauleD);

        // 1. Jambe : un nombre entier de tours, pour partir du talon et finir à l'arrière de la cuisse
        Vector3 c = pied.position;
        var axeJambe = Courbe(new[] { new Vector3(c.x, 0.02f, c.z), c, genou.position, hanche.position });
        int tours = Mathf.Max(1, Mathf.RoundToInt(Longueur(axeJambe) / Mathf.Max(pasJambe, 0.05f)));
        Enrouler(axeJambe, new[] { rayonCheville, rayonCheville * 0.85f, rayonCuisse * 0.8f, rayonCuisse }, tours, dosBassin);
        trajet.AddRange(enroulement);

        // 3. Bras (calculé avant le dos, pour savoir où la glissade doit arriver)
        var axeBras = Courbe(new[] { epaule.position, coude.position, main.position });
        Enrouler(axeBras, new[] { rayonEpaule, rayonEpaule * 0.75f, rayonEpaule * 0.3f }, toursBras, dosPoitrine);

        // 2. Dos : derrière le bassin, la colonne et la poitrine, en allant du côté de la jambe vers celui du bras
        Vector3 coteJambe = Horizontal(hanche.position - bassin.position);
        Vector3 coteBras = Horizontal(epaule.position - poitrine.position);
        Vector3 dosMilieu = (dosBassin + dosPoitrine).normalized;
        var dos = Courbe(new[]
        {
            trajet[^1],
            bassin.position + dosBassin * ecartDos + coteJambe * 0.07f,
            colonne.position + dosMilieu * ecartDos + coteJambe * 0.03f,
            poitrine.position + dosPoitrine * ecartDos + coteBras * 0.08f,
            enroulement[0],
        });
        for (int i = 1; i < dos.Count - 1; i++) trajet.Add(dos[i].p);

        trajet.AddRange(enroulement);
    }

    // Vers l'arrière du corps, à partir des articulations gauche et droite (hanches ou épaules)
    Vector3 Dos(Transform gauche, Transform droite)
    {
        Vector3 avant = Vector3.Cross(droite.position - gauche.position, Vector3.up);
        avant.y = 0f;
        return avant.sqrMagnitude > 1e-6f ? -avant.normalized : -animator.transform.forward;
    }

    static Vector3 Horizontal(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.zero;
    }

    // Courbe lissée (Catmull-Rom) passant par les points ; u = indice du segment + position dans le segment
    static List<(Vector3 p, float u)> Courbe(Vector3[] pts)
    {
        var res = new List<(Vector3, float)>();
        for (int i = 0; i < pts.Length - 1; i++)
        {
            Vector3 p0 = pts[Mathf.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Mathf.Min(i + 2, pts.Length - 1)];
            for (int k = 0; k < PointsParSegment; k++)
            {
                float t = k / (float)PointsParSegment;
                res.Add((0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t
                                 + (3f * p1 - p0 - 3f * p2 + p3) * t * t * t), i + t));
            }
        }
        res.Add((pts[^1], pts.Length - 1));
        return res;
    }

    static float Longueur(List<(Vector3 p, float u)> c)
    {
        float l = 0f;
        for (int i = 1; i < c.Count; i++) l += Vector3.Distance(c[i - 1].p, c[i].p);
        return l;
    }

    // Spirale autour d'un axe : « tours » tours sur toute sa longueur, en partant du côté « depart » (le dos).
    // Le rayon suit les valeurs données pour chaque point de l'axe.
    void Enrouler(List<(Vector3 p, float u)> axe, float[] rayon, float tours, Vector3 depart)
    {
        enroulement.Clear();
        float total = Mathf.Max(Longueur(axe), 1e-4f), s = 0f;
        for (int i = 0; i < axe.Count; i++)
        {
            if (i > 0) s += Vector3.Distance(axe[i - 1].p, axe[i].p);
            Vector3 t = (axe[Mathf.Min(i + 1, axe.Count - 1)].p - axe[Mathf.Max(i - 1, 0)].p).normalized;
            // Repère perpendiculaire à l'axe, orienté vers le dos (ou vers le haut si l'axe pointe vers le dos)
            Vector3 n = depart - t * Vector3.Dot(depart, t);
            if (n.sqrMagnitude < 0.05f) n = Vector3.up - t * Vector3.Dot(Vector3.up, t);
            n.Normalize();
            Vector3 b = Vector3.Cross(t, n);

            float a = 2f * Mathf.PI * tours * s / total;
            int k = Mathf.Min(Mathf.FloorToInt(axe[i].u), rayon.Length - 2);
            float r = Mathf.Lerp(rayon[k], rayon[k + 1], axe[i].u - k);
            enroulement.Add(axe[i].p + r * (Mathf.Cos(a) * n + Mathf.Sin(a) * b));
        }
    }

    // N'affiche que le début du trajet, selon la progression (au départ, la spirale entoure déjà le pied)
    // Trace la partie visible du trajet : de « efface » (part déjà effacée depuis le pied) jusqu'au front qui monte
    readonly List<Vector3> visible = new();
    void Dessiner(float efface)
    {
        float total = 0f;
        for (int i = 1; i < trajet.Count; i++) total += Vector3.Distance(trajet[i - 1], trajet[i]);
        float fin = total * Mathf.Lerp(0.06f, 1f, progression);
        float debut = Mathf.Min(total * efface, fin);
        if (fin - debut < 0.01f) { ligne.positionCount = 0; return; }

        visible.Clear();
        float s = 0f;
        for (int i = 1; i < trajet.Count && s < fin; i++)
        {
            Vector3 a = trajet[i - 1], b = trajet[i];
            float l = Vector3.Distance(a, b);
            if (s + l >= debut)
            {
                // Premier point coupé exactement au début de la partie visible, dernier point exactement au front
                if (visible.Count == 0) visible.Add(Vector3.Lerp(a, b, l > 1e-6f ? Mathf.Clamp01((debut - s) / l) : 0f));
                if (s + l >= fin) { visible.Add(Vector3.Lerp(a, b, l > 1e-6f ? (fin - s) / l : 0f)); break; }
                visible.Add(b);
            }
            s += l;
        }

        ligne.positionCount = visible.Count;
        for (int i = 0; i < visible.Count; i++) ligne.SetPosition(i, visible[i]);
        ligne.widthMultiplier = epaisseur;
    }
}
