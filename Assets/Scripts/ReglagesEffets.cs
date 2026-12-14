using System.Collections.Generic;
using UnityEngine;

// Un réglage au plus par effet (feature), modifiable PENDANT le Play et sur le site (panneau « Réglages » de ControlesLecture).
// Chaque réglage est un facteur appliqué aux valeurs d'origine de la feature : ×1 = réglage de la scène.
// Le facteur est attaché au NOM de l'effet (objet sous Features), pas au mouvement : un effet présent dans plusieurs
// mouvements garde son réglage quand on change de mouvement ; un effet propre à un mouvement a donc un réglage propre.
// Les réglages ne modifient pas les scènes ni les prefabs : ils sont perdus en quittant le Play ou en rechargeant la page.
// Pour ajouter un réglage à une nouvelle feature : une ligne dans « Tous », et un cas dans « Appliquer ».
public static class ReglagesEffets
{
    public class Reglage
    {
        public string effet;     // nom de l'objet sous Features
        public string nom;       // nom affiché
        public float min, max;   // bornes du facteur
    }

    public static readonly Reglage[] Tous =
    {
        new Reglage { effet = "Couleurs_EMG_Bras", nom = "Réactivité de la couleur des bras", min = 0.4f, max = 3f },
        new Reglage { effet = "Halos_Pieds",       nom = "Taille des halos",                 min = 0.3f, max = 2f },
        new Reglage { effet = "Oiseau_Main",       nom = "Taille de l'oiseau",               min = 0.3f, max = 3f },
        new Reglage { effet = "Spirale_PiedMain",  nom = "Épaisseur de la spirale",          min = 0.3f, max = 3f },
        new Reglage { effet = "Fleuve_Energie",    nom = "Épaisseur des flèches",            min = 0.3f, max = 2.5f },
        new Reglage { effet = "Montee_Puissance",  nom = "Épaisseur de la montée",           min = 0.3f, max = 3f },
        new Reglage { effet = "Fil_De_Soie",       nom = "Épaisseur du fil",                 min = 0.3f, max = 3f },
        new Reglage { effet = "Machine_Soie",      nom = "Opacité de la roue",               min = 0.2f, max = 1.8f },
        new Reglage { effet = "Taille_Dantian",    nom = "Épaisseur des anneaux",            min = 0.3f, max = 3f },
    };

    /// <summary>Facteur choisi pour chaque effet (nom → facteur) ; absent = 1.</summary>
    public static readonly Dictionary<string, float> Facteurs = new Dictionary<string, float>();

    // Valeurs d'origine de chaque composant, lues la première fois qu'on le règle
    static readonly Dictionary<Object, float[]> origines = new Dictionary<Object, float[]>();

    public static Reglage Trouver(string effet)
    {
        foreach (var r in Tous) if (r.effet == effet) return r;
        return null;
    }

    public static float Facteur(string effet) => Facteurs.TryGetValue(effet, out float f) ? f : 1f;

    static float[] Origine(Object c, params float[] valeurs)
    {
        if (!origines.TryGetValue(c, out var o)) origines[c] = o = valeurs;
        return o;
    }

    /// <summary>Applique le facteur retenu à l'objet d'un effet (et à ce qu'il pilote).</summary>
    public static void Appliquer(GameObject objet)
    {
        if (objet == null || Trouver(objet.name) == null) return;
        float f = Facteur(objet.name);
        switch (objet.name)
        {
            case "Couleurs_EMG_Bras":
                // Plus réactif = exposant plus petit : les efforts moyens rougissent davantage
                foreach (var emg in objet.GetComponentsInChildren<LecteurEMG_Dual>(true))
                    foreach (var bras in new[] { emg.heatmapBrasGauche, emg.heatmapBrasDroit })
                        if (bras != null) bras.contraste = Mathf.Clamp(Origine(bras, bras.contraste)[0] / f, 0.1f, 1f);
                break;
            case "Halos_Pieds":
                foreach (var h in objet.GetComponentsInChildren<FootHalo>(true))
                {
                    var o = Origine(h, h.minSize, h.maxSize);
                    h.minSize = o[0] * f; h.maxSize = o[1] * f;
                }
                break;
            case "Oiseau_Main":
                foreach (var c in objet.GetComponentsInChildren<OiseauMain>(true)) c.taille = Origine(c, c.taille)[0] * f;
                break;
            case "Spirale_PiedMain":
                foreach (var c in objet.GetComponentsInChildren<SpiralePiedMain>(true)) c.epaisseur = Origine(c, c.epaisseur)[0] * f;
                break;
            case "Fleuve_Energie":
                foreach (var c in objet.GetComponentsInChildren<FleuveEnergie>(true))
                {
                    var o = Origine(c, c.rayonMin, c.rayonMax, c.rayonFoyer);
                    c.rayonMin = o[0] * f; c.rayonMax = o[1] * f; c.rayonFoyer = o[2] * f;
                }
                break;
            case "Montee_Puissance":
                foreach (var c in objet.GetComponentsInChildren<MonteePuissance>(true)) c.largeur = Origine(c, c.largeur)[0] * f;
                break;
            case "Fil_De_Soie":
                foreach (var c in objet.GetComponentsInChildren<FilDeSoie>(true))
                {
                    c.largeur = Origine(c, c.largeur)[0] * f;
                    // Le fil lit sa largeur à sa création : mettre aussi à jour les traits déjà créés
                    foreach (var l in c.GetComponentsInChildren<LineRenderer>(true)) l.widthMultiplier = c.largeur;
                }
                break;
            case "Machine_Soie":
                foreach (var c in objet.GetComponentsInChildren<MachineSoie>(true)) c.opacite = Mathf.Clamp01(Origine(c, c.opacite)[0] * f);
                break;
            case "Taille_Dantian":
                foreach (var c in objet.GetComponentsInChildren<TailleDantian>(true)) c.largeur = Origine(c, c.largeur)[0] * f;
                break;
        }
    }
}
