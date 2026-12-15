using System.Collections.Generic;
using System;
using System.Text;
using UnityEngine;

// CONTACT DES MAINS DANS LES DUOS (Duo_SiZhengShou, Duo_SiZhengShou2).
//
// Pendant la captation, les deux personnes se touchent les poignets et les avant-bras. Rejouées sur des avatars aux
// proportions différentes (Sophie et Andrew), leurs bras ne se touchent plus (quelques centimètres d'écart) ou, à d'autres
// moments, rentrent l'un dans l'autre.
//
// La correction est calculée UNE FOIS au lancement, sur toute la prise (30 images/s), comme une retouche image par image :
//  1. pour chaque image et chaque paire de bras (un de chaque personne), écart entre les « avant-bras + main » ;
//     s'ils sont proches, on ramène l'écart à celui du contact (somme des épaisseurs des deux bras à cet endroit : avant-bras, poignet ou main) : rapprocher s'ils sont trop loin, écarter s'ils
//     rentrent l'un dans l'autre. On déplace, on remesure et on corrige le reste (6 passes) : un bras tiré par deux bras
//     à la fois ne dépasse pas le contact. Le côté de chaque bras est suivi d'une image à l'autre : deux bras qui se traversent
//     sont remis chacun de son côté (au lieu d'être tirés dans l'autre sens) ;
//  2. le déplacement voulu de chaque poignet est lissé dans le temps, dans les deux sens (pas de retard), sur ~0,15 s :
//     aucune main ne peut sauter d'une image à l'autre.
// Pendant la lecture, on lit ce déplacement à l'instant courant et on l'applique par une cinématique inverse à deux os
// (épaule fixe, le coude suit, l'orientation de la main est gardée). Les personnages ne bougent pas par « root motion »
// dans ces scènes : la prise analysée et la prise jouée sont identiques.
// C'est une correction de la capture, pas un effet : elle est rangée sous « Features » (désactivable dans Unity) et n'apparaît
// pas dans la liste des effets du site (son nom commence par « Correction »).
[DefaultExecutionOrder(-90)]   // après l'animation, avant les features qui lisent les mains
public class ContactMains : MonoBehaviour
{
    [Tooltip("Écart (m, entre les axes des avant-bras) à partir duquel on commence à corriger")]
    public float distanceDebut = 0.30f;
    [Tooltip("Écart (m) en dessous duquel la correction est complète")]
    public float distancePleine = 0.16f;
    [Header("Épaisseur des bras (m, demi-épaisseur depuis l'axe) : deux bras se touchent quand l'écart de leurs axes vaut la somme")]
    public float rayonCoude = 0.045f;
    public float rayonPoignet = 0.028f;
    public float rayonMain = 0.017f;
    [Tooltip("Déplacement maximal d'un poignet (m) : au-delà, le geste serait déformé")]
    public float deplacementMax = 0.15f;
    [Tooltip("Lissage dans le temps (s, écart type) de la correction calculée")]
    public float lissage = 0.15f;
    [Tooltip("Écrire dans la console la mesure de la correction (réglage)")]
    public bool journal = true;

    const float Cadence = 30f;

    class Bras
    {
        public Transform epaule, coude, main, bout;
        public Vector3 axeCoude;   // dernier axe de pliage fiable (bras presque tendu : l'axe calculé n'est pas fiable)
        public Vector3 Bout => bout != null ? bout.position : main.position + (main.position - coude.position).normalized * 0.09f;
    }

    readonly List<Bras> bras = new();   // 0, 1 : personne principale (G, D) ; 2, 3 : partenaire (G, D)
    Animator principal, partenaire;
    Vector3[][] decalages;              // [bras][image] : déplacement du poignet, calculé sur toute la prise
    float duree;
    bool pret;

    void Start()
    {
        var reglages = FindAnyObjectByType<ReglagesCaptation>();
        principal = reglages != null ? reglages.animator : null;
        partenaire = reglages != null ? reglages.partenaire : null;
        if (principal == null || partenaire == null) { Debug.LogWarning($"{name} : duo introuvable (REGLAGES_CAPTATION).", this); enabled = false; return; }
        foreach (var a in new[] { principal, partenaire })
            foreach (bool gauche in new[] { true, false })
            {
                var b = new Bras
                {
                    epaule = a.GetBoneTransform(gauche ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm),
                    coude = a.GetBoneTransform(gauche ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm),
                    main = a.GetBoneTransform(gauche ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand),
                    bout = a.GetBoneTransform(gauche ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal),
                };
                if (b.epaule == null || b.coude == null || b.main == null) { Debug.LogWarning($"{name} : os du bras introuvables.", this); enabled = false; return; }
                bras.Add(b);
            }
    }

