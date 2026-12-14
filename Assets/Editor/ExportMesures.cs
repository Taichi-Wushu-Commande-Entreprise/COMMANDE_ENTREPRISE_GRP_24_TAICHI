using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Exporte en CSV les mesures d'un mouvement (une ligne par 1/30 s, du début de la prise jusqu'au rebouclage) pour l'étudier
// avec des chiffres : positions du bassin, des mains et des pieds, rotation du bassin et des épaules, torsion des avant-bras,
// poids et centre de pression des semelles. Le CSV s'ouvre dans un tableur ou en Python (voir docs/REPRODUIRE.md).
//   Unity.exe -batchmode -projectPath <projet> -logFile <log> -executeMethod ExportMesures.Exporter
//             -tcScene Assets/Scenes/Captation/StyleChen2.unity -tcSortie <fichier.csv>
// (sans -nographics ni -quit : l'outil quitte seul ; 0 fini, 2 scène introuvable, 3 délai). Le Play démarre 45 s après le lancement.
[InitializeOnLoad]
public static class ExportMesures
{
    const string Cle = "ExportMesures.Job";

    static Animator animator;
    static ReglagesCaptation reglages;
    static readonly List<string> lignes = new List<string>();
    static float precedent, debutReel;
    static int derniereImage = -1;
    static float prochaineRecherche;

    static ExportMesures() => EditorApplication.update += Tick;

    static string Argument(string nom)
    {
        var a = Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++) if (a[i] == nom) return a[i + 1];
        return null;
    }

    public static void Exporter()
    {
        string chemin = Argument("-tcScene");
        string sortie = Argument("-tcSortie") ?? "Logs/analyse.csv";
        if (string.IsNullOrEmpty(chemin) || !File.Exists(chemin)) { Debug.LogError("[Analyse] -tcScene manquant ou introuvable : " + chemin); EditorApplication.Exit(2); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(sortie)));
        EditorSceneManager.OpenScene(chemin, OpenSceneMode.Single);
        var r = UnityEngine.Object.FindAnyObjectByType<ReglagesCaptation>();
        if (r != null && r.animator != null) r.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        SessionState.SetString(Cle, sortie);
        SessionState.SetBool(Cle + ".attente", true);
        Debug.Log($"[Analyse] Scène {chemin} ouverte, Play dans quelques secondes, export vers {sortie}.");
    }

    static void Tick()
    {
        string sortie = SessionState.GetString(Cle, "");
        if (string.IsNullOrEmpty(sortie)) return;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool(Cle + ".attente", false) && !EditorApplication.isCompiling && !EditorApplication.isUpdating
                && EditorApplication.timeSinceStartup > 45)
            {
                SessionState.SetBool(Cle + ".attente", false);
                EditorApplication.EnterPlaymode();
            }
            return;
        }
        if (debutReel == 0f) debutReel = Time.realtimeSinceStartup;
        if (Time.realtimeSinceStartup - debutReel > 600f) { Fin(sortie, 3, "délai dépassé"); return; }

        if (animator == null)
        {
            if (Time.realtimeSinceStartup < prochaineRecherche) return;
            prochaineRecherche = Time.realtimeSinceStartup + 0.5f;
            reglages = UnityEngine.Object.FindAnyObjectByType<ReglagesCaptation>();
            animator = reglages != null ? reglages.animator : null;
            precedent = 0f;
            if (animator == null) return;
            lignes.Add(Entete());
        }

        Time.captureFramerate = 30;   // 1/30 s de jeu par image, quelle que soit la vitesse de l'ordinateur
        var clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0) return;
        float t = Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f) * clips[0].clip.length;
        bool reboucle = t < precedent - 1f;
        precedent = t;
        if (reboucle && lignes.Count > 1) { Fin(sortie, 0, "rebouclage"); return; }
        if (Time.frameCount == derniereImage) return;
        derniereImage = Time.frameCount;
        lignes.Add(Ligne(t));
    }

    static string Entete() =>
        "t,hx,hy,hz,yawBassin,yawEpaules,mgx,mgy,mgz,mdx,mdy,mdz,pgx,pgy,pgz,pdx,pdy,pdz,torsionG,torsionD,normG,normD,forceG,forceD,copGx,copGy,copDx,copDy,saut";

    static string F(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    static float Lacet(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

    // Torsion (°) de la main autour de l'axe de l'avant-bras, mesurée dans le repère de l'avant-bras
    static float Torsion(Transform avantBras, Transform main)
    {
        if (avantBras == null || main == null) return 0f;
        Vector3 axe = avantBras.InverseTransformDirection(main.position - avantBras.position).normalized;
        Quaternion q = Quaternion.Inverse(avantBras.rotation) * main.rotation;
        float s = Vector3.Dot(new Vector3(q.x, q.y, q.z), axe);
        return 2f * Mathf.Atan2(s, q.w) * Mathf.Rad2Deg;
    }

    static string Ligne(float t)
    {
        Transform Os(HumanBodyBones b) => animator.GetBoneTransform(b);
        var sb = new StringBuilder();
        void Ajouter(string v) { if (sb.Length > 0) sb.Append(','); sb.Append(v); }
        void Pos(Vector3 p) { Ajouter(F(p.x)); Ajouter(F(p.y)); Ajouter(F(p.z)); }

        Ajouter(F(t));
        Pos(Os(HumanBodyBones.Hips).position);
        Ajouter(F(Lacet(Vector3.Cross(Vector3.up, Os(HumanBodyBones.RightUpperLeg).position - Os(HumanBodyBones.LeftUpperLeg).position))));
        Ajouter(F(Lacet(Vector3.Cross(Vector3.up, Os(HumanBodyBones.RightUpperArm).position - Os(HumanBodyBones.LeftUpperArm).position))));
        Pos(Os(HumanBodyBones.LeftHand).position); Pos(Os(HumanBodyBones.RightHand).position);
        Pos(Os(HumanBodyBones.LeftFoot).position); Pos(Os(HumanBodyBones.RightFoot).position);
        Ajouter(F(Torsion(Os(HumanBodyBones.LeftLowerArm), Os(HumanBodyBones.LeftHand))));
        Ajouter(F(Torsion(Os(HumanBodyBones.RightLowerArm), Os(HumanBodyBones.RightHand))));

        var s = reglages != null ? reglages.semelles : null;
        if (s != null)
        {
            Ajouter(F(s.LeftNorm)); Ajouter(F(s.RightNorm)); Ajouter(F(s.LeftForceN)); Ajouter(F(s.RightForceN));
            Ajouter(F(s.HasCOP ? s.LeftCOP.x : 0f)); Ajouter(F(s.HasCOP ? s.LeftCOP.y : 0f));
            Ajouter(F(s.HasCOP ? s.RightCOP.x : 0f)); Ajouter(F(s.HasCOP ? s.RightCOP.y : 0f));
            Ajouter(F(s.MocapJumpLanding));
        }
        else for (int i = 0; i < 9; i++) Ajouter("0");
        return sb.ToString();
    }

    static void Fin(string sortie, int code, string raison)
    {
        File.WriteAllLines(sortie, lignes);
        SessionState.EraseString(Cle);
        Time.captureFramerate = 0;
        Debug.Log($"[Analyse] Fin ({raison}) : {lignes.Count - 1} lignes dans {sortie}.");
        EditorApplication.Exit(code);
    }
}
