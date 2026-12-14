using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Retours de l'équipe du client du 2026-12-04 :
//   « un cadrage plus resserré sur l'avatar, car j'ai du mal à voir les détails »
//   « un partage en deux de l'écran avec deux angles de vue différents »
// Cet outil, dans toutes les scènes de Assets/Scenes/Captation :
//   - resserre le cadrage de la caméra de suivi (CameraSuivi.distance) : 4,2 m → 2,8 m (3,4 m pour les duos, qui ont deux personnes) ;
//   - ajoute la feature « Vue_Double » sous Features, décochée (à cocher dans les scènes voulues).
// Il ne touche pas à une scène dont le cadrage a déjà été réglé à la main (distance différente de 4,2 m).
// Déjà appliqué (retiré du menu le 2026-12-14). Pour le refaire, Unity fermé : -executeMethod CadrageClient.Auto -quit
public static class CadrageClient
{
    const string Dossier = "Assets/Features", Scenes = "Assets/Scenes/Captation";
    const float DistanceAvant = 4.2f, DistanceSolo = 2.8f, DistanceDuo = 3.4f;

    static void Menu()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Cadrage", "Arrêtez d'abord le Play.", "OK"); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Executer();
    }

    public static void Auto() => Executer();

    static void Executer()
    {
        if (!AssetDatabase.IsValidFolder(Dossier)) AssetDatabase.CreateFolder("Assets", "Features");
        CreerPrefab("Vue_Double", typeof(VueDouble));

        string depart = SceneManager.GetActiveScene().path;
        foreach (var chemin in Directory.GetFiles(Scenes, "*.unity"))
        {
            string c = chemin.Replace('\\', '/');
            var scene = EditorSceneManager.OpenScene(c, OpenSceneMode.Single);
            var camera = Object.FindAnyObjectByType<CameraSuivi>();
            if (camera != null && Mathf.Abs(camera.distance - DistanceAvant) < 0.01f)
            {
                camera.distance = scene.name.StartsWith("Duo_") ? DistanceDuo : DistanceSolo;
                EditorUtility.SetDirty(camera);
                Debug.Log($"[Tai Chi] {scene.name} : cadrage resserré (distance {camera.distance} m).");
            }
            var racine = RangementFeatures.Racine(scene);
            if (racine.Find("Vue_Double") == null)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dossier}/Vue_Double.prefab");
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, racine);
                instance.SetActive(false);
                Debug.Log($"[Tai Chi] Vue_Double ajoutée (décochée) à {scene.name}.");
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        if (!string.IsNullOrEmpty(depart) && File.Exists(depart)) EditorSceneManager.OpenScene(depart, OpenSceneMode.Single);
    }

    static void CreerPrefab(string nom, System.Type script)
    {
        string chemin = $"{Dossier}/{nom}.prefab";
        var go = new GameObject(nom);
        go.AddComponent(script);
        PrefabUtility.SaveAsPrefabAsset(go, chemin);
        Object.DestroyImmediate(go);
    }
}
