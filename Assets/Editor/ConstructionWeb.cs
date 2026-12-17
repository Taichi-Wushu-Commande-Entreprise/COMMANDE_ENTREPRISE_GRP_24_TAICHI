using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// VERSION NAVIGATEUR (WebGL) des scènes de mouvements, pour un site où l'on tourne la caméra autour du personnage.
//
// Menu « Tai Chi > Version navigateur (WebGL) » : une fenêtre où l'on coche les scènes à mettre sur le site ; le choix est retenu dans ProjectSettings/SiteWeb.json (partagé avec
// l'équipe par la gestion de versions). Sans interface, avec le choix retenu :
//   Unity.exe -batchmode -quit -projectPath <projet> -buildTarget WebGL -executeMethod ConstructionWeb.Construire
// Résultat : le site dans Builds/Web, et le zip prêt à envoyer sur itch.io dans Builds/TaiChi_Web_itchio.zip (index.html à la
// racine, chemins avec « / » : un zip fait par Windows avec des « \ » donne une page grise sur itch.io).
// À la fin, le projet repasse sur la plateforme qu'il avait avant (Windows en général).
// Pendant la compilation, les fichiers de données (.txt, .csv de StreamingAssets) sont copiés dans
// Assets/Resources/DonneesWeb, où la version navigateur les lit (voir DonneesFichiers) ; la copie est supprimée à la fin.
// Réglages pour itch.io : compression Gzip avec « decompression fallback » (le site ne déclare pas la compression).
// La page index.html est ensuite modifiée pour que le site remplisse sa fenêtre, ou le cadre (iframe) d'une page qui
// l'intègre, quelle que soit sa taille (la page Unity par défaut a une taille fixe de 960 x 600 et un bandeau Unity).
public static class ConstructionWeb
{
    const string Sortie = "Builds/Web";
    const string Zip = "Builds/TaiChi_Web_itchio.zip";
    const string Ressources = "Assets/Resources";
    const string Copie = Ressources + "/" + DonneesFichiers.DossierWeb;

    public const string Scenes = "Assets/Scenes/Captation";
    public const string SceneArrivee = "Banlanchui2";
    const string FichierReglages = "ProjectSettings/SiteWeb.json";
    /// <summary>Effets retirés du site (désactivés, absents des menus) ; ils restent dans Unity.</summary>
    public static readonly string[] EffetsRetires = { "Fleuve_Energie", "Machine_Soie" };
    /// <summary>Effets toujours affichés sur le site, absents du menu des effets.</summary>
    public static readonly string[] EffetsCaches = { "Pieds_Fixes" };

    /// <summary>Choix retenu pour le site (scènes, gestes de synchronisation).</summary>
    [System.Serializable]
    public class ReglagesSite
    {
        public List<string> scenes = new List<string>();   // noms des scènes cochées (sans dossier ni extension)
        public bool sauterSynchro = true;                  // le site commence chaque mouvement après les gestes de synchronisation
    }

    public static ReglagesSite LireReglages()
    {
        if (File.Exists(FichierReglages))
        {
            var r = JsonUtility.FromJson<ReglagesSite>(File.ReadAllText(FichierReglages));
            if (r != null) return r;
        }
        // Pas encore de choix : celui de l'équipe (2026-12-07), la version « 2 » quand elle existe, sauf Duo_SiZhengShou
        // (les deux versions) ; les mouvements sans « 2 » sont gardés tels quels.
        return new ReglagesSite { scenes = ToutesLesScenes().Where(GarderParDefaut).Select(Path.GetFileNameWithoutExtension).ToList() };
    }

    public static void EcrireReglages(ReglagesSite r) => File.WriteAllText(FichierReglages, JsonUtility.ToJson(r, true));

    public static string[] ToutesLesScenes() =>
        Directory.GetFiles(Scenes, "*.unity").Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray();

    [MenuItem("Tai Chi/Version navigateur (WebGL)")]
    static void Menu() => FenetreSiteWeb.Ouvrir();

