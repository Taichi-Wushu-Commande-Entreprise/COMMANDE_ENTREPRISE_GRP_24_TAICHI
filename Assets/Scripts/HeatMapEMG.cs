using UnityEngine;

public class HeatMapEMG : MonoBehaviour
{
    [Header("Paramètres visuels")]
    public Gradient gradientThermique;
    public Color couleurBrillance = Color.red; // Rouge pur pour éviter le rose/orange

    [Range(0f, 3f)]
    public float intensiteBrillanceMax = 1.5f; // Rester sous ~1.8 pour éviter le virage vers l'orange

    [Range(1f, 4f)]
    public float progressivite = 2f; // 1 = linéaire, 2 = démarrage doux puis montée progressive

    [Tooltip("En dessous de 1, les efforts moyens rougissent davantage (plus visible)")]
    [Range(0.2f, 1f)] public float contraste = 0.5f;

    [Header("Étalonnage du capteur")]
    public float valeurMaxEMG = 2.3f;
    public float valeurActuelleEMG = 0f;

    private Material materiau;

    void Start()
    {
        Renderer rend = GetComponent<Renderer>();
        if (rend != null)
        {
            materiau = rend.material;
            materiau.EnableKeyword("_EMISSION");
        }
        else
        {
            Debug.LogError("[HeatMapEMG] Aucun Renderer trouvé sur cet objet.");
        }
    }

    void Update()
    {
        if (materiau == null || valeurMaxEMG <= 0f) return;

        // Normalisation entre 0 et 1
        float ratio = Mathf.Pow(Mathf.Clamp01(valeurActuelleEMG / valeurMaxEMG), contraste);

        // Couleur de base issue du gradient (blanc -> rouge)
        Color couleur = gradientThermique.Evaluate(ratio);
        materiau.color = couleur;

        // Courbe progressive pour la brillance (0 au repos, monte en douceur)
        float ratioProgressif = Mathf.Pow(ratio, progressivite);
        float facteurEmission = ratioProgressif * intensiteBrillanceMax;

        // Émission en rouge pur
        materiau.SetColor("_EmissionColor", couleurBrillance * facteurEmission);
    }
}