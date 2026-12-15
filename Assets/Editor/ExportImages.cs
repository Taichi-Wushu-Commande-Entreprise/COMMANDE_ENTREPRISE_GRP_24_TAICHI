using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Automatisation sans interface : Unity lancé en ligne de commande (éditeur fermé), pour qu'on puisse
// modifier une scène, la lancer et en relire des captures sans ouvrir Unity.
//
// Captures d'une scène (le Play tourne, une image est prise quand le mouvement passe aux temps demandés) :
//   Unity.exe -batchmode -projectPath <projet> -logFile <log> -executeMethod ExportImages.Capturer
//             -tcScene Assets/Scenes/Captation/Banlanchui2.unity -tcTemps 6,9,12 -tcSortie <dossier>
//   (sans -nographics : il faut la carte graphique pour dessiner ; sans -quit : l'outil quitte quand il a fini)
// Autres outils (pas de Play) : -executeMethod AvatarSophie.Auto avec -quit.
[InitializeOnLoad]
public static class ExportImages
{
    const string Cle = "ExportImages.Job";

    [Serializable]
    class Job { public string scene, sortie; public float[] temps; public int largeur = 1280, hauteur = 720, indice; public float delai = 150f;
        public bool video, jpg; public float debut, fin; public int fps = 12; }

    static float precedent;
    static int images;
    static float prochaineRecherche;
    static Animator animator;

    static ExportImages() => EditorApplication.update += Tick;

