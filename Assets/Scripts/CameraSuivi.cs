using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Caméra de relecture, pilotable pendant que la Timeline joue (cliquer d'abord dans la vue Game) :
//   Clic droit + glisser (ou Alt + clic gauche) : tourner autour du point visé
//   Molette                                     : zoomer / dézoomer
//   Clic molette + glisser                      : déplacer le point visé
//   Z Q S D ou W A S D ou flèches               : déplacer le point visé à l'horizontale
//   A / E (ou PageDown / PageUp)                : descendre / monter
//   1 face · 2 profil droit · 3 dos · 4 profil gauche · 5 dessus  (par rapport à l'orientation du danseur)
//   F                                           : recentrer sur le danseur
//   Tab                                         : suivre le danseur / point fixe
//   H                                           : afficher / masquer l'aide
public class CameraSuivi : MonoBehaviour
{
    [Tooltip("Animator du personnage : la caméra vise son bassin (os Hips)")]
    public Animator cible;
    [Tooltip("Hauteur visée au-dessus du bassin (m)")]
    public float hauteurVisee = 0.1f;

    [Header("Position de départ")]
    public float distance = 3.5f;
    [Tooltip("Angle horizontal (degrés) autour du personnage")]
    public float angleHorizontal = 0f;
    [Tooltip("Angle vertical (degrés) : 0 = à hauteur, 90 = vue du dessus")]
    [Range(-10f, 89f)] public float angleVertical = 12f;
    [Tooltip("Décoché : la caméra reste sur un point fixe (le danseur peut sortir du cadre)")]
    public bool suivreDanseur = true;

    [Header("Réglages")]
    public float sensibiliteSouris = 0.2f;
    public float vitesseZoom = 0.002f;
    [Tooltip("Vitesse de déplacement au clavier (m/s)")]
    public float vitesseClavier = 1.5f;
    public float distanceMin = 0.5f, distanceMax = 15f;
    [Tooltip("Douceur du suivi (plus grand = suit plus vite)")]
    public float lissage = 4f;
    public bool afficherAide = true;

    Transform bassin;
    Vector3 pointVise;      // ce que regarde la caméra
    Vector3 decalageVise;   // décalage ajouté par l'utilisateur (clavier / clic molette)

    void Start()
    {
        if (cible != null) bassin = cible.GetBoneTransform(HumanBodyBones.Hips);
        if (bassin == null && cible != null) bassin = cible.transform;
        if (bassin != null) pointVise = bassin.position + Vector3.up * hauteurVisee;
    }

    void LateUpdate()
    {
        if (bassin == null) return;

        LireCommandes();

        if (suivreDanseur)
        {
            // Le point visé suit le bassin en douceur (évite de secouer l'image à chaque pas)
            Vector3 viseCible = bassin.position + Vector3.up * hauteurVisee + decalageVise;
            // temps réel : la caméra bouge aussi en pause (Time.deltaTime y vaut 0)
            pointVise = Vector3.Lerp(pointVise, viseCible, 1f - Mathf.Exp(-lissage * Time.unscaledDeltaTime));
        }

        Quaternion rot = Quaternion.Euler(angleVertical, angleHorizontal, 0f);
        transform.position = pointVise - rot * Vector3.forward * distance;
        transform.rotation = rot;
    }

    // Déplace le point visé (en mode suivi on modifie le décalage, sinon le point lui-même)
    void Deplacer(Vector3 d)
    {
        if (suivreDanseur) decalageVise += d; else pointVise += d;
    }

    // Angle horizontal pour regarder le danseur sous un angle donné (0 = de face)
    void VuePredefinie(float angleAutourDuDanseur, float vertical)
    {
        Vector3 avant = cible != null ? cible.bodyRotation * Vector3.forward : Vector3.forward;
        avant.y = 0f;
        if (avant.sqrMagnitude < 1e-6f) avant = Vector3.forward;
        // De face, la caméra regarde dans le sens opposé à celui du danseur
        float lacet = Mathf.Atan2(-avant.x, -avant.z) * Mathf.Rad2Deg;
        angleHorizontal = lacet + angleAutourDuDanseur;
        angleVertical = vertical;
    }

    void Recentrer()
    {
        decalageVise = Vector3.zero;
        suivreDanseur = true;
        pointVise = bassin.position + Vector3.up * hauteurVisee;
    }

    void LireCommandes()
    {
#if ENABLE_INPUT_SYSTEM
        Mouse m = Mouse.current;
        Keyboard k = Keyboard.current;

        // Axes horizontaux de la caméra (pour que « avant » soit toujours l'avant de l'écran)
        Quaternion lacet = Quaternion.Euler(0f, angleHorizontal, 0f);
        Vector3 droite = lacet * Vector3.right, avant = lacet * Vector3.forward;

        if (m != null)
        {
            Vector2 d = m.delta.ReadValue();
            bool alt = k != null && (k.leftAltKey.isPressed || k.rightAltKey.isPressed);

            if (m.rightButton.isPressed || (alt && m.leftButton.isPressed))
            {
                angleHorizontal += d.x * sensibiliteSouris;
                angleVertical = Mathf.Clamp(angleVertical - d.y * sensibiliteSouris, -10f, 89f);
            }
            if (m.middleButton.isPressed)
            {
                // Déplacement dans le plan de l'écran, proportionnel à la distance
                float f = distance * 0.0015f;
                Deplacer((-transform.right * d.x - transform.up * d.y) * f);
            }
            float molette = m.scroll.ReadValue().y;
            if (Mathf.Abs(molette) > 0.01f)
                distance = Mathf.Clamp(distance * (1f - molette * vitesseZoom), distanceMin, distanceMax);
        }

        if (k != null && GUIUtility.keyboardControl == 0)   // pas pendant la saisie dans un champ (temps de la vidéo)
        {
            // Les touches sont lues par position physique : sur un clavier AZERTY, « wKey » est la touche Z
            Vector3 dep = Vector3.zero;
            if (k.wKey.isPressed || k.upArrowKey.isPressed)    dep += avant;
            if (k.sKey.isPressed || k.downArrowKey.isPressed)  dep -= avant;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) dep += droite;
            if (k.aKey.isPressed || k.leftArrowKey.isPressed)  dep -= droite;
            if (k.eKey.isPressed || k.pageUpKey.isPressed)     dep += Vector3.up;
            if (k.qKey.isPressed || k.pageDownKey.isPressed)   dep -= Vector3.up;
            if (dep != Vector3.zero) Deplacer(dep * vitesseClavier * Time.unscaledDeltaTime);

            if (k.digit1Key.wasPressedThisFrame) VuePredefinie(0f, 10f);
            if (k.digit2Key.wasPressedThisFrame) VuePredefinie(90f, 10f);
            if (k.digit3Key.wasPressedThisFrame) VuePredefinie(180f, 10f);
            if (k.digit4Key.wasPressedThisFrame) VuePredefinie(-90f, 10f);
            if (k.digit5Key.wasPressedThisFrame) VuePredefinie(0f, 85f);
            if (k.fKey.wasPressedThisFrame) Recentrer();
            if (k.tabKey.wasPressedThisFrame) suivreDanseur = !suivreDanseur;
            if (k.hKey.wasPressedThisFrame) afficherAide = !afficherAide;
        }
#endif
    }

    void OnGUI()
    {
        if (!afficherAide || ControlesLecture.Enregistrement) return;
        const float l = 330f, h = 150f;
        // En bas à DROITE : le bas à gauche est réservé à l'avatar des pieds (CartePressionPieds)
        GUI.Box(new Rect(Screen.width - l - 10, Screen.height - h - 10, l, h),
            "Caméra (" + (suivreDanseur ? "suit le danseur" : "point fixe") + ")\n" +
            "Clic droit + glisser : tourner     Molette : zoom\n" +
            "Clic molette + glisser : déplacer\n" +
            "ZQSD / flèches : déplacer     A / E : bas / haut\n" +
            "1 face  2 profil D  3 dos  4 profil G  5 dessus\n" +
            "F : recentrer     Tab : suivre / fixe\n" +
            "H : masquer cette aide");
    }
}
