using UnityEngine;

// Correction du contact des mains d'un duo, calculée à l'avance par ContactMains (voir ce script) et enregistrée dans
// Assets/Resources/ContactMains/<scène>.asset : le site la lit au lieu de la recalculer (plusieurs secondes de calcul).
// Elle est recalculée automatiquement (dans l'éditeur) si un réglage de ContactMains ou la durée de la prise change.
public class ContactMainsDonnees : ScriptableObject
{
    public string reglages;          // réglages de ContactMains au moment du calcul
    public float duree;              // durée de la prise (s)
    public int images;               // nombre d'images (30 par seconde)
    public Vector3[] decalages;      // [bras * images + image] : déplacement de chaque poignet (bras 0, 1 : principal G, D ; 2, 3 : partenaire G, D)
}
