using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Commandes de lecture PENDANT le Play (et dans la version navigateur). Tout marche aussi en pause.
//  - en haut à droite, des boutons :
//    · Pause / Lecture (ou touche Espace) ; en pause, la caméra reste libre (on peut tourner autour) ;
//    · « Début : gestes de synchro montrés / sautés » (éditeur seulement). Sautés, la lecture commence (et reprend à chaque
//      boucle) à la fin des gestes de synchronisation (tours de poignet et saut du début, voir ReglagesCaptation.FinSynchro),
//      et la barre de temps commence là. Sur le SITE (fichier options_site.txt écrit par ConstructionWeb), pas de bouton :
//      la synchro est toujours sautée et le temps affiché part de 0 à la fin de la synchro ;
//    · sur le site, certains effets sont retirés (option « retirer » : désactivés et absents des menus) ou seulement cachés
//      des menus (option « cacher » : restent toujours affichés). Dans l'éditeur, rien ne change ;
//    · « Effets visuels : affichés / masqués » : masqués, l'objet Features de la scène est désactivé (mouvement brut) ;
//    · « Choisir les effets... » : une case par effet du mouvement affiché (enfants de Features, noms en clair). Le choix est
//      retenu pour chaque mouvement tant que l'application reste ouverte. Les objets « Correction_... » n'y sont pas : ce ne
//      sont pas des effets mais des corrections de la capture ;
//    · « Réglages... » : un curseur par effet qui en a un (taille, épaisseur, réactivité...), voir ReglagesEffets ;
//    · « Exporter une vidéo... » (version navigateur seulement) : choisir le début et la fin, puis enregistrer. La vue 3D est
//      filmée en temps réel, sans les boutons, puis le navigateur télécharge le fichier (MP4, ou WebM sur Firefox).
//      Voir Assets/Plugins/WebGL/EnregistrementVideo.jslib ;
//    · un rappel court des commandes de la caméra (l'aide complète de CameraSuivi s'ouvre avec H) ;
//  - en bas : une barre de temps (timeline) pour aller directement à un instant du mouvement, en lecture comme en pause.
// Les choix (gestes de synchro, effets) valent pour tous les mouvements, jusqu'au clic suivant.
// S'ajoute tout seul dans les scènes de captation, comme le menu des mouvements ; repart en lecture à chaque changement de scène.
// La pause arrête le temps du jeu (Time.timeScale = 0) : animation, semelles, EMG et features s'arrêtent ensemble.
// La timeline déplace TOUS les personnages animés (le partenaire des duos aussi) au même instant, en secondes depuis le début.
// Les semelles, l'EMG et les features lisent leur temps sur l'Animator : ils suivent sans rien changer chez eux.
public class ControlesLecture : MonoBehaviour
{
    static ControlesLecture instance;
    bool pause;

    /// <summary>Vrai : la lecture saute les gestes de synchronisation du début.</summary>
    public static bool SauterSynchro;
    /// <summary>Vrai dans la version du site (options_site.txt présent).</summary>
    public static bool Site;
    static readonly HashSet<string> effetsRetires = new HashSet<string>(), effetsCaches = new HashSet<string>();
    /// <summary>Vrai : effets visuels masqués (objet Features désactivé), il ne reste que le mouvement.</summary>
    public static bool Brut;
    /// <summary>Vrai pendant l'enregistrement d'une vidéo : les interfaces (boutons, menu, aide) ne se dessinent pas.</summary>
    public static bool Enregistrement => instance != null && instance.etatVideo != EtatVideo.Aucun;

    ReglagesCaptation reglages;
    readonly List<GameObject> effets = new List<GameObject>();   // objet Features (+ carte de pression ajoutée hors Features)
    readonly List<GameObject> listeEffets = new List<GameObject>();   // un objet par effet, pour le choix un par un
    // Choix un par un, par mouvement (nom de scène → nom de l'effet → affiché)
    static readonly Dictionary<string, Dictionary<string, bool>> choixEffets = new Dictionary<string, Dictionary<string, bool>>();
    bool panneauEffets, panneauReglages;
    GUIStyle styleTexte, styleTemps;

    readonly List<Animator> personnages = new List<Animator>();
    Animator principal;          // celui qui donne la durée et l'instant affiché
    bool rechercheFaite;