    public static void Construire()
    {
        bool ressourcesExistaient = AssetDatabase.IsValidFolder(Ressources);
        var cibleAvant = EditorUserBuildSettings.activeBuildTarget;
        var groupeAvant = EditorUserBuildSettings.selectedBuildTargetGroup;
        if (Application.isBatchMode && cibleAvant == BuildTarget.WebGL) { cibleAvant = BuildTarget.StandaloneWindows64; groupeAvant = BuildTargetGroup.Standalone; }
        int code = 1;
        RemettreDonneesHorsSite();   // au cas où une compilation précédente aurait été interrompue
        try
        {
            int ecartees = MettreDeCoteDonneesHorsSite();
            Debug.Log($"[Web] {ecartees} fichier(s) d'essai hors de DonneesPro mis de côté (pas sur le site).");
            var reglages = LireReglages();
            int n = CopierDonnees(reglages.sauterSynchro);
            Debug.Log($"[Web] {n} fichier(s) de données copiés dans {Copie}.");

            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            // Pas d'écran « Made with Unity » au chargement (permis depuis Unity 6, y compris en licence Personal)
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;

            // Les scènes cochées, Banlanchui2 en premier (scène d'arrivée) ; le menu « Mouvement » permet de passer aux autres
            var scenes = ToutesLesScenes().Where(p => reglages.scenes.Contains(Path.GetFileNameWithoutExtension(p)))
                .OrderBy(p => Path.GetFileNameWithoutExtension(p) == SceneArrivee ? 0 : 1).ThenBy(p => p).ToArray();
            if (scenes.Length == 0) throw new System.Exception("Aucune scène cochée pour le site (Tai Chi > Version navigateur).");
            Debug.Log("[Web] Scènes : " + string.Join(", ", scenes.Select(Path.GetFileNameWithoutExtension)) +
                      " ; début : gestes de synchro sautés ; effets retirés : " + string.Join(", ", EffetsRetires));

            // Qualité « PC » pour le navigateur (la « Mobile » rendait à 80 % de la résolution, ombres 1024 sans adoucissement)
            DefinirQualiteWebGL("PC");

            var rapport = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes, locationPathName = Sortie, target = BuildTarget.WebGL, options = BuildOptions.None,
            });
            var s = rapport.summary;
            Debug.Log($"[Web] Résultat : {s.result} ; {s.totalErrors} erreur(s) ; taille {s.totalSize / 1e6:F1} Mo ; durée {s.totalTime}.");
            if (Directory.Exists(Sortie))
                foreach (var f in Directory.GetFiles(Sortie, "*", SearchOption.AllDirectories).OrderByDescending(f => new FileInfo(f).Length).Take(8))
                    Debug.Log($"[Web]   {f.Replace('\\', '/')} : {new FileInfo(f).Length / 1e6:F1} Mo");
            code = s.result == BuildResult.Succeeded ? 0 : 1;
            if (code == 0) { PleinCadre(); Zipper(); }
        }
        finally
        {
            RemettreDonneesHorsSite();
            AssetDatabase.DeleteAsset(Copie);
            if (!ressourcesExistaient && AssetDatabase.IsValidFolder(Ressources) && !Directory.EnumerateFileSystemEntries(Ressources).Any())
                AssetDatabase.DeleteAsset(Ressources);
            AssetDatabase.Refresh();
            // Retour à la plateforme d'avant (sinon le projet reste en WebGL : rendu et réglages différents à l'ouverture suivante)
            if (EditorUserBuildSettings.activeBuildTarget != cibleAvant)
            {
                Debug.Log($"[Web] Retour à la plateforme {cibleAvant}.");
                EditorUserBuildSettings.SwitchActiveBuildTarget(groupeAvant, cibleAvant);
            }
        }
        if (!Application.isBatchMode)
        {
            if (code == 0) { EditorUtility.RevealInFinder(Zip); EditorUtility.DisplayDialog("Version navigateur", $"Terminé. Zip à envoyer sur itch.io :\n{Path.GetFullPath(Zip)}", "OK"); }
            else EditorUtility.DisplayDialog("Version navigateur", "La compilation a échoué : voir la Console.", "OK");
        }
        // Quitter seulement après le nettoyage (EditorApplication.Exit arrête Unity sur-le-champ, sans finir le « finally »)
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    // Le site remplit sa fenêtre ou son cadre : le script de la page Unity impose 960 x 600, d'où les « !important »
    static void PleinCadre()
    {
        string page = Path.Combine(Sortie, "index.html");
        string html = File.ReadAllText(page);
        if (html.Contains("tc-plein-cadre")) return;
        const string css =
            "    <style id=\"tc-plein-cadre\">\n" +
            "      html, body { margin: 0; width: 100%; height: 100%; overflow: hidden; background: #000; }\n" +
            "      #unity-container.unity-desktop, #unity-container.unity-mobile { position: absolute; left: 0; top: 0; width: 100%; height: 100%; transform: none; }\n" +
            "      #unity-fullscreen-container { width: 100% !important; height: 100% !important; }\n" +
            "      #unity-canvas { width: 100% !important; height: 100% !important; display: block; }\n" +
            "      #unity-footer { display: none; }\n" +
            "      #unity-logo { display: none; }\n" +
            "    </style>\n";
        int i = html.IndexOf("</head>");
        if (i < 0) { Debug.LogWarning("[Web] index.html sans </head> : page laissée en taille fixe."); return; }
        File.WriteAllText(page, html.Insert(i, css));
        html = File.ReadAllText(page).Replace("<title>Unity Web Player | My project (1)</title>", "<title>Tai Chi : mouvements en 3D</title>");
        File.WriteAllText(page, html);
        Debug.Log("[Web] index.html : le site remplit sa fenêtre ou son cadre.");
    }

    // Zip pour itch.io : contenu de Builds/Web, index.html à la racine, séparateurs « / »
    static void Zipper()
    {
        if (File.Exists(Zip)) File.Delete(Zip);
        using (var archive = System.IO.Compression.ZipFile.Open(Zip, System.IO.Compression.ZipArchiveMode.Create))
            foreach (var f in Directory.GetFiles(Sortie, "*", SearchOption.AllDirectories))
            {
                string nom = Path.GetRelativePath(Sortie, f).Replace('\\', '/');
                var entree = archive.CreateEntry(nom, System.IO.Compression.CompressionLevel.Optimal);
                using (var dest = entree.Open()) using (var src = File.OpenRead(f)) src.CopyTo(dest);
            }
        Debug.Log($"[Web] Zip pour itch.io : {Path.GetFullPath(Zip)} ({new FileInfo(Zip).Length / 1e6:F1} Mo).");
    }

    static bool GarderParDefaut(string chemin)
    {
        string nom = Path.GetFileNameWithoutExtension(chemin);
        if (nom == "Duo_SiZhengShou") return true;
        // Une version « 1 » est retirée si la version « 2 » existe (Banlanchui / Banlanchui2, StyleYang24 / StyleYang24_2...)
        string dossier = Path.GetDirectoryName(chemin);
        bool aUneVersion2 = File.Exists(Path.Combine(dossier, nom + "2.unity")) || File.Exists(Path.Combine(dossier, nom + "_2.unity"));
        return !aUneVersion2;
    }

    // Niveau de qualité utilisé par défaut dans le navigateur (Project Settings > Quality, colonne WebGL)
    static void DefinirQualiteWebGL(string nomNiveau)
    {
        var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset").FirstOrDefault();
        if (asset == null) return;
        var so = new SerializedObject(asset);
        var niveaux = so.FindProperty("m_QualitySettings");
        int index = -1;
        for (int i = 0; i < niveaux.arraySize; i++)
            if (niveaux.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue == nomNiveau) index = i;
        var parPlateforme = so.FindProperty("m_PerPlatformDefaultQuality");
        if (index < 0 || parPlateforme == null) { Debug.LogWarning($"[Web] Niveau de qualité « {nomNiveau} » introuvable."); return; }
        for (int i = 0; i < parPlateforme.arraySize; i++)
        {
            var e = parPlateforme.GetArrayElementAtIndex(i);
            if (e.FindPropertyRelative("first").stringValue == "WebGL") e.FindPropertyRelative("second").intValue = index;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        Debug.Log($"[Web] Qualité du navigateur : {nomNiveau} (niveau {index}).");
    }

    // Données d'essai (MarcoTest, Théo, anciennes séances) à la racine de StreamingAssets : le site ne les utilise pas (ses
    // scènes lisent DonneesPro). Unity copie tout StreamingAssets dans la version navigateur : on les sort du dossier le temps
    // de la compilation (avec leur .meta, pour garder leurs identifiants), dans un dossier du projet hors de Assets.
    const string StreamingAssets = "Assets/StreamingAssets";
    const string HorsSite = "HorsSite_StreamingAssets";

    static int MettreDeCoteDonneesHorsSite()
    {
        int n = 0;
        foreach (var f in Directory.GetFiles(StreamingAssets, "*", SearchOption.TopDirectoryOnly))
        {
            if (f.EndsWith(".meta") && Directory.Exists(f.Substring(0, f.Length - 5))) continue;   // .meta d'un dossier (DonneesPro) : reste
            Directory.CreateDirectory(HorsSite);
            File.Move(f, Path.Combine(HorsSite, Path.GetFileName(f)));
            if (!f.EndsWith(".meta")) n++;
        }
        AssetDatabase.Refresh();
        return n;
    }

    static void RemettreDonneesHorsSite()
    {
        if (!Directory.Exists(HorsSite)) return;
        foreach (var f in Directory.GetFiles(HorsSite))
        {
            string cible = Path.Combine(StreamingAssets, Path.GetFileName(f));
            if (!File.Exists(cible)) File.Move(f, cible);
        }
        if (!Directory.EnumerateFileSystemEntries(HorsSite).Any()) Directory.Delete(HorsSite);
        else Debug.LogWarning($"[Web] Des fichiers sont restés dans {HorsSite} (déjà présents dans StreamingAssets) : à vérifier.");
        AssetDatabase.Refresh();
    }

    static int CopierDonnees(bool sauterSynchro)
    {
        // Options lues par la version navigateur (ControlesLecture)
        Directory.CreateDirectory(Copie);
        // Site (demande du client, 15/12) : synchro toujours sautée (plus de bouton « Début »), flèches d'énergie et roue à soie
        // retirées du site (gardées dans Unity), pieds fixes toujours actifs et absents du menu des effets
        File.WriteAllText(Path.Combine(Copie, "options_site.txt"),
            "sauter_synchro;1\n" + "retirer;" + string.Join(",", EffetsRetires) + "\n" + "cacher;" + string.Join(",", EffetsCaches) + "\n");
        string source = "Assets/StreamingAssets";
        int n = 0;
        foreach (var f in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext != ".txt" && ext != ".csv") continue;
            string relatif = Path.GetRelativePath(source, f);
            string cible = Path.Combine(Copie, relatif);
            Directory.CreateDirectory(Path.GetDirectoryName(cible));
            File.Copy(f, cible, true);
            n++;
        }
        AssetDatabase.Refresh();
        return n;
    }
}

