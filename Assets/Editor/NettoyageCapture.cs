using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

// NETTOYAGE DES SAUTS D'UNE CAPTURE (glitchs de la captation : une articulation « se téléporte » pendant 1 ou 2 images).
//
// Pour chaque contrôleur donné :
//  1. on joue le clip d'origine (FBX) à 120 images/s sur le personnage de la scène et on calcule la vitesse de chaque
//     articulation utile (bassin, buste, tête, bras, avant-bras, mains, doigts, jambes) ;
//  2. une image est un saut quand la vitesse (de déplacement ou de rotation : un poignet qui se retourne tourne sans bouger)
//     d'une articulation dépasse 3 fois sa vitesse habituelle du moment (médiane sur
//     0,2 s) et d'au moins 0,4 m/s : un vrai geste accélère progressivement, un glitch passe d'un coup à 2-6 m/s et revient ;
//  3. sur chaque saut (élargi de 2 images de chaque côté, puis davantage à chaque passe), TOUTES les courbes du clip sont remplacées par une courbe lisse
//     (Hermite) qui raccorde le mouvement d'avant et celui d'après, à la même vitesse ;
//  4. enfin, toute l'animation est légèrement lissée (filtre gaussien à ~6 Hz, l'usage en biomécanique) : un geste humain
//     est plus lent, il ne change pas ; les petits glitchs et tremblements restants, plus rapides, sont gommés ;
//  5. il reste des « bascules » (le squelette change de solution : un coude saute et reste à sa nouvelle place) : on les
//     cherche avec un critère plus fin et on étale la transition sur une zone plus large (jusqu'à ~0,3 s) ;
//  6. le clip réparé est enregistré à côté (Assets/DonneesPro/Propres/<FBX>_propre.anim) et le contrôleur le joue à la place
//     du FBX. Le FBX n'est pas modifié. On recommence (jusqu'à 4 fois) tant qu'il reste des sauts.
// Relancer l'outil repart toujours du FBX d'origine.
public static class NettoyageCapture
{
    const float Cadence = 120f;
    const string Dossier = "Assets/DonneesPro/Propres";

    static readonly string[] ScenesDuos =
    {
        "Assets/Scenes/Captation/Duo_SiZhengShou.unity",
        "Assets/Scenes/Captation/Duo_SiZhengShou2.unity",
    };
    const float Facteur = 3f, Ecart = 0.4f;   // saut : vitesse > 3 x la vitesse habituelle du moment, et d'au moins 0,4 m/s

    static readonly HumanBodyBones[] Os =
    {
        HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
        // bras complets : clavicule, bras, avant-bras, main
        HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
        // doigts (première et deuxième phalange)
        HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftLittleProximal,
        HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftMiddleIntermediate,
        HumanBodyBones.RightThumbProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal,
        HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightMiddleIntermediate,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
        HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
    };

    [MenuItem("Outils/Nettoyer les sauts de capture (duos Si Zheng Shou)")]
    public static void Duos()
    {
        EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
        if (!AssetDatabase.IsValidFolder(Dossier)) AssetDatabase.CreateFolder("Assets/DonneesPro", "Propres");
        // Les sauts sont cherchés sur les personnages de la scène (Sophie, Andrew), ceux que l'on voit : certains sauts
        // n'apparaissent qu'une fois le mouvement reporté sur leurs proportions
        foreach (var s in ScenesDuos)
        {
            EditorSceneManager.OpenScene(s);
            var reglages = Object.FindAnyObjectByType<ReglagesCaptation>();
            foreach (var a in new[] { reglages.animator, reglages.partenaire })
                Nettoyer(AssetDatabase.GetAssetPath(a.runtimeAnimatorController), a);
            // ReglagesCaptation remplace en Play le clip du personnage principal par son champ « mouvement » (le FBX) :
            // sans ce lien, le principal jouait la capture d'origine et aucune réparation ne se voyait (vu le 15/12)
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(AssetDatabase.GetAssetPath(reglages.animator.runtimeAnimatorController));
            var propre = (ctrl.layers[0].stateMachine.defaultState ?? ctrl.layers[0].stateMachine.states[0].state).motion as AnimationClip;
            if (propre != null && reglages.mouvement != propre)
            {
                Debug.Log($"[Nettoyage] {s} : mouvement du principal {(reglages.mouvement != null ? reglages.mouvement.name : "vide")} -> {propre.name}");
                reglages.mouvement = propre;
                EditorUtility.SetDirty(reglages);
                EditorSceneManager.MarkSceneDirty(reglages.gameObject.scene);
                EditorSceneManager.SaveScene(reglages.gameObject.scene);
            }
        }
        AssetDatabase.SaveAssets();
    }

