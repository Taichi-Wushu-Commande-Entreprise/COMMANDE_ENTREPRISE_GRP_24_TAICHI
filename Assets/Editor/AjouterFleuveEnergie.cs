using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Plus dans le menu (2026-12-14) : le fleuve s'ajoute avec « Tai Chi > Ajouter une feature à la scène ouverte... ».
// CreerPrefab sert toujours au rangement des features.
// Crée un objet « FleuveEnergie » relié au personnage et aux semelles déjà présents. Rien d'autre n'est modifié.
public static class AjouterFleuveEnergie
{
    const string NomShader = "TaiChi/FleuveEnergie";
    const string CheminMateriau = "Assets/Materials/FleuveEnergieMat.mat";
    public const string CheminPrefab = "Assets/Features/Fleuve_Energie.prefab";

    // Prefab de la feature (Assets/Features) : les liens vers le personnage sont trouvés au Play
    public static void CreerPrefab()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(CheminPrefab) != null) return;
        var materiau = Materiau();
        if (materiau == null) { Debug.LogError($"[Tai Chi] Shader {NomShader} introuvable : prefab du fleuve non créé."); return; }
        if (!AssetDatabase.IsValidFolder("Assets/Features")) AssetDatabase.CreateFolder("Assets", "Features");
        var go = new GameObject("Fleuve_Energie");
        go.AddComponent<SourceActiviteCorps>();
        go.AddComponent<FleuveEnergie>().materiau = materiau;
        PrefabUtility.SaveAsPrefabAsset(go, CheminPrefab);
        Object.DestroyImmediate(go);
    }

    public static void Ajouter()
    {
        string message = AjouterDansLaScene();
        Debug.Log("[Tai Chi] " + message);
        if (!Application.isBatchMode) EditorUtility.DisplayDialog("Fleuve d'énergie", message, "OK");
    }

    public static string AjouterDansLaScene()
    {
        if (EditorApplication.isPlaying) return "Arrêtez d'abord le Play (un objet ajouté pendant le Play serait perdu).";

        var existant = Object.FindAnyObjectByType<FleuveEnergie>(FindObjectsInactive.Include);
        if (existant != null)
        {
            Selection.activeGameObject = existant.gameObject;
            return $"La scène contient déjà « {existant.name} » (sélectionné dans la Hierarchy).";
        }

        // Scènes de captation : les liens sont sur REGLAGES_CAPTATION. Sinon, l'InsolePlayback actif.
        var reglages = Object.FindAnyObjectByType<ReglagesCaptation>();
        var semelles = reglages != null ? reglages.semelles
            : Resources.FindObjectsOfTypeAll<InsolePlayback>()
                .FirstOrDefault(s => s.gameObject.scene.IsValid() && s.isActiveAndEnabled && s.animator != null);
        var animator = reglages != null ? reglages.animator : semelles != null ? semelles.animator : null;
        if (semelles == null || animator == null)
            return "Il faut dans la scène un InsolePlayback actif relié à l'Animator du personnage.";

        var materiau = Materiau();
        if (materiau == null) return $"Shader {NomShader} introuvable : regardez les erreurs de la Console.";

        var go = new GameObject("FleuveEnergie");
        Undo.RegisterCreatedObjectUndo(go, "Ajouter le fleuve d'énergie");
        var source = go.AddComponent<SourceActiviteCorps>();
        source.animator = animator;
        source.timeline = semelles.timeline;
        var fleuve = go.AddComponent<FleuveEnergie>();
        fleuve.animator = animator;
        fleuve.insoles = semelles;
        fleuve.activite = source;
        fleuve.materiau = materiau;
        RangementFeatures.Deplacer(go.transform, RangementFeatures.Racine(go.scene), "Fleuve_Energie");   // sous « Features »
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
        return $"Fleuve ajouté à « {go.scene.name} ». Enregistrez la scène (Ctrl+S) puis appuyez sur Play.";
    }

    static Material Materiau()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(CheminMateriau);
        if (m != null) return m;
        var shader = Shader.Find(NomShader);
        if (shader == null) return null;
        m = new Material(shader);
        AssetDatabase.CreateAsset(m, CheminMateriau);
        return m;
    }
}
