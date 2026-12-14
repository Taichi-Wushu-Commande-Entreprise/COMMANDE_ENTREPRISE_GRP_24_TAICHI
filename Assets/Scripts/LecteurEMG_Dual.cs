using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

public class LecteurEMG_Dual : MonoBehaviour
{
    public enum ModeTemps
    {
        ChronometreInterne,
        SuivreAnimator
    }

    [Header("Fichier et Liens")]
    public string nomFichier = "theo_test_final2.csv";
    public HeatMapEMG heatmapBrasGauche; // adc1_brut (ancien capteur)
    public HeatMapEMG heatmapBrasDroit;  // adc2_brut (SEN0240)

    [Header("Synchronisation OptiTrack")]
    public ModeTemps modeTemps = ModeTemps.ChronometreInterne;
    public Animator animator;
    public int coucheAnimator = 0;
    public float decalage = 0f;

    [Header("Traitement du signal")]
    [Tooltip("Nombre de points pour la moyenne glissante (~30 points = ~150 ms à 190 Hz)")]
    public int fenetreLissage = 30;
    [Tooltip("Seuil de repos sur le bras droit (SEN0240) - bas par défaut pour garder les efforts faibles")]
    public float seuilReposDroit = 5f;
    public bool autoCalibrationMax = true;
    [Tooltip("Le rouge maximal est atteint à ce centile de l'activité de la prise (1 = au pic absolu, rarement atteint)")]
    [Range(0.5f, 1f)] public float centileCalibration = 0.95f;

    [Header("Debug (lecture seule)")]
    public float tempsEcouleUnity;
    public float tempsLuFichier;
    public float valeurGaucheActuelle;
    public float valeurDroitActuelle;

    private struct EchantillonDual
    {
        public float temps;
        public float envGauche;
        public float envDroit;
    }

    private List<EchantillonDual> donnees = new List<EchantillonDual>();
    private float chronoInterne = 0f;

    void Start()
    {
        ChargerEtTraiterFichier();
    }

    // Feature décochée dans la hiérarchie : les avant-bras repassent au blanc
    void OnDisable()
    {
        if (heatmapBrasGauche != null) heatmapBrasGauche.valeurActuelleEMG = 0f;
        if (heatmapBrasDroit != null) heatmapBrasDroit.valeurActuelleEMG = 0f;
    }

    void ChargerEtTraiterFichier()
    {
        donnees.Clear();
        // Lu aussi dans la version navigateur (DonneesFichiers)
        string[] lignes = DonneesFichiers.Lignes(nomFichier);
        if (lignes == null)
        {
            Debug.LogError($"[LecteurEMG_Dual] Fichier introuvable : {DonneesFichiers.Chemin(nomFichier)}");
            return;
        }

        // Étape 1 : Lecture brute de toutes les lignes valides
        List<float> tempsBruts = new List<float>(lignes.Length);
        List<float> adc1Bruts = new List<float>(lignes.Length);
        List<float> adc2Bruts = new List<float>(lignes.Length);

        float dernierTemps = -1f;

        // On saute la ligne 0 ("t_s,adc1_brut,adc2_brut")
        for (int i = 1; i < lignes.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lignes[i])) continue;

            string[] cols = lignes[i].Split(',', ';');
            if (cols.Length < 3) continue;

