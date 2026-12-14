using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.SceneManagement;

// Changer de scène : menu « Mouvements » dans la barre de menus en haut de Unity (et menu déroulant de la barre
// d'outils, s'il est activé). Nouvelle scène : ajouter sa ligne dans la liste du menu « Mouvements » ci-dessous.
public static class ScenesCaptation
{
    const string Dossier = "Assets/Scenes/Captation";
    const string IdBarre = "Tai Chi/Mouvement";

    // Scènes des mouvements, puis les deux scènes modèles
    public static List<string> Lister()
    {
        var liste = new List<string>();
        if (Directory.Exists(Dossier))
            liste.AddRange(Directory.GetFiles(Dossier, "*.unity").Select(p => p.Replace('\\', '/')).OrderBy(p => p));
        foreach (var modele in new[] { "Assets/Scenes/Captation.unity", "Assets/Scenes/Captation_Dojo.unity" })
            if (File.Exists(modele)) liste.Add(modele);
        return liste;
    }

    [MainToolbarElement(IdBarre, defaultDockPosition = MainToolbarDockPosition.Middle)]
    static MainToolbarElement Barre()
    {
        string nom = Path.GetFileNameWithoutExtension(SceneManager.GetActiveScene().path);
        var contenu = new MainToolbarContent("Mouvement : " + (string.IsNullOrEmpty(nom) ? "—" : nom),
                                             "Changer de scène de captation");
        return new MainToolbarDropdown(contenu, Ouvrir);
    }

    [InitializeOnLoadMethod]
    static void Suivre()
    {
        // Met à jour le nom affiché quand on change de scène
        EditorSceneManager.activeSceneChangedInEditMode += (_, _) => MainToolbar.Refresh(IdBarre);
        SceneManager.activeSceneChanged += (_, _) => MainToolbar.Refresh(IdBarre);
    }

    static void Ouvrir(Rect zone) => Menu().DropDown(zone);

    // ---------------- Menu « Mouvements » (barre de menus)
    [MenuItem("Mouvements/Banlanchui", false, 1)] static void MBanlanchui() => Charger(Dossier + "/Banlanchui.unity");
    [MenuItem("Mouvements/Banlanchui2", false, 1)] static void MBanlanchui2() => Charger(Dossier + "/Banlanchui2.unity");
    [MenuItem("Mouvements/Duo PingYuan", false, 1)] static void MDuoPingYuan() => Charger(Dossier + "/Duo_PingYuan.unity");
    [MenuItem("Mouvements/Duo SiZhengShou", false, 1)] static void MDuoSiZhengShou() => Charger(Dossier + "/Duo_SiZhengShou.unity");
    [MenuItem("Mouvements/Duo SiZhengShou2", false, 1)] static void MDuoSiZhengShou2() => Charger(Dossier + "/Duo_SiZhengShou2.unity");
    [MenuItem("Mouvements/EnroulerLaSoie", false, 1)] static void MEnroulerLaSoie() => Charger(Dossier + "/EnroulerLaSoie.unity");
    [MenuItem("Mouvements/EnroulerLaSoie2", false, 1)] static void MEnroulerLaSoie2() => Charger(Dossier + "/EnroulerLaSoie2.unity");
    [MenuItem("Mouvements/OiseauQuiSEtire", false, 1)] static void MOiseauQuiSEtire() => Charger(Dossier + "/OiseauQuiSEtire.unity");
    [MenuItem("Mouvements/OiseauQuiSEtire2", false, 1)] static void MOiseauQuiSEtire2() => Charger(Dossier + "/OiseauQuiSEtire2.unity");
    [MenuItem("Mouvements/SaisieLaQueueDeLOiseau", false, 1)] static void MSaisieLaQueueDeLOiseau() => Charger(Dossier + "/SaisieLaQueueDeLOiseau.unity");
    [MenuItem("Mouvements/StyleChen", false, 1)] static void MStyleChen() => Charger(Dossier + "/StyleChen.unity");
    [MenuItem("Mouvements/StyleChen2", false, 1)] static void MStyleChen2() => Charger(Dossier + "/StyleChen2.unity");
    [MenuItem("Mouvements/StyleWu", false, 1)] static void MStyleWu() => Charger(Dossier + "/StyleWu.unity");
    [MenuItem("Mouvements/StyleYang24", false, 1)] static void MStyleYang24() => Charger(Dossier + "/StyleYang24.unity");
    [MenuItem("Mouvements/StyleYang24 2", false, 1)] static void MStyleYang242b() => Charger(Dossier + "/StyleYang24_2.unity");
    [MenuItem("Mouvements/Modèle Captation", false, 100)] static void ModeleSimple() => Charger("Assets/Scenes/Captation.unity");
    [MenuItem("Mouvements/Modèle Captation Dojo", false, 100)] static void ModeleDojo() => Charger("Assets/Scenes/Captation_Dojo.unity");

    static GenericMenu Menu()
    {
        var menu = new GenericMenu();
        string active = SceneManager.GetActiveScene().path;
        foreach (var chemin in Lister())
        {
            bool modele = !chemin.StartsWith(Dossier + "/");
            string nom = Path.GetFileNameWithoutExtension(chemin);
            menu.AddItem(new GUIContent(modele ? "Modèles/" + nom : nom), chemin == active, () => Charger(chemin));
        }
        return menu;
    }

    static void Charger(string chemin)
    {
        if (!File.Exists(chemin)) { Debug.LogError("[Tai Chi] Scène introuvable : " + chemin); return; }
        if (EditorApplication.isPlaying)
            EditorSceneManager.LoadSceneAsyncInPlayMode(chemin, new LoadSceneParameters(LoadSceneMode.Single));
        else if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene(chemin, OpenSceneMode.Single);
    }
}