    // Export vidéo
    enum EtatVideo { Aucun, Depart, EnCours }
    EtatVideo etatVideo;
    bool panneauVideo;
    string texteDebut = "", texteFin = "";
    float videoDebut, videoFin, tPrecedent;
    int imagesAttente;
    string message; float finMessage;
    int formatVideo = -1;   // 0 impossible, 1 MP4, 2 WebM

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern int TC_VideoFormat();
    [DllImport("__Internal")] static extern int TC_VideoDebut(int fps);
    [DllImport("__Internal")] static extern void TC_VideoFin(string nom);
#else
    static int TC_VideoFormat() => 0;
    static int TC_VideoDebut(int fps) => 0;
    static void TC_VideoFin(string nom) { }
#endif

    /// <summary>Temps à utiliser pour lisser une valeur affichée : le vrai temps qui passe quand le jeu est en pause,
    /// pour qu'une valeur se mette à jour après un déplacement dans la timeline pendant la pause.</summary>
    public static float DeltaLissage => Time.timeScale > 0f ? Time.deltaTime : Time.unscaledDeltaTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AjouterAuto()
    {
        if (instance != null || !SceneManager.GetActiveScene().path.StartsWith("Assets/Scenes/Captation")) return;
        Site = DonneesFichiers.Lignes("options_site.txt") != null;
        SauterSynchro = Site || LireOptionSite("sauter_synchro");
        effetsRetires.UnionWith(ListeSite("retirer"));
        effetsCaches.UnionWith(ListeSite("cacher"));
        var objet = new GameObject("ControlesLecture");
        DontDestroyOnLoad(objet);
        instance = objet.AddComponent<ControlesLecture>();
    }

    // Options écrites par l'outil de compilation du site (« nom;1 ») ; absentes dans l'éditeur
    static bool LireOptionSite(string nom)
    {
        var lignes = DonneesFichiers.Lignes("options_site.txt");
        if (lignes == null) return false;
        foreach (var l in lignes)
        {
            var c = l.Split(';');
            if (c.Length >= 2 && c[0].Trim() == nom) return c[1].Trim() == "1";
        }
        return false;
    }

    // Liste de noms d'une option du site (« nom;A,B,C »)
    static IEnumerable<string> ListeSite(string nom)
    {
        var lignes = DonneesFichiers.Lignes("options_site.txt");
        if (lignes == null) yield break;
        foreach (var l in lignes)
        {
            var c = l.Split(';');
            if (c.Length >= 2 && c[0].Trim() == nom)
                foreach (var n in c[1].Split(',')) if (n.Trim().Length > 0) yield return n.Trim();
        }
    }

    // Instant (s) qui s'affiche « 0 » : sur le site, la fin des gestes de synchronisation
    float Origine(float duree)
    {
        float fin = FinSynchro();
        return Site && SauterSynchro && fin > 0f && fin < duree - 1f ? fin : 0f;
    }

    // Fin des gestes de synchronisation de la scène (s), ou -1
    float FinSynchro() => reglages != null ? reglages.FinSynchro : -1f;

    void OnEnable() => SceneManager.sceneLoaded += NouvelleScene;
    void OnDisable() { SceneManager.sceneLoaded -= NouvelleScene; Reprendre(); }

    void NouvelleScene(Scene s, LoadSceneMode m)
    {
        if (etatVideo == EtatVideo.EnCours) TerminerVideo();
        etatVideo = EtatVideo.Aucun;
        Reprendre(); rechercheFaite = false; panneauVideo = false; panneauEffets = false; panneauReglages = false;
    }

    void Reprendre() { pause = false; Time.timeScale = 1f; }

    void Basculer()
    {
        pause = !pause;
        Time.timeScale = pause ? 0f : 1f;
    }

    void Update()
    {
        if (!rechercheFaite || (principal != null && !principal)) ChercherPersonnages();
        AppliquerEffets();

#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        bool saisie = GUIUtility.keyboardControl != 0;   // un champ de texte a le clavier
        if (k != null && etatVideo == EtatVideo.EnCours && k.escapeKey.wasPressedThisFrame) { TerminerVideo(); return; }
        if (k != null && !saisie && etatVideo == EtatVideo.Aucun && k.spaceKey.wasPressedThisFrame) Basculer();
#endif
        if (etatVideo != EtatVideo.Aucun) { SuivreVideo(); return; }

        // Saute les gestes de synchronisation : au début et à chaque fois que le mouvement reboucle
        if (!SauterSynchro || pause) return;
        float fin = FinSynchro();
        if (fin > 0f && Clip(principal, out float duree, out float t) && fin < duree - 1f && t < fin - 0.05f) AllerA(fin);
    }