    static void Nettoyer(string cheminControleur, Animator animator)
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(cheminControleur);
        if (ctrl == null) { Debug.LogWarning($"[Nettoyage] Contrôleur introuvable : {cheminControleur}"); return; }
        var etat = ctrl.layers[0].stateMachine.defaultState ?? ctrl.layers[0].stateMachine.states[0].state;
        var clip = etat.motion as AnimationClip;
        string chemin = AssetDatabase.GetAssetPath(clip);
        string fbx = chemin.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase) ? chemin : null;
        if (fbx == null)
        {
            // Déjà nettoyé : on repart du FBX d'origine (même nom, sans « _propre »)
            fbx = $"Assets/DonneesPro/Optitrack/{Path.GetFileNameWithoutExtension(chemin).Replace("_propre", "")}.fbx";
            clip = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (clip == null) { Debug.LogWarning($"[Nettoyage] FBX d'origine introuvable : {fbx}"); return; }
        }

        var go = animator.gameObject;

        var copie = Object.Instantiate(clip);
        copie.name = Path.GetFileNameWithoutExtension(fbx) + "_propre";
        int total = 0, avant = 0;
        var glitchs = new List<int>();   // images des sauts de la capture d'origine
        // Gestes vraiment rapides de la capture (poussée finale...) : protégés, la réparation y reste très locale
        protege = GestesRapides(go, animator, copie);
        for (int passe = 0; passe < 6; passe++)
        {
            var sauts = Detecter(go, animator, copie, out int images);
            if (passe == 0) { avant = sauts.Count; glitchs = new List<int>(sauts); }
            if (sauts.Count == 0) break;
            var segments = Segments(sauts, images, 2 + 3 * passe, protege);   // zone élargie à chaque passe : un glitch plus long que prévu
            Reparer(copie, segments);
            total += segments.Count;
        }
        Adoucir(copie);

        // Phase 2 : il reste des « bascules » (le squelette de la capture change de solution : un coude saute de 30 cm et
        // reste à sa nouvelle place). Réparées en 0,1 s, elles se voient encore ; on cherche les bosses restantes avec un
        // critère plus fin (vitesse habituelle prise sur 0,8 s) et on étale la transition sur une zone de plus en plus large (jusqu'à ~0,3 s de chaque côté)
        var bascules = new SortedSet<float>();
        for (int passe = 0; passe < 10; passe++)
        {
            // seulement près d'un glitch de la capture d'origine (±0,4 s) : ailleurs, un geste rapide est un vrai geste
            // (la poussée finale, par exemple) et ne doit pas être adouci
            var sauts = Detecter(go, animator, copie, out int images, 1.8f, 0.3f, 48).FindAll(f => glitchs.Exists(g => Mathf.Abs(f - g) <= 48) && !protege[f]);
            if (sauts.Count == 0) break;
            foreach (int f in sauts) bascules.Add(Mathf.Round(f / Cadence * 10f) / 10f);
            Reparer(copie, Segments(sauts, images, 8 + 4 * passe, protege));
        }
        int apres = Detecter(go, animator, copie, out _, 1.8f, 0.3f, 48).FindAll(f => glitchs.Exists(g => Mathf.Abs(f - g) <= 48) && !protege[f]).Count;

        string sortie = $"{Dossier}/{copie.name}.anim";
        // Clip neuf construit à partir des courbes réparées : la copie (Instantiate) garde les données d'exécution du clip
        // d'origine, et le Play jouait encore une ancienne version (vu le 15/12 : écart de 60° au poignet avec les courbes)
        copie = Reconstruire(copie);
        AnimationUtility.SetAnimationClipSettings(copie, AnimationUtility.GetAnimationClipSettings(clip));
        AssetDatabase.DeleteAsset(sortie);
        AssetDatabase.CreateAsset(copie, sortie);
        etat.motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(sortie);
        EditorUtility.SetDirty(ctrl);
        Debug.Log($"[Nettoyage] {Path.GetFileName(cheminControleur)} : {avant} image(s) avec un saut dans {Path.GetFileName(fbx)}, "
                  + $"{total} passage(s) réparé(s), bascules étalées vers {string.Join(" ", bascules.Select(x => x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)))} s, {apres} saut(s) restant(s) -> {sortie}");
    }

    // Images (indices à 120 i/s) où une articulation saute
    static List<int> Detecter(GameObject go, Animator animator, AnimationClip clip, out int images, float facteur = Facteur, float ecart = Ecart, int rayon = 12)
    {
        images = Mathf.FloorToInt(clip.length * Cadence) + 1;
        var os = Os.Select(o => animator.GetBoneTransform(o)).Where(t => t != null).ToArray();
        var pos = new Vector3[os.Length, images];
        var rot = new Quaternion[os.Length, images];
        AnimationMode.StartAnimationMode();
        try
        {
            for (int f = 0; f < images; f++)
            {
                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(go, clip, f / Cadence);
                AnimationMode.EndSampling();
                for (int k = 0; k < os.Length; k++) { pos[k, f] = os[k].position; rot[k, f] = os[k].rotation; }
            }
        }
        finally { AnimationMode.StopAnimationMode(); }

        var sauts = new SortedSet<int>();
        var v = new float[images - 1];
        for (int k = 0; k < os.Length; k++)
        {
            for (int f = 0; f < images - 1; f++) v[f] = Vector3.Distance(pos[k, f], pos[k, f + 1]) * Cadence;
            for (int f = 0; f < images - 1; f++)
            {
                float m = Mediane(v, f, rayon);   // vitesse habituelle du moment (rayon 12 = 0,2 s ; 48 = 0,8 s)
                if (v[f] > facteur * m && v[f] - m > ecart) { sauts.Add(f); sauts.Add(f + 1); }
            }
            // Même chose sur la vitesse de ROTATION (°/s) : un poignet qui se retourne d'un coup ne change presque pas de
            // place, il tourne (jusqu'à 1 500 °/s pendant 0,1 s). Seuil : ecart x 375 (0,4 m/s -> 150 °/s)
            for (int f = 0; f < images - 1; f++) v[f] = Quaternion.Angle(rot[k, f], rot[k, f + 1]) * Cadence;
            for (int f = 0; f < images - 1; f++)
            {
                float m = Mediane(v, f, rayon);
                if (v[f] > facteur * m && v[f] - m > ecart * 375f) { sauts.Add(f); sauts.Add(f + 1); }
            }
        }
        return sauts.ToList();
    }

    static AnimationClip Reconstruire(AnimationClip source)
    {
        var neuf = new AnimationClip { name = source.name, frameRate = source.frameRate };
        var liaisons = AnimationUtility.GetCurveBindings(source);
        var courbes = liaisons.Select(l => AnimationUtility.GetEditorCurve(source, l)).ToArray();
        AnimationUtility.SetEditorCurves(neuf, liaisons, courbes);
        return neuf;
    }

    static bool[] protege;
    const float VitesseGeste = 1.5f;   // m/s : au-delà (vitesse lissée sur 0,1 s), une main ou un avant-bras fait un vrai geste rapide

    // Images où une main ou un avant-bras va vite de façon soutenue (vitesse moyennée sur ±0,1 s : un glitch d'une image
    // ne compte presque pas, un vrai geste oui), élargies de 0,1 s
    static bool[] GestesRapides(GameObject go, Animator animator, AnimationClip clip)
    {
        int n = Mathf.FloorToInt(clip.length * Cadence) + 1;
        // mains seulement : une bascule de coude (marche de 30 cm) ressemblerait à un geste rapide et serait protégée à tort
        var os = new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand }
            .Select(o => animator.GetBoneTransform(o)).Where(x => x != null).ToArray();
        var pos = new Vector3[os.Length, n];
        AnimationMode.StartAnimationMode();
        try
        {
            for (int f = 0; f < n; f++)
            {
                AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(go, clip, f / Cadence); AnimationMode.EndSampling();
                for (int k = 0; k < os.Length; k++) pos[k, f] = os[k].position;
            }
        }
        finally { AnimationMode.StopAnimationMode(); }
        var p = new bool[n];
        const int r = 12;
        for (int k = 0; k < os.Length; k++)
            for (int f = r; f < n - r; f++)
            {
                // vitesse moyenne sur ±0,1 s = déplacement net / 0,2 s (un aller-retour de glitch s'annule)
                float v = Vector3.Distance(pos[k, f - r], pos[k, f + r]) / (2f * r / Cadence);
                if (v > VitesseGeste) for (int i = Mathf.Max(0, f - r); i <= Mathf.Min(n - 1, f + r); i++) p[i] = true;
            }
        return p;
    }

    static readonly List<float> tampon = new();
    static float Mediane(float[] v, int centre, int rayon)
    {
        tampon.Clear();
        for (int i = Mathf.Max(0, centre - rayon); i <= Mathf.Min(v.Length - 1, centre + rayon); i++) tampon.Add(v[i]);
        tampon.Sort();
        return tampon[tampon.Count / 2];
    }

    // Regroupe les images en passages à réparer (élargis de « marge » images de chaque côté)
    static List<(int a, int b)> Segments(List<int> sauts, int images, int marge, bool[] protege)
    {
        var seg = new List<(int a, int b)>();
        foreach (int f in sauts)
        {
            // dans un geste rapide, la zone réparée ne dépasse pas 3 images de chaque côté : le geste reste intact
            int m = marge;
            for (int i = Mathf.Max(0, f - marge); i <= Mathf.Min(images - 1, f + marge); i++) if (protege[i]) { m = Mathf.Min(marge, 3); break; }
            int a = Mathf.Max(4, f - m), b = Mathf.Min(images - 5, f + m);
            if (a > b) continue;
            if (seg.Count > 0 && a <= seg[^1].b + 1) seg[^1] = (seg[^1].a, Mathf.Max(seg[^1].b, b));
            else seg.Add((a, b));
        }
        return seg;
    }

    const float SigmaImages = 2.5f;   // écart type du lissage final (images à 120 i/s) : coupure vers 6 Hz

    // Lissage gaussien de toutes les courbes, échantillonnées à 120 i/s. Les quaternions (…Q.x/y/z/w) sont d'abord rendus
    // continus (q et -q sont la même rotation : un changement de signe ne doit pas être lissé comme un mouvement)
    static void Adoucir(AnimationClip clip)
    {
        const float dt = 1f / Cadence;
        int n = Mathf.FloorToInt(clip.length * Cadence) + 1;
        var liaisons = AnimationUtility.GetCurveBindings(clip);
        var valeurs = new Dictionary<EditorCurveBinding, float[]>();
        foreach (var l in liaisons)
        {
            var c = AnimationUtility.GetEditorCurve(clip, l);
            if (c == null || c.length < 2) continue;
            var v = new float[n];
            for (int f = 0; f < n; f++) v[f] = c.Evaluate(f * dt);
            valeurs[l] = v;
        }
        foreach (var groupe in valeurs.Keys.Where(l => l.propertyName.EndsWith("Q.w")).ToList())
        {
            string base_ = groupe.propertyName.Substring(0, groupe.propertyName.Length - 1);
            var q = new[] { "x", "y", "z", "w" }.Select(s => valeurs.Keys.FirstOrDefault(l => l.path == groupe.path && l.propertyName == base_ + s)).ToArray();
            if (q.Any(l => l.propertyName == null)) continue;
            var a = q.Select(l => valeurs[l]).ToArray();
            for (int f = 1; f < n; f++)
            {
                float dot = 0f; for (int k = 0; k < 4; k++) dot += a[k][f] * a[k][f - 1];
                if (dot < 0f) for (int k = 0; k < 4; k++) a[k][f] = -a[k][f];
            }
        }
        int r = Mathf.CeilToInt(SigmaImages * 3f);
        var poids = new float[r + 1];
        for (int i = 0; i <= r; i++) poids[i] = Mathf.Exp(-0.5f * i * i / (SigmaImages * SigmaImages));
        foreach (var kv in valeurs)
        {
            var v = kv.Value; var cles = new Keyframe[n];
            var s = new float[n];
            for (int f = 0; f < n; f++)
            {
                float somme = 0f, total = 0f;
                for (int i = -r; i <= r; i++)
                {
                    int g = Mathf.Clamp(f + i, 0, n - 1);
                    somme += v[g] * poids[Mathf.Abs(i)]; total += poids[Mathf.Abs(i)];
                }
                s[f] = somme / total;
            }
            for (int f = 0; f < n; f++)
            {
                float pente = (s[Mathf.Min(f + 1, n - 1)] - s[Mathf.Max(f - 1, 0)]) / ((Mathf.Min(f + 1, n - 1) - Mathf.Max(f - 1, 0)) * dt);
                cles[f] = new Keyframe(f * dt, s[f], pente, pente);
            }
            AnimationUtility.SetEditorCurve(clip, kv.Key, new AnimationCurve(cles));
        }
    }

    // Sur chaque passage [a, b], toutes les courbes sont remplacées par une courbe d'Hermite qui raccorde les images a-1 et
    // b+1 avec la vitesse qu'avait le mouvement juste avant et juste après
    static void Reparer(AnimationClip clip, List<(int a, int b)> segments)
    {
        const float dt = 1f / Cadence;
        foreach (var liaison in AnimationUtility.GetCurveBindings(clip))
        {
            var courbe = AnimationUtility.GetEditorCurve(clip, liaison);
            if (courbe == null || courbe.length < 2) continue;
            var cles = new List<Keyframe>(courbe.keys);
            foreach (var (a, b) in segments)
            {
                float t0 = (a - 1) * dt, t1 = (b + 1) * dt;
                float p0 = courbe.Evaluate(t0), p1 = courbe.Evaluate(t1);
                float m0 = (p0 - courbe.Evaluate(t0 - 3 * dt)) / (3 * dt), m1 = (courbe.Evaluate(t1 + 3 * dt) - p1) / (3 * dt);
                float duree = t1 - t0;
                cles.RemoveAll(k => k.time > t0 + dt * 0.25f && k.time < t1 - dt * 0.25f);
                for (int f = a; f <= b; f++)
                {
                    float s = (f * dt - t0) / duree;
                    float h00 = 2 * s * s * s - 3 * s * s + 1, h10 = s * s * s - 2 * s * s + s, h01 = -2 * s * s * s + 3 * s * s, h11 = s * s * s - s * s;
                    float val = h00 * p0 + h10 * duree * m0 + h01 * p1 + h11 * duree * m1;
                    float d00 = 6 * s * s - 6 * s, d10 = 3 * s * s - 4 * s + 1, d01 = -6 * s * s + 6 * s, d11 = 3 * s * s - 2 * s;
                    float pente = (d00 * p0 + d10 * duree * m0 + d01 * p1 + d11 * duree * m1) / duree;
                    cles.Add(new Keyframe(f * dt, val, pente, pente));
                }
            }
            cles.Sort((x, y) => x.time.CompareTo(y.time));
            AnimationUtility.SetEditorCurve(clip, liaison, new AnimationCurve(cles.ToArray()));
        }
    }
}
