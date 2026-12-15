using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Corrections des scènes de duo (Duo_PingYuan, Duo_SiZhengShou, Duo_SiZhengShou2).
// Couleurs du partenaire : il était teint en bleu (matériau Partenaire.mat) pour le distinguer ; à la demande de l'équipe
// (2026-12-07), il reprend les couleurs normales de son modèle (on retire seulement les remplacements de matériaux).
// Poignet de Mathias dans Duo_PingYuan : à partir de 28 s son poignet droit part en torsion (marqueurs mal lus) ; une
// correction « Correction_Poignet_Mathias » (CorrectionPoignet) est posée sous « Features » pour le ramener dans l'axe.
// Contact des mains dans Duo_SiZhengShou et Duo_SiZhengShou2 : « Correction_Contact_Mains » (ContactMains) referme
// l'écart entre les avant-bras des deux personnes quand ils se touchaient pendant la captation (2026-12-15).
// Déjà appliqué (retiré du menu le 2026-12-14). Pour le refaire, Unity fermé : -executeMethod CorrectionsDuos.Auto -quit
public static class CorrectionsDuos
{
    static void Menu()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Duos", "Arrêtez d'abord le Play.", "OK"); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Auto();
    }

    public static void Auto()
    {
        string depart = SceneManager.GetActiveScene().path;
        foreach (var chemin in ScenesCaptation.Lister().Where(c => System.IO.Path.GetFileName(c).StartsWith("Duo_")))
        {
            var scene = EditorSceneManager.OpenScene(chemin, OpenSceneMode.Single);
            var reglages = Object.FindAnyObjectByType<ReglagesCaptation>(FindObjectsInactive.Include);
            if (reglages == null || reglages.partenaire == null) { Debug.LogWarning($"[Tai Chi] {scene.name} : pas de partenaire."); continue; }

            int remis = 0;
            foreach (var r in reglages.partenaire.GetComponentsInChildren<Renderer>(true))
            {
                if (!PrefabUtility.IsPartOfPrefabInstance(r)) continue;
                var so = new SerializedObject(r);
                var mats = so.FindProperty("m_Materials");
                if (mats == null || !mats.prefabOverride) continue;
                PrefabUtility.RevertPropertyOverride(mats, InteractionMode.AutomatedAction);
                remis++;
            }
            Debug.Log($"[Tai Chi] {scene.name} : couleurs d'origine rendues au partenaire ({remis} maillage(s)).");

            if (scene.name == "Duo_PingYuan")
            {
                var racine = RangementFeatures.Racine(scene);
                if (racine.Find("Correction_Poignet_Mathias") == null)
                {
                    var go = new GameObject("Correction_Poignet_Mathias");
                    go.transform.SetParent(racine, false);
                    var c = go.AddComponent<CorrectionPoignet>();
                    c.personnage = CorrectionPoignet.Personnage.Partenaire;
                    c.main = CorrectionPoignet.Cote.Droite;
                    c.debut = 28f;
                    Debug.Log("[Tai Chi] Duo_PingYuan : Correction_Poignet_Mathias ajoutée (poignet droit, à partir de 28 s).");
                }
            }
            if (scene.name.StartsWith("Duo_SiZhengShou"))
            {
                var racine = RangementFeatures.Racine(scene);
                if (racine.Find("Correction_Contact_Mains") == null)
                {
                    var go = new GameObject("Correction_Contact_Mains");
                    go.transform.SetParent(racine, false);
                    go.AddComponent<ContactMains>();
                    Debug.Log($"[Tai Chi] {scene.name} : Correction_Contact_Mains ajoutée.");
                }
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        if (!string.IsNullOrEmpty(depart) && System.IO.File.Exists(depart)) EditorSceneManager.OpenScene(depart, OpenSceneMode.Single);
    }
}