    // Personnages animés de la scène (Avatar Humanoid avec un contrôleur). Le principal est celui des semelles s'il existe.
    void ChercherPersonnages()
    {
        rechercheFaite = true;
        personnages.Clear();
        principal = null;
        reglages = FindFirstObjectByType<ReglagesCaptation>();
        foreach (var a in FindObjectsByType<Animator>(FindObjectsSortMode.None))
            if (a.isActiveAndEnabled && a.isHuman && a.runtimeAnimatorController != null) personnages.Add(a);
        var semelles = FindFirstObjectByType<InsolePlayback>();
        if (semelles != null && semelles.animator != null && personnages.Contains(semelles.animator)) principal = semelles.animator;
        else if (personnages.Count > 0) principal = personnages[0];

        // Effets visuels : l'objet Features (racine de la scène), plus la carte de pression si elle a été ajoutée hors Features
        effets.Clear();
        listeEffets.Clear();
        GameObject features = null;
        foreach (var racine in SceneManager.GetActiveScene().GetRootGameObjects())
            if (racine.name == "Features") { features = racine; effets.Add(racine); }
        if (features != null)
            foreach (Transform enfant in features.transform)
            {
                if (enfant.name.StartsWith("Correction") || effetsCaches.Contains(enfant.name)) continue;   // caché : reste affiché
                if (effetsRetires.Contains(enfant.name)) { enfant.gameObject.SetActive(false); continue; }   // retiré du site
                listeEffets.Add(enfant.gameObject);
            }
        foreach (var carte in FindObjectsByType<CartePressionPieds>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (features == null || !carte.transform.IsChildOf(features.transform)) { effets.Add(carte.gameObject); listeEffets.Add(carte.gameObject); }

        // Réglages retenus (par effet) : les appliquer aux effets de ce mouvement
        foreach (var e in listeEffets) ReglagesEffets.Appliquer(e);

        // Choix déjà faits pour ce mouvement : les remettre
        if (choixEffets.TryGetValue(SceneManager.GetActiveScene().name, out var choix))
            foreach (var e in listeEffets)
                if (choix.TryGetValue(e.name, out bool afficher) && e.activeSelf != afficher) e.SetActive(afficher);
    }

    // Nom affiché d'un effet (nom de l'objet sous Features)
    static string NomEffet(string objet)
    {
        switch (objet)
        {
            case "Halos_Pieds": return "Halos sous les pieds (appui)";
            case "Carte_Pression": case "CartePression": return "Carte de pression des pieds";
            case "Couleurs_EMG_Bras": return "Couleur des avant-bras (muscles)";
            case "Spirale_PiedMain": return "Spirale du pied à la main";
            case "Fleuve_Energie": return "Flèches d'énergie (pied vers main)";
            case "Pieds_Fixes": return "Pieds fixes au moment de la force";
            case "Oiseau_Main": return "Oiseau sur la main";
            case "Montee_Puissance": return "Montée en puissance vers les mains";
            case "Fil_De_Soie": return "Fil de soie au bout des doigts";
            case "Machine_Soie": return "Roue qui enroule la soie";
            case "Taille_Dantian": return "Anneaux du bassin et des épaules";
            case "Vue_Double": return "Deuxième vue (écran partagé)";
            default: return objet.Replace('_', ' ');
        }
    }

    void ChoisirEffet(GameObject e, bool afficher)
    {
        e.SetActive(afficher);
        string scene = SceneManager.GetActiveScene().name;
        if (!choixEffets.TryGetValue(scene, out var choix)) choixEffets[scene] = choix = new Dictionary<string, bool>();
        choix[e.name] = afficher;
    }

    float PanneauReglages(float x, float y, float largeur)
    {
        const float ligne = 40f;
        var presents = new List<GameObject>();
        foreach (var e in listeEffets) if (e != null && ReglagesEffets.Trouver(e.name) != null) presents.Add(e);
        float h = 8f + presents.Count * ligne;
        GUI.Box(new Rect(x, y, largeur, h), GUIContent.none);
        float yy = y + 4f;
        foreach (var e in presents)
        {
            var r = ReglagesEffets.Trouver(e.name);
            float f = ReglagesEffets.Facteur(e.name);
            GUI.Label(new Rect(x + 8f, yy, largeur - 60f, 20f), $"{r.nom}  ×{f:0.00}" + (e.activeInHierarchy ? "" : "  (masqué)"));
            if (GUI.Button(new Rect(x + largeur - 48f, yy, 40f, 18f), "×1")) f = 1f;
            float voulu = GUI.HorizontalSlider(new Rect(x + 8f, yy + 20f, largeur - 16f, 14f), f, r.min, r.max);
            if (Mathf.Abs(voulu - f) > 0.005f) f = voulu;
            if (Mathf.Abs(f - ReglagesEffets.Facteur(e.name)) > 1e-4f)
            {
                ReglagesEffets.Facteurs[e.name] = f;
                ReglagesEffets.Appliquer(e);
            }
            yy += ligne;
        }
        return y + h + 6f;
    }

    float PanneauEffets(float x, float y, float largeur)
    {
        const float ligne = 22f;
        int n = listeEffets.Count(e => e != null);
        float h = 8f + n * ligne + (Brut ? 20f : 0f);
        GUI.Box(new Rect(x, y, largeur, h), GUIContent.none);
        float yy = y + 4f;
        if (Brut) { GUI.Label(new Rect(x + 8f, yy, largeur - 16f, 20f), "Effets masqués : cliquer sur le bouton au-dessus"); yy += 20f; }
        bool actif = GUI.enabled;
        GUI.enabled = !Brut;   // grisé tant que tous les effets sont masqués
        foreach (var e in listeEffets)
        {
            if (e == null) continue;
            bool afficher = GUI.Toggle(new Rect(x + 8f, yy, largeur - 16f, ligne - 2f), e.activeSelf, " " + NomEffet(e.name));
            if (afficher != e.activeSelf) ChoisirEffet(e, afficher);
            yy += ligne;
        }
        GUI.enabled = actif;
        return y + h + 6f;
    }

    void AppliquerEffets()
    {
        // Features : selon le bouton ; un effet hors Features (carte de pression) : selon le bouton ET son choix un par un
        string scene = SceneManager.GetActiveScene().name;
        foreach (var e in effets)
        {
            if (e == null) continue;
            bool voulu = !Brut;
            if (voulu && e.name != "Features" && choixEffets.TryGetValue(scene, out var choix) && choix.TryGetValue(e.name, out bool afficher))
                voulu = afficher;
            if (e.activeSelf != voulu) e.SetActive(voulu);
        }
    }

    static bool Clip(Animator a, out float duree, out float t)
    {
        duree = t = 0f;
        if (a == null || !a.isActiveAndEnabled) return false;
        var clips = a.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0 || clips[0].clip.length <= 0f) return false;
        duree = clips[0].clip.length;
        t = Mathf.Repeat(a.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f) * duree;
        return true;
    }

