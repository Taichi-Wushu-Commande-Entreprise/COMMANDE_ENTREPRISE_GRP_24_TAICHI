using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Features demandées par le client le 2026-12-03 :
//   Pieds_Fixes      (PiedsFixes)       → Banlanchui2 : pieds fixes au moment d'émettre la force
//   Oiseau_Main      (OiseauMain)       → SaisieLaQueueDeLOiseau : oiseau sur la main, envol au relâchement
//   Montee_Puissance (MonteePuissance)  → SaisieLaQueueDeLOiseau : lueur des bras vers les mains avant le relâchement
//   Fil_De_Soie      (FilDeSoie)        → EnroulerLaSoie2 : fil de soie derrière les doigts
//   Machine_Soie     (MachineSoie)      → EnroulerLaSoie2 : roue qui enroule le fil des deux mains
// Dans SaisieLaQueueDeLOiseau, « Fleuve_Energie » est décoché (les « perles » éblouissaient : retour client).
// Déjà appliqué (retiré du menu le 2026-12-14). Pour le refaire, Unity fermé : -executeMethod FeaturesClient.Auto -quit
public static class FeaturesClient
{
    const string Dossier = "Assets/Features";

    static readonly (string prefab, System.Type script, string scene)[] Ajouts =
    {
        ("Pieds_Fixes", typeof(PiedsFixes), "Assets/Scenes/Captation/Banlanchui2.unity"),
        ("Oiseau_Main", typeof(OiseauMain), "Assets/Scenes/Captation/SaisieLaQueueDeLOiseau.unity"),
        ("Montee_Puissance", typeof(MonteePuissance), "Assets/Scenes/Captation/SaisieLaQueueDeLOiseau.unity"),
        ("Fil_De_Soie", typeof(FilDeSoie), "Assets/Scenes/Captation/EnroulerLaSoie2.unity"),
        ("Machine_Soie", typeof(MachineSoie), "Assets/Scenes/Captation/EnroulerLaSoie2.unity"),
    };

    static void Menu()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Features", "Arrêtez d'abord le Play.", "OK"); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Executer();
    }

    public static void Auto() => Executer(false);

    // Remet les prefabs aux valeurs par défaut du code (efface les réglages faits sur les prefabs dans l'Inspector)
    static void MenuReinitialiser()
    {
        if (!EditorUtility.DisplayDialog("Features", "Les réglages faits sur ces prefabs (taille de l'oiseau, couleurs...) seront perdus. Continuer ?", "Oui", "Non")) return;
        Executer(true);
    }

    // Sans interface : -executeMethod FeaturesClient.AutoReinitialiser (efface les réglages des prefabs)
    public static void AutoReinitialiser() => Executer(true);

    static void Executer(bool reinitialiser = false)
    {
        if (!AssetDatabase.IsValidFolder(Dossier)) AssetDatabase.CreateFolder("Assets", "Features");
        foreach (var (nom, script, _) in Ajouts) CreerPrefab(nom, script, reinitialiser);

        string depart = SceneManager.GetActiveScene().path;
        foreach (var chemin in Ajouts.Select(a => a.scene).Distinct())
        {
            var scene = EditorSceneManager.OpenScene(chemin, OpenSceneMode.Single);
            var racine = RangementFeatures.Racine(scene);
            foreach (var (nom, _, cheminScene) in Ajouts)
            {
                if (cheminScene != chemin || racine.Find(nom) != null) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dossier}/{nom}.prefab");
                PrefabUtility.InstantiatePrefab(prefab, racine);
                Debug.Log($"[Tai Chi] {nom} ajouté à {scene.name}.");
            }
            if (scene.name == "SaisieLaQueueDeLOiseau")
            {
                var fleuve = racine.Find("Fleuve_Energie");
                if (fleuve != null && fleuve.gameObject.activeSelf) { fleuve.gameObject.SetActive(false); Debug.Log("[Tai Chi] Fleuve_Energie décoché dans " + scene.name + "."); }
            }
            if (scene.name == "EnroulerLaSoie2")
            {
                // Machine à enrouler la soie : à l'essai, décochée tant que l'équipe n'a pas validé son rendu (2026-12-03)
                var machine = racine.Find("Machine_Soie");
                if (machine != null && machine.gameObject.activeSelf) { machine.gameObject.SetActive(false); Debug.Log("[Tai Chi] Machine_Soie décochée dans " + scene.name + "."); }
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        if (!string.IsNullOrEmpty(depart) && System.IO.File.Exists(depart)) EditorSceneManager.OpenScene(depart, OpenSceneMode.Single);
    }

    static void CreerPrefab(string nom, System.Type script, bool reinitialiser)
    {
        // Un prefab existant n'est réécrit que sur demande : il garde sinon les réglages faits dans l'Inspector.
        // Réécrit, il reprend les valeurs par défaut du code ; les scènes gardent leurs liens (même fichier, même identifiant).
        string chemin = $"{Dossier}/{nom}.prefab";
        if (!reinitialiser && AssetDatabase.LoadAssetAtPath<GameObject>(chemin) != null) return;
        var go = new GameObject(nom);
        go.AddComponent(script);
        PrefabUtility.SaveAsPrefabAsset(go, chemin);
        Object.DestroyImmediate(go);
    }
}
