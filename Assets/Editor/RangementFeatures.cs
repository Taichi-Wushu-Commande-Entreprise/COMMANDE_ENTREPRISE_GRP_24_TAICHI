using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// On travaille les features mouvement par mouvement : chaque scène n'a que les features qu'on lui a ajoutées.
//  - « Tai Chi > Ajouter une feature à la scène ouverte... » : liste les prefabs de Assets/Features et pose celui
//    choisi sous l'objet « Features » de la scène ouverte. Une modification du prefab vaut ensuite pour toutes les
//    scènes qui l'ont.
//  - « Tai Chi > Ranger les Features (toutes les scènes) » : range sous « Features » les ajouts qui n'y sont pas
//    encore. N'ajoute rien. Règles des features : README.md.
public static class RangementFeatures
{
    const string NomRacine = "Features";
    const string DossierPrefabs = "Assets/Features";

    [MenuItem("Tai Chi/Ajouter une feature à la scène ouverte...")]
    static void AjouterFeature()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Features", "Arrêtez d'abord le Play.", "OK"); return; }
        AjouterFleuveEnergie.CreerPrefab();
        var scene = SceneManager.GetActiveScene();
        var racine = Racine(scene);
        var menu = new GenericMenu();
        if (AssetDatabase.IsValidFolder(DossierPrefabs))
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { DossierPrefabs }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (racine.Find(prefab.name) != null) menu.AddDisabledItem(new GUIContent(prefab.name + " (déjà là)"));
                else menu.AddItem(new GUIContent(prefab.name), false, () =>
                {
                    var objet = (GameObject)PrefabUtility.InstantiatePrefab(prefab, racine);
                    Undo.RegisterCreatedObjectUndo(objet, "Ajouter " + prefab.name);
                    Selection.activeGameObject = objet;
                    EditorSceneManager.MarkSceneDirty(scene);
                    Debug.Log($"[Tai Chi] {prefab.name} ajouté à {scene.name}. Enregistrez la scène (Ctrl+S).");
                });
            }
        menu.ShowAsContext();
    }

    [MenuItem("Tai Chi/Ranger les Features (toutes les scènes)")]
    public static void ToutesLesScenes()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Features", "Arrêtez d'abord le Play.", "OK"); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        AjouterFleuveEnergie.CreerPrefab();
        string depart = SceneManager.GetActiveScene().path;
        var chemins = ScenesCaptation.Lister();
        try
        {
            for (int i = 0; i < chemins.Count; i++)
            {
                EditorUtility.DisplayProgressBar("Features", chemins[i], (float)i / chemins.Count);
                var scene = EditorSceneManager.OpenScene(chemins[i], OpenSceneMode.Single);
                Ranger(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }
        finally { EditorUtility.ClearProgressBar(); }

        if (File.Exists(depart)) EditorSceneManager.OpenScene(depart, OpenSceneMode.Single);
        Debug.Log($"[Tai Chi] Features rangées dans {chemins.Count} scène(s).");
    }

    // Range la scène donnée (qui doit être la scène active). Sans effet si tout est déjà en place.
    public static void Ranger(Scene scene)
    {
        var racine = Racine(scene).gameObject;

        var halos = Tous<FootHalo>(scene);
        if (halos.Count > 0)
        {
            var groupe = racine.transform.Find("Halos_Pieds");
            if (groupe == null)
            {
                groupe = new GameObject("Halos_Pieds").transform;
                groupe.SetParent(racine.transform, false);
            }
            foreach (var h in halos)
                if (!h.transform.IsChildOf(racine.transform)) h.transform.SetParent(groupe, true);
        }
        foreach (var c in Tous<CartePressionPieds>(scene)) Deplacer(c.transform, racine.transform, "Carte_Pression");
        foreach (var e in Tous<LecteurEMG_Dual>(scene)) Deplacer(e.transform, racine.transform, "Couleurs_EMG_Bras");
        foreach (var f in Tous<FleuveEnergie>(scene)) Deplacer(f.transform, racine.transform, "Fleuve_Energie");

        EditorSceneManager.MarkSceneDirty(scene);
    }

    static List<T> Tous<T>(Scene scene) where T : Component
        => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToList();

    // Objet « Features » de la scène (créé s'il manque)
    public static Transform Racine(Scene scene)
    {
        var racine = scene.GetRootGameObjects().FirstOrDefault(g => g.name == NomRacine);
        if (racine == null)
        {
            racine = new GameObject(NomRacine);
            SceneManager.MoveGameObjectToScene(racine, scene);
        }
        return racine.transform;
    }

    public static void Deplacer(Transform objet, Transform racine, string nom)
    {
        if (objet.IsChildOf(racine)) return;
        objet.SetParent(racine, true);
        objet.name = nom;
    }
}