    // Place tous les personnages à l'instant t (s) et met leur pose à jour tout de suite (même en pause)
    void AllerA(float t)
    {
        foreach (var a in personnages)
        {
            if (!Clip(a, out float duree, out _)) continue;
            var etat = a.GetCurrentAnimatorStateInfo(0);
            a.Play(etat.fullPathHash, 0, Mathf.Clamp(t, 0f, duree - 0.001f) / duree);
            a.Update(0f);
        }
    }

    // ---------- Export vidéo ----------

    static string Secondes(float s) => s.ToString("0.0", CultureInfo.InvariantCulture);

    static bool LireSecondes(string texte, out float s) =>
        float.TryParse(texte.Replace(',', '.').Replace("s", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out s);

    void OuvrirPanneauVideo(float duree, float t)
    {
        panneauVideo = !panneauVideo;
        if (!panneauVideo) return;
        float fin = FinSynchro(), o = Origine(duree);
        if (texteDebut == "") texteDebut = Secondes((SauterSynchro && fin > 0f ? fin : 0f) - o);
        if (texteFin == "") texteFin = Secondes(duree - o);
    }

    void LancerVideo()
    {
        if (!Clip(principal, out float duree, out _)) return;
        if (!LireSecondes(texteDebut, out videoDebut) || !LireSecondes(texteFin, out videoFin))
        { Message("Début et fin : des secondes, par exemple 6.5"); return; }
        float o = Origine(duree);   // temps affichés → temps du mouvement
        videoDebut += o; videoFin += o;
        videoDebut = Mathf.Clamp(videoDebut, 0f, duree);
        videoFin = Mathf.Clamp(videoFin, 0f, duree);
        if (videoFin - videoDebut < 0.5f) { Message("La fin doit venir au moins 0,5 s après le début."); return; }
        GUIUtility.keyboardControl = 0;
        AllerA(videoDebut);
        Reprendre();
        etatVideo = EtatVideo.Depart;
        imagesAttente = 3;   // laisse les effets se remettre à l'instant choisi avant de filmer
    }

    void SuivreVideo()
    {
        if (!Clip(principal, out float duree, out float t)) { TerminerVideo(); return; }
        if (etatVideo == EtatVideo.Depart)
        {
            if (--imagesAttente > 0) return;
            if (TC_VideoDebut(30) == 0) { etatVideo = EtatVideo.Aucun; Message("Ce navigateur ne sait pas enregistrer de vidéo."); return; }
            etatVideo = EtatVideo.EnCours;
            tPrecedent = t;
            return;
        }
        // Fin atteinte, ou le mouvement a rebouclé (fin = durée du mouvement)
        if (t >= videoFin || t < tPrecedent - 0.5f) TerminerVideo();
        tPrecedent = t;
    }

    void TerminerVideo()
    {
        if (etatVideo == EtatVideo.EnCours)
        {
            float o = Clip(principal, out float d, out _) ? Origine(d) : 0f;
            string nom = $"{SceneManager.GetActiveScene().name}_{Secondes(videoDebut - o)}-{Secondes(videoFin - o)}s";
            TC_VideoFin(nom);
            Message("Vidéo terminée : le navigateur la télécharge (dossier Téléchargements).");
        }
        etatVideo = EtatVideo.Aucun;
    }

    void Message(string texte) { message = texte; finMessage = Time.unscaledTime + 6f; }

    // ---------- Interface ----------

    void OnGUI()
    {
        if (etatVideo != EtatVideo.Aucun) return;   // rien à l'écran pendant l'enregistrement

        const float largeur = 300f, marge = 10f;
        float x = Screen.width - largeur - marge;
        if (styleTexte == null)
        {
            styleTexte = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 12, wordWrap = true };
            styleTemps = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, fontSize = 13 };
            styleTemps.normal.textColor = Color.white;
        }
        Clip(principal, out float duree, out float t);