    void LateUpdate()
    {
        if (!pret) { pret = true; Preparer(); }
        if (decalages == null) return;
        var e = principal.GetCurrentAnimatorStateInfo(0);
        float t = Mathf.Repeat(e.normalizedTime, 1f) * duree;
        for (int k = 0; k < 4; k++) Appliquer(k, Lire(decalages[k], t));
    }

    void Appliquer(int k, Vector3 v)
    {
        if (v.sqrMagnitude > 1e-8f) Atteindre(bras[k], bras[k].main.position + v);
    }

    static Vector3 Lire(Vector3[] c, float t)
    {
        float x = Mathf.Clamp(t * Cadence, 0f, c.Length - 1);
        int i = Mathf.Min((int)x, c.Length - 2);
        return Vector3.Lerp(c[i], c[i + 1], x - i);
    }

    // ------------------------------------------------------------------ calcul sur toute la prise

    void Preparer()
    {
        var clips = principal.GetCurrentAnimatorClipInfo(0);
        var clipsP = partenaire.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0 || clipsP.Length == 0) { Debug.LogWarning($"{name} : pas de clip à analyser.", this); return; }
        duree = clips[0].clip.length;
        if (Charger()) return;
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        var anims = new[] { principal, partenaire };
        var durees = new[] { duree, clipsP[0].clip.length };
        var etats = new[] { principal.GetCurrentAnimatorStateInfo(0), partenaire.GetCurrentAnimatorStateInfo(0) };
        var racines = new bool[2]; var cull = new AnimatorCullingMode[2];
        for (int k = 0; k < 2; k++)
        {
            racines[k] = anims[k].applyRootMotion; cull[k] = anims[k].cullingMode;
            anims[k].applyRootMotion = false; anims[k].cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        void Echantillon(float t)
        {
            for (int k = 0; k < 2; k++) { anims[k].Play(etats[k].fullPathHash, 0, Mathf.Clamp01(t / durees[k])); anims[k].Update(0f); }
        }

        int n = Mathf.CeilToInt(duree * Cadence) + 1;
        var brut = new Vector3[4][];
        for (int k = 0; k < 4; k++) brut[k] = new Vector3[n];
        var cote = new Vector3[4];       // par paire de bras : direction de l'un vers l'autre (côté de chaque bras), suivie dans le temps
        var dPrec = new float[4];        // écart de la paire à l'image précédente
        var poids = new float[4]; var ecartCapture = new float[4]; var off = new Vector3[4];
        int traversees = 0;
        for (int p = 0; p < 4; p++) dPrec[p] = 1f;
        for (int f = 0; f < n; f++)
        {
            // 1) Écart de chaque paire dans la capture et côté de chaque bras
            Echantillon(f / Cadence);
            for (int i = 0; i < 2; i++)
                for (int j = 2; j < 4; j++)
                {
                    int p = i * 2 + (j - 2);
                    float d = Ecart(i, j, out var pa, out var pb, out _);
                    Vector3 dir = d > 1e-5f ? (pb - pa) / d : cote[p];
                    // Bras proches à l'image précédente et direction inversée : ils se sont traversés, on garde le côté d'avant
                    if (dPrec[p] < 0.15f && cote[p] != Vector3.zero && Vector3.Dot(dir, cote[p]) < 0f) { dir = -dir; d = -d; traversees++; }
                    cote[p] = dir; dPrec[p] = Mathf.Abs(d);
                    ecartCapture[p] = d;
                    poids[p] = d <= distancePleine ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(distanceDebut, distancePleine, d));
                }
            // 2) Plusieurs passes : on déplace les poignets, on remesure, on corrige le reste. Les bras proches dans la capture
            //    sont amenés au contact ; toutes les paires sont empêchées de se rentrer dedans
            for (int k = 0; k < 4; k++) off[k] = Vector3.zero;
            Resoudre(f, off, cote, poids, ecartCapture, true, Echantillon);
            for (int k = 0; k < 4; k++) brut[k][f] = off[k];
        }

