using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Plus dans le menu (2026-12-14) : la carte de pression s'ajoute toute seule au Play quand la scène a des semelles.
// Crée un objet « CartePression » avec le script CartePressionPieds, relié à l'InsolePlayback actif de la scène.
public static class AjouterCartePression
{
    public static void Ajouter()
    {
        var existant = Object.FindFirstObjectByType<CartePressionPieds>(FindObjectsInactive.Include);
        if (existant != null)
        {
            Selection.activeGameObject = existant.gameObject;
            EditorUtility.DisplayDialog("Déjà présent", $"La scène contient déjà « {existant.name} ». Il est sélectionné dans la Hierarchy.", "OK");
            return;
        }

        // L'InsolePlayback actif (s'il y en a plusieurs, on prend le premier qui est actif et activé)
        InsolePlayback source = null;
        foreach (var ip in Object.FindObjectsByType<InsolePlayback>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (ip.isActiveAndEnabled) { source = ip; break; }
        if (source == null)
        {
            EditorUtility.DisplayDialog("InsolePlayback introuvable",
                "Aucun composant InsolePlayback actif dans la scène ouverte : ajoutez-en un d'abord.", "OK");
            return;
        }

        var go = new GameObject("CartePression");
        Undo.RegisterCreatedObjectUndo(go, "Ajouter l'avatar des pieds");
        var carte = go.AddComponent<CartePressionPieds>();
        carte.insoles = source;
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log($"[Tai Chi] Avatar des pieds ajouté, relié à « {source.name} ». Enregistrez la scène (Ctrl+S) puis appuyez sur Play.");
    }
}