// Fenêtre « Tai Chi > Version navigateur (WebGL) » : choix des scènes et de l'option de début, puis compilation.
// Chaque clic est enregistré tout de suite dans ProjectSettings/SiteWeb.json.
public class FenetreSiteWeb : EditorWindow
{
    ConstructionWeb.ReglagesSite reglages;
    string[] scenes;
    Vector2 defilement;

    public static void Ouvrir()
    {
        var f = GetWindow<FenetreSiteWeb>(true, "Version navigateur (site)");
        f.minSize = new Vector2(420f, 520f);
    }

    void OnEnable() { reglages = ConstructionWeb.LireReglages(); scenes = ConstructionWeb.ToutesLesScenes(); }

    void OnGUI()
    {
        EditorGUILayout.HelpBox("Coche les mouvements à mettre sur le site. " + ConstructionWeb.SceneArrivee +
            " est la scène d'arrivée si elle est cochée. Le choix est retenu pour la prochaine fois (et pour toute l'équipe).", MessageType.None);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Tout cocher")) { reglages.scenes = scenes.Select(Path.GetFileNameWithoutExtension).ToList(); Enregistrer(); }
        if (GUILayout.Button("Tout décocher")) { reglages.scenes.Clear(); Enregistrer(); }
        if (GUILayout.Button("Rafraîchir la liste")) OnEnable();
        EditorGUILayout.EndHorizontal();

        defilement = EditorGUILayout.BeginScrollView(defilement, GUILayout.ExpandHeight(true));
        foreach (var chemin in scenes)
        {
            string nom = Path.GetFileNameWithoutExtension(chemin);
            bool avant = reglages.scenes.Contains(nom);
            bool apres = EditorGUILayout.ToggleLeft(nom, avant);
            if (apres == avant) continue;
            if (apres) reglages.scenes.Add(nom); else reglages.scenes.Remove(nom);
            Enregistrer();
        }
        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Sur le site, chaque mouvement commence après les gestes de synchronisation (tours de poignet et saut " +
            "du début ; fin trouvée seule ou réglée par scène : champ « Fin Synchro » de REGLAGES_CAPTATION). Effets retirés du site : " +
            string.Join(", ", ConstructionWeb.EffetsRetires) + ". Toujours affichés, hors menu : " + string.Join(", ", ConstructionWeb.EffetsCaches) + ".",
            EditorStyles.wordWrappedMiniLabel);

        EditorGUILayout.Space();
        int n = reglages.scenes.Count(s => scenes.Any(c => Path.GetFileNameWithoutExtension(c) == s));
        EditorGUILayout.HelpBox("La compilation prend plusieurs minutes. Le projet passe sur WebGL le temps de la faire, puis revient sur sa " +
            "plateforme actuelle. Résultat : le zip à envoyer sur itch.io, Builds/TaiChi_Web_itchio.zip.", MessageType.Info);
        using (new EditorGUI.DisabledScope(n == 0))
            if (GUILayout.Button($"Construire le site ({n} scène{(n > 1 ? "s" : "")})", GUILayout.Height(32f)))
            {
                Close();
                EditorApplication.delayCall += ConstructionWeb.Construire;   // hors de l'interface de la fenêtre
            }
    }

    void Enregistrer() => ConstructionWeb.EcrireReglages(reglages);
}