        if (GUI.Button(new Rect(x, marge, largeur, 30f), pause ? "Lecture  (Espace)" : "Pause  (Espace)")) Basculer();
        float bas = marge + 36f;
        if (FinSynchro() > 0f && !Site)
        {
            if (GUI.Button(new Rect(x, bas, largeur, 26f), SauterSynchro ? "Début : gestes de synchro sautés" : "Début : gestes de synchro montrés"))
                SauterSynchro = !SauterSynchro;
            bas += 30f;
        }
        if (GUI.Button(new Rect(x, bas, largeur, 26f), Brut ? "Effets visuels : masqués (mouvement brut)" : "Effets visuels : affichés"))
            Brut = !Brut;
        bas += 30f;
        if (listeEffets.Count > 0)
        {
            if (GUI.Button(new Rect(x, bas, largeur, 26f), panneauEffets ? "Choisir les effets  ▲" : "Choisir les effets...  ▼"))
            { panneauEffets = !panneauEffets; if (panneauEffets) { panneauVideo = false; panneauReglages = false; } }
            bas += 30f;
            if (panneauEffets) bas = PanneauEffets(x, bas, largeur);
        }
        bool reglables = false;
        foreach (var e in listeEffets) if (e != null && ReglagesEffets.Trouver(e.name) != null) reglables = true;
        if (reglables)
        {
            if (GUI.Button(new Rect(x, bas, largeur, 26f), panneauReglages ? "Réglages  ▲" : "Réglages...  ▼"))
            { panneauReglages = !panneauReglages; if (panneauReglages) { panneauVideo = false; panneauEffets = false; } }
            bas += 30f;
            if (panneauReglages) bas = PanneauReglages(x, bas, largeur);
        }

        if (formatVideo < 0) formatVideo = TC_VideoFormat();
        if (formatVideo > 0 && duree > 0f)
        {
            if (GUI.Button(new Rect(x, bas, largeur, 26f), panneauVideo ? "Exporter une vidéo  ▲" : "Exporter une vidéo...  ▼"))
            { OuvrirPanneauVideo(duree, t); if (panneauVideo) { panneauEffets = false; panneauReglages = false; } }
            bas += 30f;
            if (panneauVideo) bas = PanneauVideo(x, bas, largeur, duree, t);
        }

