using System.IO;
using UnityEngine;

// Lecture des fichiers de données (semelles, EMG, tables de décalage), valable sur PC ET dans un navigateur.
//
// Sur PC et dans l'éditeur : les fichiers sont lus dans Assets/StreamingAssets, comme avant.
// Dans la version navigateur (WebGL) : un navigateur ne peut pas lire StreamingAssets comme un disque. L'outil
// « Tai Chi > Version navigateur » copie donc, le temps de la compilation, les fichiers .txt et .csv de StreamingAssets dans
// Assets/Resources/DonneesWeb, et ce script les lit là (TextAsset), sans attente ni écran de chargement.
// « relatif » = chemin sous StreamingAssets, par exemple "DonneesPro/EMG/Renping_banlanchui2.csv".
public static class DonneesFichiers
{
    public const string DossierWeb = "DonneesWeb";

    public static bool Existe(string relatif)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return Charger(relatif) != null;
#else
        return File.Exists(Chemin(relatif));
#endif
    }

    /// <summary>Toutes les lignes du fichier (sans les retours chariot), ou null s'il n'existe pas.</summary>
    public static string[] Lignes(string relatif)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        var texte = Charger(relatif);
        if (texte == null) return null;
        var lignes = texte.text.Split('\n');
        for (int i = 0; i < lignes.Length; i++) lignes[i] = lignes[i].TrimEnd('\r');
        return lignes;
#else
        string chemin = Chemin(relatif);
        return File.Exists(chemin) ? File.ReadAllLines(chemin) : null;
#endif
    }

    /// <summary>Chemin complet pour un message d'erreur ou un journal.</summary>
    public static string Chemin(string relatif) => Path.Combine(Application.streamingAssetsPath, relatif);

    static TextAsset Charger(string relatif)
    {
        string sansExtension = Path.ChangeExtension(relatif.Replace('\\', '/'), null);
        return Resources.Load<TextAsset>(DossierWeb + "/" + sansExtension);
    }
}