    static string Argument(string nom)
    {
        var a = Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++) if (a[i] == nom) return a[i + 1];
        return null;
    }

    public static void Capturer()
    {
        string chemin = Argument("-tcScene");
        string sortie = Argument("-tcSortie") ?? "Logs/Captures";
        string temps = Argument("-tcTemps") ?? "2,5,8";
        if (string.IsNullOrEmpty(chemin) || !File.Exists(chemin)) { Debug.LogError("[Export] -tcScene manquant ou introuvable : " + chemin); EditorApplication.Exit(2); return; }

        var job = new Job { scene = chemin, sortie = sortie };
        var liste = temps.Split(',');
        job.temps = new float[liste.Length];
        for (int i = 0; i < liste.Length; i++) job.temps[i] = float.Parse(liste[i], System.Globalization.CultureInfo.InvariantCulture);
        Array.Sort(job.temps);
        Directory.CreateDirectory(sortie);

        EditorSceneManager.OpenScene(chemin, OpenSceneMode.Single);
        Interrupteurs();
        // Sans fenêtre, le personnage n'est affiché qu'au moment des captures : avec le réglage d'origine de l'Animator
        // (« Cull Update Transforms ») il ne serait pas animé entre deux images. Réglage de test, la scène n'est pas enregistrée.
        var reglages = UnityEngine.Object.FindAnyObjectByType<ReglagesCaptation>();
        if (reglages != null && reglages.animator != null) reglages.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        SessionState.SetString(Cle, JsonUtility.ToJson(job));
        SessionState.SetFloat(Cle + ".debut", -1f);
        // Le Play ne démarre pas tout de suite : au lancement, l'éditeur fait encore des tâches (indexation...) qui
        // rechargent les scripts, et un rechargement pendant le Play casserait les features (champs perdus, NullReference).
        SessionState.SetBool(Cle + ".attente", true);
        Debug.Log($"[Export] Scène {chemin} ouverte, Play dans quelques secondes, captures à {temps} s.");
    }

    // Vidéo : une image à chaque pas de temps fixe (Time.captureFramerate) entre deux instants du mouvement, enregistrées en PNG
    //   -executeMethod ExportImages.Filmer -tcScene <scène> -tcDebut 24 -tcFin 32 -tcFps 12 -tcSortie <dossier>
    // Le temps du jeu avance de 1/fps s par image quelle que soit la vitesse de l'ordinateur : la vidéo est régulière.
    public static void Filmer()
    {
        string chemin = Argument("-tcScene");
        if (string.IsNullOrEmpty(chemin) || !File.Exists(chemin)) { Debug.LogError("[Export] -tcScene manquant ou introuvable : " + chemin); EditorApplication.Exit(2); return; }
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var job = new Job
        {
            scene = chemin, sortie = Argument("-tcSortie") ?? "Logs/Video", video = true,
            debut = float.Parse(Argument("-tcDebut") ?? "0", ci), fin = float.Parse(Argument("-tcFin") ?? "10", ci),
            fps = int.Parse(Argument("-tcFps") ?? "12", ci), largeur = 960, hauteur = 540, delai = 400f, temps = new float[0],
        };
        job.jpg = Argument("-tcJpg") == "1";
        if (Argument("-tcLargeur") != null) { job.largeur = int.Parse(Argument("-tcLargeur"), ci); job.hauteur = job.largeur * 9 / 16; }
        Directory.CreateDirectory(job.sortie);
        images = 0;
        Preparer(job);
    }

    static void Preparer(Job job)
    {
        EditorSceneManager.OpenScene(job.scene, OpenSceneMode.Single);
        Interrupteurs();
        var reglages = UnityEngine.Object.FindAnyObjectByType<ReglagesCaptation>();
        if (reglages != null && reglages.animator != null) reglages.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        SessionState.SetString(Cle, JsonUtility.ToJson(job));
        SessionState.SetFloat(Cle + ".debut", -1f);
        SessionState.SetBool(Cle + ".attente", true);
        Debug.Log($"[Export] Scène {job.scene} ouverte, Play dans quelques secondes.");
    }

    // Coche / décoche des features pour cette exécution seulement (la scène n'est pas enregistrée) :
    //   -tcActiver Vue_Double,Taille_Dantian      -tcDesactiver Fil_De_Soie
    // Sert à tester « toutes les features allumées » ou « feature décochée : rien ne doit rester ».
    // Angle de la caméra pour cette exécution :  -tcCamera 90,10,2.5   (angle horizontal °, angle vertical °, distance m)
    static void Interrupteurs()
    {
        string camera = Argument("-tcCamera");
        if (!string.IsNullOrEmpty(camera))
        {
            var cam = UnityEngine.Object.FindAnyObjectByType<CameraSuivi>();
            var v = camera.Split(',');
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (cam != null && v.Length >= 2)
            {
                cam.angleHorizontal = float.Parse(v[0], ci);
                cam.angleVertical = float.Parse(v[1], ci);
                if (v.Length >= 3) cam.distance = float.Parse(v[2], ci);
                Debug.Log($"[Export] Caméra : {camera}.");
            }
            else Debug.LogWarning("[Export] -tcCamera : caméra introuvable ou valeurs incomplètes.");
        }
        foreach (var (argument, etat) in new[] { ("-tcActiver", true), ("-tcDesactiver", false) })
        {
            string liste = Argument(argument);
            if (string.IsNullOrEmpty(liste)) continue;
            var racine = GameObject.Find("Features");
            foreach (var nom in liste.Split(','))
            {
                var f = racine != null ? racine.transform.Find(nom.Trim()) : null;
                if (f == null) Debug.LogWarning($"[Export] Feature « {nom.Trim()} » introuvable sous Features.");
                else { f.gameObject.SetActive(etat); Debug.Log($"[Export] Feature {nom.Trim()} {(etat ? "cochée" : "décochée")} pour cette exécution."); }
            }
        }
    }

    static void Tick()
    {
        string json = SessionState.GetString(Cle, "");
        if (string.IsNullOrEmpty(json)) return;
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
        var job = JsonUtility.FromJson<Job>(json);

        float debut = SessionState.GetFloat(Cle + ".debut", -1f);
        if (debut < 0f) { debut = Time.realtimeSinceStartup; SessionState.SetFloat(Cle + ".debut", debut); }
        if (Time.realtimeSinceStartup - debut > job.delai) { Terminer(job, 3, "délai dépassé"); return; }

        if (animator == null)
        {
            if (Time.realtimeSinceStartup < prochaineRecherche) return;
            prochaineRecherche = Time.realtimeSinceStartup + 0.5f;
            var reglages = UnityEngine.Object.FindAnyObjectByType<ReglagesCaptation>();
            animator = reglages != null ? reglages.animator : null;
            precedent = 0f;
            if (animator == null) return;
        }

        var clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0) return;
        float t = Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f) * clips[0].clip.length;
        bool reboucle = t < precedent - 1f;
        precedent = t;

        if (job.video)
        {
            if (Time.captureFramerate != job.fps) Time.captureFramerate = job.fps;
            if (t >= job.debut && t <= job.fin && !reboucle) { Capture(job, t, $"frame_{images++:00000}" + (job.jpg ? ".jpg" : ".png")); NoterOs(job, t); }
            if (t > job.fin || (reboucle && images > 0)) Terminer(job, 0, $"{images} images");
            return;
        }

        if (job.indice < job.temps.Length && !reboucle && t >= job.temps[job.indice])
        {
            Capture(job, t);
            job.indice++;
            SessionState.SetString(Cle, JsonUtility.ToJson(job));
        }
        if (job.indice >= job.temps.Length) Terminer(job, 0, "terminé");
        else if (reboucle) Terminer(job, 4, "le mouvement a rebouclé avant le dernier temps demandé");
    }

    static void Capture(Job job, float t, string fichier = null)
    {
        var cam = Camera.main;
        if (cam == null) foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>()) if (c.enabled) { cam = c; break; }
        if (cam == null) { Debug.LogError("[Export] Aucune caméra."); return; }

        var rt = new RenderTexture(job.largeur, job.hauteur, 24) { antiAliasing = 4 };
        var ancienne = cam.targetTexture;
        // Caméra principale, puis celle de la feature Vue_Double si elle est cochée (écran partagé : chaque caméra
        // dessine sa moitié de l'image grâce à son « Viewport Rect »)
        var autres = new System.Collections.Generic.List<Camera>();
        foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>())
            if (c != cam && c.enabled && c.GetComponentInParent<VueDouble>() != null) autres.Add(c);
        autres.Sort((a, b) => a.depth.CompareTo(b.depth));
        cam.targetTexture = rt;
        cam.Render();
        // La carte de pression est dessinée par OnGUI, que le rendu d'une caméra ne contient pas : on l'ajoute à l'image
        foreach (var carte in UnityEngine.Object.FindObjectsByType<CartePressionPieds>()) carte.DessinerDans(rt);
        foreach (var c in autres) { c.targetTexture = rt; c.Render(); c.targetTexture = null; }
        RenderTexture.active = rt;
        var tex = new Texture2D(job.largeur, job.hauteur, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, job.largeur, job.hauteur), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = ancienne;
        string nom = fichier != null ? $"{job.sortie}/{fichier}" : $"{job.sortie}/{Path.GetFileNameWithoutExtension(job.scene)}_{t:000.0}s.png".Replace(',', '.');
        File.WriteAllBytes(nom, job.jpg ? tex.EncodeToJPG(95) : tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        rt.Release();
        if (fichier == null) Debug.Log("[Export] Capture : " + nom);
    }

    // Avec la vidéo : orientation finale (après toutes les corrections, contact des mains compris) des bras des personnages,
    // une ligne par image dans <sortie>/os.csv, pour mesurer une rotation brusque que l'œil voit mais pas l'image fixe
    static readonly HumanBodyBones[] OsNotes = { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand };
    static void NoterOs(Job job, float t)
    {
        var reglages = UnityEngine.Object.FindAnyObjectByType<ReglagesCaptation>();
        if (reglages == null) return;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var anims = new[] { reglages.animator, reglages.partenaire };
        string chemin = $"{job.sortie}/os.csv";
        var sb = new System.Text.StringBuilder();
        if (!File.Exists(chemin))
        {
            sb.Append("t");
            for (int k = 0; k < 2; k++) if (anims[k] != null) foreach (var o in OsNotes) foreach (var c in "xyzw") sb.Append($",{(k == 0 ? "principal" : "partenaire")}_{o}_q{c}");
            sb.AppendLine();
        }
        sb.Append(t.ToString("0.0000", ci));
        for (int k = 0; k < 2; k++)
            if (anims[k] != null)
                foreach (var o in OsNotes)
                {
                    var tr = anims[k].GetBoneTransform(o); var q = tr != null ? tr.rotation : Quaternion.identity;
                    sb.Append(',').Append(q.x.ToString("0.00000", ci)).Append(',').Append(q.y.ToString("0.00000", ci)).Append(',').Append(q.z.ToString("0.00000", ci)).Append(',').Append(q.w.ToString("0.00000", ci));
                }
        sb.AppendLine();
        File.AppendAllText(chemin, sb.ToString());
    }

    static void Terminer(Job job, int code, string raison)
    {
        SessionState.EraseString(Cle);
        Time.captureFramerate = 0;
        Debug.Log($"[Export] Fin ({raison}).");
        EditorApplication.Exit(code);
    }
}