        GUI.Box(new Rect(x, bas, largeur, 108f),
            "Caméra (aussi en pause)\n" +
            "Clic droit + glisser : tourner autour\n" +
            "Molette : zoom     1 à 5 : vues prédéfinies\n" +
            "Clic molette + glisser : déplacer\n" +
            "Barre du bas : aller à un instant\n" +
            "H : aide complète", styleTexte);
        bas += 114f;

        if (message != null && Time.unscaledTime < finMessage) GUI.Box(new Rect(x, bas, largeur, 40f), message, styleTexte);

        DessinerTimeline(duree, t);
    }

    float PanneauVideo(float x, float y, float largeur, float duree, float t)
    {
        const float h = 150f;
        GUI.Box(new Rect(x, y, largeur, h), GUIContent.none);
        float l = x + 8f, w = largeur - 16f;
        float o = Origine(duree);
        GUI.Label(new Rect(l, y + 4f, w, 20f), $"Partie du mouvement à filmer (en secondes, 0 à {duree - o:0.0})");

        GUI.Label(new Rect(l, y + 28f, 40f, 22f), "Début");
        texteDebut = GUI.TextField(new Rect(l + 44f, y + 28f, 70f, 22f), texteDebut);
        if (GUI.Button(new Rect(l + 120f, y + 28f, w - 120f, 22f), "= instant affiché")) texteDebut = Secondes(t - o);

        GUI.Label(new Rect(l, y + 54f, 40f, 22f), "Fin");
        texteFin = GUI.TextField(new Rect(l + 44f, y + 54f, 70f, 22f), texteFin);
        if (GUI.Button(new Rect(l + 120f, y + 54f, w - 120f, 22f), "= instant affiché")) texteFin = Secondes(t - o);

        GUI.Label(new Rect(l, y + 78f, w, 36f),
            $"Filmé tel qu'affiché (caméra, effets), en {(formatVideo == 1 ? "MP4" : "WebM")}. Échap : arrêter avant la fin.");
        if (GUI.Button(new Rect(l, y + 116f, w, 28f), "Enregistrer la vidéo")) LancerVideo();
        return y + h + 6f;
    }

    void DessinerTimeline(float duree, float t)
    {
        if (duree <= 0f) return;

        // Bande du bas, à droite de la carte de pression (en bas à gauche, environ un quart de la hauteur de l'écran de large)
        float gauche = Mathf.Min(Screen.height * 0.25f + 30f, Screen.width * 0.4f);
        float droite = Screen.width - 20f;
        float y = Screen.height - 34f;
        GUI.Box(new Rect(gauche - 8f, y - 8f, droite - gauche + 16f, 34f), GUIContent.none);

        float largeurTemps = 110f;
        float o = Origine(duree);   // sur le site : 0 à la fin de la synchro
        GUI.Label(new Rect(droite - largeurTemps, y - 2f, largeurTemps, 22f), $"{Mathf.Max(0f, t - o):0.0} s / {duree - o:0.0} s", styleTemps);

        // Gestes de synchronisation sautés : la barre commence à leur fin
        float fin = FinSynchro();
        float debut = SauterSynchro && fin > 0f && fin < duree - 1f ? fin : 0f;
        var barre = new Rect(gauche, y + 4f, droite - gauche - largeurTemps - 10f, 16f);

        // Partie choisie pour la vidéo, en bleu sous la barre
        if (panneauVideo && LireSecondes(texteDebut, out float a) && LireSecondes(texteFin, out float b) && b > a)
        {
            float xa = barre.x + barre.width * Mathf.InverseLerp(debut, duree, a + o);
            float xb = barre.x + barre.width * Mathf.InverseLerp(debut, duree, b + o);
            var couleur = GUI.color;
            GUI.color = new Color(0.3f, 0.6f, 1f, 0.8f);
            GUI.DrawTexture(new Rect(xa, y + 18f, Mathf.Max(2f, xb - xa), 4f), Texture2D.whiteTexture);
            GUI.color = couleur;
        }

        GUI.changed = false;
        float voulu = GUI.HorizontalSlider(barre, Mathf.Max(t, debut), debut, duree);
        if (GUI.changed && Mathf.Abs(voulu - t) > 0.0005f) AllerA(voulu);
    }
}