            if (float.TryParse(cols[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float t) &&
                float.TryParse(cols[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float adc1) &&
                float.TryParse(cols[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float adc2))
            {
                // On accepte >= pour ne pas jeter les doublons sur la même milliseconde
                if (t < dernierTemps) continue;
                dernierTemps = t;

                tempsBruts.Add(t);
                adc1Bruts.Add(adc1);
                adc2Bruts.Add(adc2);
            }
        }

        if (tempsBruts.Count == 0)
        {
            Debug.LogError("[LecteurEMG_Dual] Aucune donnée valide trouvée dans le fichier.");
            return;
        }

        // Étape 2 : Calcul automatique de la ligne de base (médiane) du SEN0240 (adc2)
        List<float> copieAdc2 = new List<float>(adc2Bruts);
        copieAdc2.Sort();
        float baselineDroit = copieAdc2[copieAdc2.Count / 2];

        // Étape 3 : Redressement + lissage par moyenne glissante
        Queue<float> fenetreG = new Queue<float>();
        Queue<float> fenetreD = new Queue<float>();
        float sommeG = 0f;
        float sommeD = 0f;
        int tailleFenetre = Mathf.Max(1, fenetreLissage);

        float maxG = 0f;
        float maxD = 0f;

        for (int i = 0; i < tempsBruts.Count; i++)
        {
            // Bras gauche (adc1) : déjà positif
            float valG = Mathf.Max(0f, adc1Bruts[i]);
            fenetreG.Enqueue(valG);
            sommeG += valG;
            if (fenetreG.Count > tailleFenetre) sommeG -= fenetreG.Dequeue();
            float envG = sommeG / fenetreG.Count;

            // Bras droit (adc2 - SEN0240) : centrage + valeur absolue + lissage + seuil bas
            float valD = Mathf.Abs(adc2Bruts[i] - baselineDroit);
            fenetreD.Enqueue(valD);
            sommeD += valD;
            if (fenetreD.Count > tailleFenetre) sommeD -= fenetreD.Dequeue();
            float envD = Mathf.Max(0f, (sommeD / fenetreD.Count) - seuilReposDroit);

            donnees.Add(new EchantillonDual
            {
                temps = tempsBruts[i],
                envGauche = envG,
                envDroit = envD
            });

            if (envG > maxG) maxG = envG;
            if (envD > maxD) maxD = envD;
        }

        // Étape 4 : Auto-calibration indépendante pour chaque bras
        if (centileCalibration < 1f && donnees.Count > 0)
        {
            var listeG = new List<float>(donnees.Count);
            var listeD = new List<float>(donnees.Count);
            foreach (var e in donnees) { listeG.Add(e.envGauche); listeD.Add(e.envDroit); }
            listeG.Sort(); listeD.Sort();
            int k = Mathf.Clamp(Mathf.RoundToInt(centileCalibration * (donnees.Count - 1)), 0, donnees.Count - 1);
            maxG = Mathf.Max(listeG[k], 1f);
            maxD = Mathf.Max(listeD[k], 1f);
        }

        if (autoCalibrationMax)
        {
            if (heatmapBrasGauche != null && maxG > 0f)
                heatmapBrasGauche.valeurMaxEMG = maxG;

            if (heatmapBrasDroit != null && maxD > 0f)
                heatmapBrasDroit.valeurMaxEMG = maxD;
        }

        Debug.Log($"[LecteurEMG_Dual] {donnees.Count} points chargés | Baseline droit = {baselineDroit:F0} | Max G = {maxG:F1} | Max D = {maxD:F1}");
    }

    void Update()
    {
        if (donnees.Count == 0) return;

        float tempsBase = 0f;

        if (modeTemps == ModeTemps.ChronometreInterne)
        {
            chronoInterne += Time.deltaTime;
            tempsBase = chronoInterne;
        }
        else if (modeTemps == ModeTemps.SuivreAnimator && animator != null && animator.runtimeAnimatorController != null)
        {
            AnimatorStateInfo etat = animator.GetCurrentAnimatorStateInfo(coucheAnimator);
            tempsBase = (etat.normalizedTime % 1f) * etat.length;
        }
        else
        {
            chronoInterne += Time.deltaTime;
            tempsBase = chronoInterne;
        }

        float tempsCible = tempsBase + decalage;
        EchantillonDual echantillon = ObtenirEchantillonA(tempsCible);

        if (heatmapBrasGauche != null)
            heatmapBrasGauche.valeurActuelleEMG = echantillon.envGauche;

        if (heatmapBrasDroit != null)
            heatmapBrasDroit.valeurActuelleEMG = echantillon.envDroit;

        tempsEcouleUnity = tempsBase;
        tempsLuFichier = tempsCible;
        valeurGaucheActuelle = echantillon.envGauche;
        valeurDroitActuelle = echantillon.envDroit;
    }

    EchantillonDual ObtenirEchantillonA(float t)
    {
        if (t < donnees[0].temps || t > donnees[donnees.Count - 1].temps)
            return new EchantillonDual { temps = t, envGauche = 0f, envDroit = 0f };

        int gauche = 0;
        int droite = donnees.Count - 1;

        while (gauche <= droite)
        {
            int milieu = (gauche + droite) / 2;
            if (donnees[milieu].temps < t)
                gauche = milieu + 1;
            else
                droite = milieu - 1;
        }

        int index = Mathf.Clamp(gauche, 0, donnees.Count - 1);
        return donnees[index];
    }
}