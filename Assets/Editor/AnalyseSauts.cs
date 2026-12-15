using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;

// TROUVER LES SAUTS D'UNE CAPTURE (outil de réglage, Unity en ligne de commande).
// Lit l'animation d'origine des personnages d'une scène (sans aucun script de correction), image par image à 120 i/s,
// et écrit la position de chaque articulation utile dans un CSV : un saut (main ou bras qui « se téléporte ») se voit
// ensuite comme un pic d'accélération sur une courbe.
//   Unity.exe -batchmode -projectPath ... -executeMethod AnalyseSauts.Exporter -tcScene Assets/Scenes/Captation/X.unity -tcSortie fichier.csv -quit
public static class AnalyseSauts
{
    static readonly HumanBodyBones[] Os =
    {
        HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
        HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder,
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal,
        HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal,
        HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftIndexIntermediate,
        HumanBodyBones.RightThumbProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightLittleProximal, HumanBodyBones.RightIndexIntermediate,
    };

    static string Argument(string nom)
    {
        var a = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++) if (a[i] == nom) return a[i + 1];
        return null;
    }

    public static void Exporter()
    {
        string scene = Argument("-tcScene"), sortie = Argument("-tcSortie") ?? "Logs/sauts.csv";
        float cadence = float.Parse(Argument("-tcFps") ?? "120", CultureInfo.InvariantCulture);
        EditorSceneManager.OpenScene(scene);
        var reglages = Object.FindAnyObjectByType<ReglagesCaptation>();
        var anims = new[] { reglages.animator, reglages.partenaire };
        var noms = new[] { "principal", "partenaire" };
        var clips = new AnimationClip[2];
        for (int k = 0; k < 2; k++) clips[k] = anims[k].runtimeAnimatorController.animationClips[0];
        float duree = Mathf.Min(clips[0].length, clips[1].length);

        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("t");
        for (int k = 0; k < 2; k++) foreach (var o in Os) sb.Append($",{noms[k]}_{o}_x,{noms[k]}_{o}_y,{noms[k]}_{o}_z,{noms[k]}_{o}_qx,{noms[k]}_{o}_qy,{noms[k]}_{o}_qz,{noms[k]}_{o}_qw");
        sb.AppendLine();

        // -tcJoueur 1 : lecture comme en Play (PlayableGraph, données d'exécution du clip) au lieu des courbes de l'éditeur
        bool joueur = Argument("-tcJoueur") == "1";
        var graphes = new UnityEngine.Playables.PlayableGraph[2];
        var lecteurs = new UnityEngine.Animations.AnimationClipPlayable[2];
        if (joueur)
            for (int k = 0; k < 2; k++)
            {
                graphes[k] = UnityEngine.Playables.PlayableGraph.Create("analyse" + k);
                graphes[k].SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
                var sortieA = UnityEngine.Animations.AnimationPlayableOutput.Create(graphes[k], "s", anims[k]);
                lecteurs[k] = UnityEngine.Animations.AnimationClipPlayable.Create(graphes[k], clips[k]);
                lecteurs[k].SetApplyFootIK(false);
                sortieA.SetSourcePlayable(lecteurs[k]);
            }
        if (!joueur) AnimationMode.StartAnimationMode();
        try
        {
            int n = Mathf.FloorToInt(duree * cadence);
            for (int f = 0; f <= n; f++)
            {
                float t = f / cadence;
                if (!joueur) AnimationMode.BeginSampling();
                if (joueur) for (int k = 0; k < 2; k++) { lecteurs[k].SetTime(t); graphes[k].Evaluate(0f); }
                else for (int k = 0; k < 2; k++) AnimationMode.SampleAnimationClip(anims[k].gameObject, clips[k], t);
                if (!joueur) AnimationMode.EndSampling();
                sb.Append(t.ToString("0.0000", ci));
                for (int k = 0; k < 2; k++)
                    foreach (var o in Os)
                    {
                        var tr = anims[k].GetBoneTransform(o);
                        Vector3 p = tr != null ? tr.position : Vector3.zero;
                        Quaternion q = tr != null ? tr.rotation : Quaternion.identity;   // orientation : un poignet qui se retourne ne bouge pas, il tourne
                        sb.Append(',').Append(p.x.ToString("0.00000", ci)).Append(',').Append(p.y.ToString("0.00000", ci)).Append(',').Append(p.z.ToString("0.00000", ci));
                        sb.Append(',').Append(q.x.ToString("0.00000", ci)).Append(',').Append(q.y.ToString("0.00000", ci)).Append(',').Append(q.z.ToString("0.00000", ci)).Append(',').Append(q.w.ToString("0.00000", ci));
                    }
                sb.AppendLine();
            }
        }
        finally { if (joueur) foreach (var g in graphes) g.Destroy(); else AnimationMode.StopAnimationMode(); }
        File.WriteAllText(sortie, sb.ToString());
        Debug.Log($"[AnalyseSauts] {scene} : {clips[0].name} / {clips[1].name}, {duree:0.00} s à {cadence} i/s -> {sortie}");
    }
}