        // 3) Lissage dans le temps, puis dernière passe qui ne fait qu'écarter les bras qui se rentreraient dedans
        //    On alterne 5 fois lissage et écartement, et on finit par un lissage : plus de saut, et les bras qui se
        //    rentreraient encore dedans ne le font que de quelques millimètres
        decalages = new Vector3[4][];
        for (int k = 0; k < 4; k++) decalages[k] = (Vector3[])brut[k].Clone();
        for (int tour = 0; tour < 5; tour++)
        {
            for (int k = 0; k < 4; k++) decalages[k] = Lisser(decalages[k], lissage * Cadence);
            for (int f = 0; f < n; f++)
            {
                for (int k = 0; k < 4; k++) off[k] = decalages[k][f];
                Resoudre(f, off, null, null, null, false, Echantillon);
                for (int k = 0; k < 4; k++) decalages[k][f] = off[k];
            }
        }
        for (int k = 0; k < 4; k++) decalages[k] = Lisser(decalages[k], lissage * Cadence);

        float calcul = (float)chrono.Elapsed.TotalSeconds;
        Enregistrer(n);
        if (journal) { Mesurer(n, Echantillon, traversees, decalages, "finale"); Debug.Log($"{name} : calcul de la correction en {calcul:0.00} s.", this); }

