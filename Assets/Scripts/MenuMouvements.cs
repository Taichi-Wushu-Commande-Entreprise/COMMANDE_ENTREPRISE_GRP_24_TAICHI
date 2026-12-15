using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

// Menu déroulant en haut de l'écran PENDANT le Play, pour passer d'un mouvement à l'autre.
// S'ajoute tout seul dans les scènes de captation (plus de touche M : on clique sur le menu, demande du client 15/12).
// Dans un exécutable, seules les scènes ajoutées au Build Profile apparaissent.
public class MenuMouvements : MonoBehaviour
{
    const string Dossier = "Assets/Scenes/Captation/";
    readonly List<string> scenes = new();
    bool ouvert;
    Vector2 defilement;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AjouterAuto()
    {
        if (!SceneManager.GetActiveScene().path.StartsWith("Assets/Scenes/Captation")) return;
        var objet = new GameObject("MenuMouvements");
        DontDestroyOnLoad(objet);   // reste en place quand on change de scène
        objet.AddComponent<MenuMouvements>();
    }

    void Start()
    {
#if UNITY_EDITOR
        foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:Scene", new[] { Dossier.TrimEnd('/') }))
            scenes.Add(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
#else
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string chemin = SceneUtility.GetScenePathByBuildIndex(i);
            if (chemin.StartsWith(Dossier)) scenes.Add(chemin);
        }
#endif
        scenes.Sort();
    }

    void OnGUI()
    {
        if (scenes.Count == 0 || ControlesLecture.Enregistrement) return;

        const float largeur = 280f, ligne = 26f;
        float x = (Screen.width - largeur) / 2f;
        string active = SceneManager.GetActiveScene().name;
        if (GUI.Button(new Rect(x, 8, largeur, 30), $"Mouvement : {active}  {(ouvert ? "▲" : "▼")}")) ouvert = !ouvert;
        if (!ouvert) return;

        float hauteur = Mathf.Min(scenes.Count * ligne, Screen.height - 60);
        var zone = new Rect(x, 40, largeur, hauteur);
        GUI.Box(zone, GUIContent.none);
        defilement = GUI.BeginScrollView(zone, defilement, new Rect(0, 0, largeur - 20, scenes.Count * ligne));
        for (int i = 0; i < scenes.Count; i++)
        {
            string nom = Path.GetFileNameWithoutExtension(scenes[i]);
            if (GUI.Button(new Rect(0, i * ligne, largeur - 20, ligne - 2), nom == active ? "• " + nom : nom))
            {
                ouvert = false;
                Charger(scenes[i]);
            }
        }
        GUI.EndScrollView();
    }

    static void Charger(string chemin)
    {
#if UNITY_EDITOR
        EditorSceneManager.LoadSceneAsyncInPlayMode(chemin, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(chemin);
#endif
    }
}
