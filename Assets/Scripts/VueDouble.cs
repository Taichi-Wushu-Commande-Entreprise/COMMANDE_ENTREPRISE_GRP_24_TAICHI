using UnityEngine;
using UnityEngine.Rendering.Universal;

// VUE DOUBLE : l'écran est partagé en deux, avec deux angles de vue sur le même personnage (demande de l'équipe du
// client, 2026-12-04 : « un partage en deux de l'écran avec deux angles de vue différents »).
//
// La vue principale (Main Camera, pilotée par CameraSuivi) passe à gauche ; une seconde caméra, qui suit la même cible,
// occupe la moitié droite. La seconde vue garde le même éloignement et la même hauteur que la première, tournée de
// « décalageAngle » degrés autour du personnage (90° = profil). Quand on tourne la vue principale, la seconde suit.
//
// Feature : se désactive avec la case de « Features > Vue_Double » : la caméra principale reprend tout l'écran.
[DefaultExecutionOrder(200)]
public class VueDouble : MonoBehaviour
{
    [Tooltip("Angle de la 2e vue par rapport à la vue principale (degrés) : 90 = profil, 180 = dos, -90 = autre profil")]
    public float decalageAngle = 90f;
    [Tooltip("Éloignement de la 2e vue, en multiple de celui de la vue principale")]
    [Range(0.5f, 2f)] public float rapportDistance = 1f;

    Camera principale, seconde;
    CameraSuivi suivi;
    Rect rectPrincipaleAvant;
    bool rectSauve;

    void OnEnable() => Installer();
    void OnDisable() => Retirer();

    void Installer()
    {
        principale = Camera.main;
        if (principale == null) return;
        suivi = principale.GetComponent<CameraSuivi>();

        if (seconde == null)
        {
            var go = new GameObject("Camera_Vue_Double");
            go.transform.SetParent(transform, false);
            seconde = go.AddComponent<Camera>();
            seconde.CopyFrom(principale);
            seconde.depth = principale.depth + 1f;
            seconde.targetTexture = null;
            var donnees = go.AddComponent<UniversalAdditionalCameraData>();
            var donneesPrincipale = principale.GetUniversalAdditionalCameraData();
            donnees.renderPostProcessing = donneesPrincipale.renderPostProcessing;
            donnees.antialiasing = donneesPrincipale.antialiasing;
            donnees.volumeLayerMask = donneesPrincipale.volumeLayerMask;
        }
        seconde.enabled = true;

        if (!rectSauve) { rectPrincipaleAvant = principale.rect; rectSauve = true; }
        principale.rect = new Rect(0f, 0f, 0.5f, 1f);
        seconde.rect = new Rect(0.5f, 0f, 0.5f, 1f);
    }

    void Retirer()
    {
        if (principale != null && rectSauve) principale.rect = rectPrincipaleAvant;
        rectSauve = false;
        if (seconde != null) { Destroy(seconde.gameObject); seconde = null; }
    }

    void LateUpdate()
    {
        if (principale == null || seconde == null) { Installer(); if (principale == null || seconde == null) return; }

        // Le point visé par la vue principale : devant elle, à la distance de la caméra de suivi
        float distance = suivi != null ? suivi.distance : 3f;
        Vector3 vise = principale.transform.position + principale.transform.forward * distance;
        Vector3 angles = principale.transform.eulerAngles;
        Quaternion rot = Quaternion.Euler(angles.x, angles.y + decalageAngle, 0f);
        seconde.transform.rotation = rot;
        seconde.transform.position = vise - rot * Vector3.forward * distance * rapportDistance;
    }
}