        for (int k = 0; k < 2; k++)
        {
            anims[k].Play(etats[k].fullPathHash, 0, etats[k].normalizedTime); anims[k].Update(0f);
            anims[k].applyRootMotion = racines[k]; anims[k].cullingMode = cull[k];
        }
    }

    // ------------------------------------------------------------------ correction enregistrée à l'avance

    string Chemin => "ContactMains/" + gameObject.scene.name;
    // Réglages + noms des clips joués : la correction est recalculée si l'un change (ex. prise nettoyée de ses sauts)
    string Reglages => FormattableString.Invariant(
        $"v2 {distanceDebut} {distancePleine} {rayonCoude} {rayonPoignet} {rayonMain} {deplacementMax} {lissage} {NomClip(principal)} {NomClip(partenaire)}");

    static string NomClip(Animator a)
    {
        var c = a != null ? a.GetCurrentAnimatorClipInfo(0) : null;
        return c != null && c.Length > 0 ? c[0].clip.name : "?";
    }

    bool Charger()
    {
        var d = Resources.Load<ContactMainsDonnees>(Chemin);
        if (d == null || d.reglages != Reglages || Mathf.Abs(d.duree - duree) > 0.01f || d.decalages == null
            || d.decalages.Length != 4 * d.images || d.images < 2)
        {
            if (d != null) Debug.Log($"{name} : correction enregistrée périmée (réglages ou prise changés), recalcul.", this);
            return false;
        }
        decalages = new Vector3[4][];
        for (int k = 0; k < 4; k++) { decalages[k] = new Vector3[d.images]; System.Array.Copy(d.decalages, k * d.images, decalages[k], 0, d.images); }
        if (journal) Debug.Log($"{name} : correction lue dans Resources/{Chemin} ({d.images} images).", this);
        return true;
    }

    void Enregistrer(int n)
    {
#if UNITY_EDITOR
        var d = ScriptableObject.CreateInstance<ContactMainsDonnees>();
        d.reglages = Reglages; d.duree = duree; d.images = n; d.decalages = new Vector3[4 * n];
        for (int k = 0; k < 4; k++) System.Array.Copy(decalages[k], 0, d.decalages, k * n, n);
        const string dossier = "Assets/Resources/ContactMains";
        if (!UnityEditor.AssetDatabase.IsValidFolder("Assets/Resources")) UnityEditor.AssetDatabase.CreateFolder("Assets", "Resources");
        if (!UnityEditor.AssetDatabase.IsValidFolder(dossier)) UnityEditor.AssetDatabase.CreateFolder("Assets/Resources", "ContactMains");
        string chemin = $"{dossier}/{gameObject.scene.name}.asset";
        UnityEditor.AssetDatabase.DeleteAsset(chemin);
        UnityEditor.AssetDatabase.CreateAsset(d, chemin);
        UnityEditor.AssetDatabase.SaveAssets();
        Debug.Log($"{name} : correction enregistrée dans {chemin} (le site la lira sans la recalculer).", this);
#else
        Debug.LogWarning($"{name} : correction absente ou périmée dans Resources/{Chemin} : calculée au lancement (lent). Lancer la scène dans l'éditeur pour l'enregistrer.", this);
#endif
    }

    // Passes de correction d'une image. tirer = vrai : amène au contact les paires proches dans la capture (poids) et
    // écarte celles qui se rentrent dedans ; tirer = faux : écarte seulement. cote = null : côté pris sur l'image elle-même.
    void Resoudre(int f, Vector3[] off, Vector3[] cote, float[] poids, float[] ecartCapture, bool tirer, System.Action<float> echantillon)
    {
        float marge = tirer ? 0f : 0.01f;
        for (int it = 0; it < 6; it++)
        {
            echantillon(f / Cadence);
            var dirCapture = new Vector3[4];
            if (cote == null)
                for (int i = 0; i < 2; i++)
                    for (int j = 2; j < 4; j++)
                    {
                        float d0 = Ecart(i, j, out var a0, out var b0, out _);
                        dirCapture[i * 2 + (j - 2)] = d0 > 1e-5f ? (b0 - a0) / d0 : Vector3.zero;
                    }
            for (int k = 0; k < 4; k++) Appliquer(k, off[k]);
            bool change = false;
            for (int i = 0; i < 2; i++)
                for (int j = 2; j < 4; j++)
                {
                    int p = i * 2 + (j - 2);
                    Vector3 sens = cote != null ? cote[p] : dirCapture[p];
                    float d = Ecart(i, j, out var pa, out var pb, out float contact);
                    Vector3 dir = d > 1e-5f ? (pb - pa) / d : sens;
                    if (sens != Vector3.zero && Vector3.Dot(dir, sens) < 0f) { dir = -dir; d = -d; }
                    float cible;
                    if (tirer && poids[p] > 0f)
                        // écart voulu : celui de la capture si les bras sont loin, le contact s'ils sont proches
                        cible = Mathf.Lerp(ecartCapture[p], contact, poids[p]);
                    else if (d < contact + marge) cible = contact + marge;   // ils se rentrent dedans : on les écarte (avec une marge,
                                                                            // que le lissage final grignote)
                    else continue;
                    if (!tirer && d >= cible) continue;
                    Vector3 moitie = dir * ((d - cible) * 0.5f * 0.8f);   // > 0 : rapprocher ; < 0 : écarter
                    off[i] += moitie;
                    off[j] -= moitie;
                    change = true;
                }
            for (int k = 0; k < 4; k++) off[k] = Vector3.ClampMagnitude(off[k], deplacementMax);
            if (!change) break;
        }
    }

    // Lissage gaussien centré (dans les deux sens du temps : la correction n'est jamais en retard)
    static Vector3[] Lisser(Vector3[] v, float sigma)
    {
        if (sigma <= 0.01f) return (Vector3[])v.Clone();
        int r = Mathf.CeilToInt(sigma * 3f);
        var poids = new float[r + 1];
        for (int i = 0; i <= r; i++) poids[i] = Mathf.Exp(-0.5f * i * i / (sigma * sigma));
        var s = new Vector3[v.Length];
        for (int f = 0; f < v.Length; f++)
        {
            Vector3 somme = Vector3.zero; float total = 0f;
            for (int i = -r; i <= r; i++)
            {
                int g = f + i;
                if (g < 0 || g >= v.Length) continue;
                somme += v[g] * poids[Mathf.Abs(i)]; total += poids[Mathf.Abs(i)];
            }
            s[f] = somme / total;
        }
        return s;
    }

    // Rejoue la prise corrigée et mesure : sauts des mains, bras qui se rentrent dedans et bras au contact (avant / après)
    void Mesurer(int n, System.Action<float> echantillon, int traversees, Vector3[][] tab, string etiquette)
    {
        float pire = 0f, tPire = 0f; int sauts = 0, dedansAvant = 0, dedansApres = 0, contactAvant = 0, contactApres = 0;
        var precBrut = new Vector3[4]; var precCorr = new Vector3[4]; var b = new Vector3[4];
        for (int f = 0; f < n; f++)
        {
            echantillon(f / Cadence);
            float minAvant = MinEcart();
            for (int k = 0; k < 4; k++) b[k] = bras[k].main.position;
            for (int k = 0; k < 4; k++) Appliquer(k, tab[k][f]);
            float minApres = MinEcart();
            if (minAvant < -0.015f) dedansAvant++;
            if (minApres < -0.015f) dedansApres++;
            if (minAvant < 0.02f) contactAvant++;
            if (minApres < 0.02f) contactApres++;
            for (int k = 0; k < 4; k++)
            {
                Vector3 c = bras[k].main.position;
                if (f > 0)
                {
                    // vitesse en plus de celle de la capture : une main qui saute bouge plus vite que la vraie main
                    float s = Vector3.Distance(c, precCorr[k]) - Vector3.Distance(b[k], precBrut[k]);
                    if (s > pire) { pire = s; tPire = f / Cadence; }
                    if (s > 0.01f) sauts++;
                }
                precCorr[k] = c; precBrut[k] = b[k];
            }
        }
        foreach (var br in bras) br.axeCoude = Vector3.zero;
        var sb = new StringBuilder($"{name} : correction {etiquette} calculée sur {n} images ({traversees} fois deux bras qui se traversaient). ");
        sb.Append($"Main corrigée plus rapide que la vraie : au plus {pire * 100f:0.0} cm par image (à {tPire:0.00} s), {sauts} image(s) à plus de 1 cm. ");
        sb.Append($"Bras qui se rentrent dedans (de plus de 1,5 cm) : {dedansAvant} image(s) avant, {dedansApres} après. ");
        sb.Append($"Bras au contact (à moins de 2 cm) : {contactAvant} image(s) avant, {contactApres} après.");
        Debug.Log(sb.ToString(), this);
    }

    // Plus petit espace entre les surfaces des bras des deux personnes (négatif : ils se rentrent dedans)
    float MinEcart()
    {
        float min = float.MaxValue;
        for (int i = 0; i < 2; i++)
            for (int j = 2; j < 4; j++)
                min = Mathf.Min(min, Ecart(i, j, out _, out _, out float contact) - contact);
        return min;
    }

    // Écart entre les axes des bras i et j (points les plus proches pa, pb) et écart au contact à cet endroit
    float Ecart(int i, int j, out Vector3 pa, out Vector3 pb, out float contact)
    {
        float d = Segments(bras[i].coude.position, bras[i].Bout, bras[j].coude.position, bras[j].Bout, out pa, out pb);
        contact = Rayon(bras[i], pa) + Rayon(bras[j], pb);
        return d;
    }

    // Demi-épaisseur du bras au point p de son axe : avant-bras qui s'affine du coude au poignet, puis main plus plate
    float Rayon(Bras b, Vector3 p)
    {
        float poignet = Vector3.Distance(b.coude.position, b.main.position);
        float s = Vector3.Distance(b.coude.position, p);
        return s < poignet ? Mathf.Lerp(rayonCoude, rayonPoignet, s / Mathf.Max(poignet, 1e-4f))
                           : Mathf.Lerp(rayonPoignet, rayonMain, Mathf.Clamp01((s - poignet) / 0.04f));
    }

    // ------------------------------------------------------------------ outils

    // Cinématique inverse à deux os : la main va en « cible », l'épaule ne bouge pas, la main garde son orientation
    static void Atteindre(Bras b, Vector3 cible)
    {
        Quaternion rotMain = b.main.rotation;
        Vector3 r = b.epaule.position, m = b.coude.position, h = b.main.position;
        float la = Vector3.Distance(r, m), lb = Vector3.Distance(m, h);
        // On ne tend pas le bras au-delà de 98,5 % (un bras tendu n'a plus d'axe de pliage et le coude pourrait se retourner),
        // mais un bras déjà plus tendu dans la capture le reste : le replier d'un coup ferait sauter la main.
        float portee = Mathf.Max((la + lb) * 0.985f, Vector3.Distance(r, h));
        float d = Mathf.Clamp(Vector3.Distance(r, cible), Mathf.Abs(la - lb) + 1e-3f, portee);

        // 1) Plier ou déplier le coude pour que la main soit à la bonne distance de l'épaule
        Vector3 u = r - m, v = h - m;
        Vector3 axe = Vector3.Cross(u, v);
        if (axe.magnitude > 0.14f * la * lb) b.axeCoude = axe.normalized;
        else if (b.axeCoude != Vector3.zero) axe = b.axeCoude;
        if (axe.sqrMagnitude > 1e-10f)
        {
            float actuel = Vector3.Angle(u, v);
            float voulu = Mathf.Acos(Mathf.Clamp((la * la + lb * lb - d * d) / (2f * la * lb), -1f, 1f)) * Mathf.Rad2Deg;
            b.coude.rotation = Quaternion.AngleAxis(voulu - actuel, axe.normalized) * b.coude.rotation;
        }
        // 2) Tourner le bras depuis l'épaule pour viser la cible
        b.epaule.rotation = Quaternion.FromToRotation(b.main.position - r, cible - r) * b.epaule.rotation;
        b.main.rotation = rotMain;
    }

    // Plus courte distance entre les segments [p1, q1] et [p2, q2], et les deux points les plus proches
    static float Segments(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float s, t;
        float c = Vector3.Dot(d1, r), b = Vector3.Dot(d1, d2), den = a * e - b * b;
        s = den > 1e-8f ? Mathf.Clamp01((b * f - c * e) / den) : 0f;
        t = (b * s + f) / e;
        if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
        else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
        c1 = p1 + d1 * s; c2 = p2 + d2 * t;
        return Vector3.Distance(c1, c2);
    }
}
