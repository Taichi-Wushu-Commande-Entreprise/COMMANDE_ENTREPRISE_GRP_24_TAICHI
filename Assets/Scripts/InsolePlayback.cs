using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Playables;

// Relecture d'un enregistrement de semelles Moticon OpenGo, synchronisé sur l'Animator ou sur une Timeline.
// Source de données uniquement : aucun effet visuel ici (les effets lisent les propriétés publiques).
public class InsolePlayback : MonoBehaviour
{
    [Header("Fichier (dans Assets/StreamingAssets)")]
    public string fileName = "MarcoTestFinal.txt";

    [Header("Colonnes (index à partir de 0)")]
    public int timeColumn = 0;
    public int leftForceColumn = 1;
    public int rightForceColumn = 2;
    [Tooltip("1 si le temps est en secondes, 0.001 s'il est en millisecondes")]
    public float timeUnit = 1f;

    [Header("Centre de pression (COP) — optionnel")]
    [Tooltip("Lire le COP. Dans l'export Moticon complet (51 colonnes) : G = 24/25, D = 49/50")]
    public bool readCOP = true;
    public int leftCopXColumn = 24;
    public int leftCopYColumn = 25;
    public int rightCopXColumn = 49;
    public int rightCopYColumn = 50;
    [Tooltip("Coché (recommandé) : dans les fichiers Moticon, la colonne « X » est l'axe TALON → ORTEILS et la colonne « Y » " +
             "l'axe INTÉRIEUR/EXTÉRIEUR (vérifié en reconstituant la position des 16 capteurs à partir des données). " +
             "Décoché : ancien comportement (X pris comme axe latéral).")]
    public bool moticonXIsLength = true;
    [Tooltip("Sous cette part du poids du corps, le pied est considéré en l'air : le COP est figé (il serait bruité)")]
    [Range(0f, 0.5f)] public float copMinNorm = 0.05f;

    [Header("Carte de pression (16 capteurs par semelle) — optionnel")]
    [Tooltip("Lire les 16 pressions de chaque semelle (export Moticon complet). Sert à l'avatar de pied à l'écran.")]
    public bool readPressureMap = true;
    [Tooltip("Colonne de 'left pressure 1' (les 16 capteurs se suivent)")]
    public int leftPressureFirstColumn = 1;
    [Tooltip("Colonne de 'right pressure 1' (les 16 capteurs se suivent)")]
    public int rightPressureFirstColumn = 26;

    [Header("Synchronisation")]
    [Tooltip("Animator du personnage : sert à trouver les os des pieds (et donne le temps si aucune Timeline n'est renseignée)")]
    public Animator animator;
    [Tooltip("Si renseigné, le temps vient de cette Timeline (PlayableDirector) au lieu de l'Animator")]
    public PlayableDirector timeline;
    [Tooltip("Décalage (s) entre le début de l'animation et le début du fichier Moticon")]
    public float offsetSeconds = 0f;

    [Header("Synchronisation automatique sur le saut")]
    [Tooltip("Repère le saut dans les semelles ET dans l'animation, puis calcule Offset Seconds pour aligner les réceptions")]
    public bool autoSyncOnJump = true;
    [Tooltip("Durée (s) analysée au début de chaque enregistrement pour trouver le saut")]
    public float jumpSearchWindow = 20f;
    [Tooltip("Semelles : en dessous de cette part du poids du corps (SOMME des deux pieds, filtrée), on est en l'air")]
    [Range(0.01f, 0.5f)] public float jumpForceThresholdNorm = 0.25f;
    [Tooltip("Mocap : hauteur (m) que les deux pieds doivent dépasser au-dessus du sol pour compter comme « en l'air »")]
    public float jumpHeightThreshold = 0.05f;
    [Tooltip("Durée minimale (s) d'une phase en l'air (évite de confondre avec un simple pas)")]
    public float minFlightDuration = 0.15f;
    [Tooltip("Mocap : au-delà de cette durée (s) ce n'est pas un saut (personnage reporté dont les pieds flottent debout)")]
    public float maxFlightDuration = 1f;
    [Tooltip("Ajustement fin (s) ajouté au décalage calculé automatiquement")]
    public float syncFineTune = 0f;

    [Header("Lissage")]
    public float smoothing = 15f;

    [Header("Debug")]
    public bool showDebug = true;

    // Valeurs disponibles pour les effets
    // Réception du saut de synchronisation dans l'animation (s), -1 s'il n'a pas été trouvé
    public float MocapJumpLanding { get; private set; } = -1f;

    public float LeftForceN  { get; private set; }   // en newtons
    public float RightForceN { get; private set; }
    public float LeftNorm    { get; private set; }   // 0..1 environ (part du poids du corps)
    public float RightNorm   { get; private set; }

    // COP normalisé par la semelle, chacun dans [-0.5 ; +0.5] :
    //   x = intérieur / extérieur (+ = côté intérieur, celui du gros orteil, pour les DEUX pieds),
    //   y = talon (-0.5) → bout du pied (+0.5).
    public Vector2 LeftCOP  { get; private set; }
    public Vector2 RightCOP { get; private set; }
    public bool HasCOP { get; private set; }          // vrai si au moins une valeur de COP a été lue

    // Étendue habituelle du COP sur toute la prise (5e et 95e centiles, pied chargé uniquement).
    // Sert aux effets qui veulent « étirer » le petit déplacement réel du COP sur toute la longueur du pied.
    public Vector2 LeftCopP05  { get; private set; } = new(-0.5f, -0.5f);
    public Vector2 LeftCopP95  { get; private set; } = new( 0.5f,  0.5f);
    public Vector2 RightCopP05 { get; private set; } = new(-0.5f, -0.5f);
    public Vector2 RightCopP95 { get; private set; } = new( 0.5f,  0.5f);

    // ---- Carte de pression ----
    public const int SensorCount = 16;
    public bool HasPressureMap { get; private set; }
    // Pressions courantes (N/cm²), lissées comme les forces. Ne pas modifier les tableaux.
    public float[] LeftPressures  { get; } = new float[SensorCount];
    public float[] RightPressures { get; } = new float[SensorCount];
    // Position de chaque capteur dans le même repère que le COP (x = intérieur +, y = orteils +) et surface (cm²)
    public Vector2[] SensorPositions { get; private set; } = (Vector2[])DefaultSensorPositions.Clone();
    public float[] SensorAreas { get; private set; } = (float[])DefaultSensorAreas.Clone();
    // Pression « forte » de la prise (99e centile, N/cm²) : sert à normaliser les couleurs
    public float PressureMax { get; private set; } = 10f;

    // Disposition de secours (semelle Moticon taille 6), reconstituée à partir de MarcoTestFinal.txt
    static readonly Vector2[] DefaultSensorPositions =
    {
        new( 0.109f, -0.403f), new(-0.166f, -0.417f), new( 0.089f, -0.265f), new(-0.225f, -0.288f),
        new( 0.061f, -0.125f), new(-0.273f, -0.152f), new( 0.243f,  0.080f), new(-0.392f, -0.012f),
        new( 0.274f,  0.256f), new( 0.064f,  0.241f), new(-0.116f,  0.226f), new(-0.295f,  0.207f),
        new(-0.462f,  0.170f), new( 0.178f,  0.413f), new(-0.082f,  0.408f), new(-0.313f,  0.359f),
    };
    static readonly float[] DefaultSensorAreas =
        { 11.3f, 10.1f, 12.2f, 12.0f, 12.0f, 11.9f, 16.5f, 16.6f, 14.3f, 11.4f, 11.4f, 11.6f, 9.4f, 9.3f, 11.5f, 5.9f };

    readonly List<float> times = new(), left = new(), right = new();
    // COP par échantillon ; NaN quand la cellule est vide (pied non chargé, perte de signal…)
    readonly List<Vector2> leftCop = new(), rightCop = new();
    // COP brut du fichier (colonnes X, Y telles quelles) : sert à reconstituer la position des capteurs
    readonly List<Vector2> leftCopRaw = new(), rightCopRaw = new();
    // 16 pressions par échantillon ; NaN quand la cellule est vide
    readonly List<float[]> leftP = new(), rightP = new();
    float bodyWeightN = 1f;

    void Start()
    {
        Load(fileName);   // chemin sous StreamingAssets (lu aussi dans la version navigateur : DonneesFichiers)
        if (autoSyncOnJump && times.Count > 0 && animator != null) AutoSyncOnJump();
    }

    // ---------------------------------------------------------------------
    // Synchronisation sur le saut : on aligne l'instant de RÉCEPTION
    // (impact net, plus précis que le décollage) dans les deux enregistrements.
    // ---------------------------------------------------------------------
    void AutoSyncOnJump()
    {
        if (!FindMoticonJump(out float tOffM, out float tLandM))
        {
            Debug.LogWarning("Synchro saut : aucun saut trouvé dans les semelles. Offset Seconds manuel conservé.");
            return;
        }
        if (!FindMocapJump(out float tOffA, out float tLandA))
        {
            Debug.LogWarning($"Synchro saut : saut semelles trouvé (réception {tLandM:F2} s) mais pas dans l'animation. " +
                             "Offset Seconds manuel conservé.");
            return;
        }

        // On veut : temps fichier à la réception = temps animation à la réception + offset + times[0]
        offsetSeconds = (tLandM - times[0]) - tLandA + syncFineTune;
        MocapJumpLanding = tLandA;

        float flightM = tLandM - tOffM, flightA = tLandA - tOffA;
        Debug.Log($"Synchro saut : semelles {tOffM:F2}→{tLandM:F2} s (vol {flightM:F2} s), " +
                  $"animation {tOffA:F2}→{tLandA:F2} s (vol {flightA:F2} s) → Offset Seconds = {offsetSeconds:F3} s");
        if (Mathf.Abs(flightM - flightA) > 0.1f)
            Debug.LogWarning("Synchro saut : les durées de vol diffèrent de plus de 0,1 s, vérifiez la détection (seuils).");
    }

    // Semelles : première période où la force TOTALE (gauche + droite) est presque nulle.
    // La somme est filtrée par une médiane sur 5 échantillons : en l'air, une semelle renvoie
    // parfois des pics isolés (jusqu'à ~180 N dans MarcoTest1) qui couperaient la phase de vol.
    bool FindMoticonJump(out float takeoff, out float landing)
    {
        takeoff = landing = 0f;
        float threshold = jumpForceThresholdNorm * bodyWeightN;
        float tEnd = times[0] + jumpSearchWindow;
        int n = times.Count;
        var window = new float[5];
        int start = -1;
        for (int i = 0; i < n && times[i] <= tEnd; i++)
        {
            for (int k = 0; k < 5; k++)
            {
                int j = Mathf.Clamp(i + k - 2, 0, n - 1);
                window[k] = left[j] + right[j];
            }
            System.Array.Sort(window);
            bool inAir = window[2] < threshold;
            if (inAir && start < 0) start = i;
            else if (!inAir && start >= 0)
            {
                if (times[i] - times[start] >= minFlightDuration) { takeoff = times[start]; landing = times[i]; return true; }
                start = -1;
            }
        }
        return false;
    }

    // Animation : on « rejoue » le début du clip image par image et on suit la hauteur du pied le plus bas
    bool FindMocapJump(out float takeoff, out float landing)
    {
        takeoff = landing = 0f;
        Transform fl = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform fr = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        if (fl == null || fr == null) return false;

        const float step = 1f / 120f;
        var h = new List<float>();

        if (timeline != null)
        {
            // --- Mode Timeline : on place la tête de lecture à chaque instant et on évalue la pose ---
            if (!timeline.playableGraph.IsValid()) timeline.RebuildGraph();
            double timeBefore = timeline.time;
            float window = Mathf.Min(jumpSearchWindow, (float)timeline.duration);
            for (float t = 0f; t <= window; t += step)
            {
                timeline.time = t;
                timeline.Evaluate();
                h.Add(Mathf.Min(fl.position.y, fr.position.y));
            }
            timeline.time = timeBefore;   // retour à l'instant de départ
            timeline.Evaluate();
        }
        else
        {
            // --- Mode Animator Controller ---
            animator.Update(0f);   // s'assure que l'Animator a démarré son état par défaut
            var clips = animator.GetCurrentAnimatorClipInfo(0);
            if (clips.Length == 0) return false;
            float length = clips[0].clip.length;
            int stateHash = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;

            // Root motion coupé pendant l'analyse : sinon le déplacement vertical du saut serait
            // transféré à l'objet racine et n'apparaîtrait pas sur les os.
            bool rootMotion = animator.applyRootMotion;
            animator.applyRootMotion = false;

            float window = Mathf.Min(jumpSearchWindow, length);
            for (float t = 0f; t <= window; t += step)
            {
                animator.Play(stateHash, 0, t / length);
                animator.Update(0f);
                h.Add(Mathf.Min(fl.position.y, fr.position.y));
            }

            // Retour au début du clip, comme si rien ne s'était passé
            animator.Play(stateHash, 0, 0f);
            animator.Update(0f);
            animator.applyRootMotion = rootMotion;
        }

        if (h.Count < 2) return false;

        // Niveau du sol = 10e percentile de la hauteur du pied le plus bas
        var sorted = new List<float>(h);
        sorted.Sort();
        float groundY = sorted[sorted.Count / 10];
        float threshold = groundY + jumpHeightThreshold;

        int start = -1;
        for (int i = 0; i < h.Count; i++)
        {
            bool inAir = h[i] > threshold;
            if (inAir && start < 0) start = i;
            else if (!inAir && start >= 0)
            {
                // Un vrai saut part du sol (pas déjà « en l'air » à la première image) et reste bref
                float vol = (i - start) * step;
                if (start > 0 && vol >= minFlightDuration && vol <= maxFlightDuration)
                { takeoff = start * step; landing = i * step; return true; }
                start = -1;
            }
        }
        return false;
    }

    void Load(string relatif)
    {
        var lignes = DonneesFichiers.Lignes(relatif);
        if (lignes == null) { Debug.LogError($"Fichier introuvable : {DonneesFichiers.Chemin(relatif)}"); return; }

        int copCount = 0;
        foreach (var rawLine in lignes)
        {
            // Pas de Trim() global : il supprimerait les tabulations finales et décalerait les colonnes vides
            var line = rawLine.TrimEnd('\r', '\n');
            if (line.Trim().Length == 0 || line.TrimStart().StartsWith("#")) continue;

            // Détection du séparateur (tabulation, point-virgule ou virgule)
            string[] cols;
            if (line.Contains('\t'))      cols = line.Split('\t');
            else if (line.Contains(';'))  cols = line.Replace(',', '.').Split(';');
            else                          cols = line.Split(',');

            if (!TryGet(cols, timeColumn, out float t) ||
                !TryGet(cols, leftForceColumn, out float l) ||
                !TryGet(cols, rightForceColumn, out float r))
                continue; // ligne d'en-tête ou incomplète

            times.Add(t * timeUnit);
            left.Add(l);
            right.Add(r);

            // COP : facultatif, une cellule vide donne NaN (ne bloque pas la ligne)
            Vector2 lRaw = new(float.NaN, float.NaN), rRaw = new(float.NaN, float.NaN);
            if (readCOP)
            {
                if (TryGet(cols, leftCopXColumn,  out float lx) && TryGet(cols, leftCopYColumn,  out float ly)) { lRaw = new Vector2(lx, ly); copCount++; }
                if (TryGet(cols, rightCopXColumn, out float rx) && TryGet(cols, rightCopYColumn, out float ry)) { rRaw = new Vector2(rx, ry); copCount++; }
            }
            leftCopRaw.Add(lRaw);
            rightCopRaw.Add(rRaw);
            leftCop.Add(ToFootFrame(lRaw));
            rightCop.Add(ToFootFrame(rRaw));

            // 16 pressions par semelle (une case vide donne NaN)
            if (readPressureMap)
            {
                leftP.Add(ReadPressures(cols, leftPressureFirstColumn));
                rightP.Add(ReadPressures(cols, rightPressureFirstColumn));
            }
        }

        if (times.Count == 0) { Debug.LogError("Aucune donnée lue : vérifiez les index de colonnes."); return; }

        // Poids du corps estimé = moyenne de (gauche + droite) sur toute la prise
        double sum = 0;
        for (int i = 0; i < left.Count; i++) sum += left[i] + right[i];
        bodyWeightN = Mathf.Max(1f, (float)(sum / left.Count));

        HasCOP = copCount > 0;
        if (HasCOP)
        {
            CopPercentiles(leftCop,  left,  out Vector2 l05, out Vector2 l95);
            CopPercentiles(rightCop, right, out Vector2 r05, out Vector2 r95);
            LeftCopP05 = l05; LeftCopP95 = l95; RightCopP05 = r05; RightCopP95 = r95;
            Debug.Log($"Moticon : COP talon → orteils habituel (−0.5 … +0.5) — gauche {l05.y:+0.00;-0.00} → {l95.y:+0.00;-0.00}, " +
                      $"droite {r05.y:+0.00;-0.00} → {r95.y:+0.00;-0.00}");
        }
        if (readPressureMap) PreparePressureMap();
        if (readCOP && !HasCOP)
            Debug.LogWarning("Moticon : aucune colonne COP trouvée (fichier simplifié ?). Le halo restera sous la cheville.");

        Debug.Log($"Moticon : {times.Count} échantillons, {times[0]:F2}s → {times[^1]:F2}s, poids estimé {bodyWeightN:F0} N, COP {(HasCOP ? "oui" : "non")}");
    }

    // Passe du repère du fichier (colonnes X, Y) au repère du pied (x = intérieur/extérieur, y = talon → orteils)
    Vector2 ToFootFrame(Vector2 raw)
    {
        if (float.IsNaN(raw.x) || !moticonXIsLength) return raw;
        return new Vector2(raw.y, raw.x);
    }

    static float[] ReadPressures(string[] cols, int first)
    {
        var p = new float[SensorCount];
        for (int i = 0; i < SensorCount; i++)
            p[i] = TryGet(cols, first + i, out float v) ? v : float.NaN;
        return p;
    }

    // ---------------------------------------------------------------------
    // Carte de pression : on retrouve la SURFACE et la POSITION de chaque capteur à partir des données.
    //  1) force totale = Σ surface_i × pression_i            → moindres carrés sur toutes les lignes : surfaces
    //  2) COP × Σ(surface_i × pression_i) = Σ(surface_i × pression_i × position_i) → moindres carrés : positions
    // Sur MarcoTestFinal l'ajustement est exact (erreur sur le COP ≈ 0) : c'est la formule utilisée par Moticon.
    // Si l'ajustement échoue (fichier différent), on garde la disposition de secours.
    // ---------------------------------------------------------------------
    void PreparePressureMap()
    {
        if (leftP.Count != times.Count) return;
        HasPressureMap = HasAnyPressure(leftP) || HasAnyPressure(rightP);
        if (!HasPressureMap) { Debug.LogWarning("Moticon : colonnes de pression introuvables, pas de carte de pression."); return; }

        // Pression « forte » de la prise pour les couleurs (99e centile des valeurs non nulles)
        var all = new List<float>();
        foreach (var list in new[] { leftP, rightP })
            foreach (var row in list)
                foreach (float v in row)
                    if (!float.IsNaN(v) && v > 0.05f) all.Add(v);
        if (all.Count > 0) { all.Sort(); PressureMax = Mathf.Max(0.5f, all[Mathf.FloorToInt(0.99f * (all.Count - 1))]); }

        // Disposition des capteurs, pied gauche et pied droit séparément, puis moyenne des ajustements réussis
        var sumPos = new Vector2[SensorCount]; var sumArea = new float[SensorCount]; int ok = 0;
        string detail = "";
        foreach (var (pList, force, copRaw, nom) in new[] { (leftP, left, leftCopRaw, "gauche"), (rightP, right, rightCopRaw, "droite") })
        {
            if (FitSensorLayout(pList, force, copRaw, out Vector2[] pos, out float[] area, out float err))
            {
                for (int i = 0; i < SensorCount; i++) { sumPos[i] += pos[i]; sumArea[i] += area[i]; }
                ok++;
            }
            detail += $" {nom} : erreur COP {err:F4} ;";
        }
        if (ok > 0)
        {
            var positions = new Vector2[SensorCount]; var areas = new float[SensorCount];
            for (int i = 0; i < SensorCount; i++) { positions[i] = sumPos[i] / ok; areas[i] = sumArea[i] / ok; }
            SensorPositions = positions; SensorAreas = areas;
            Debug.Log($"Moticon : position des 16 capteurs reconstituée à partir des données ({detail} pression forte {PressureMax:F1} N/cm²).");
        }
        else
            Debug.LogWarning($"Moticon : reconstitution des capteurs imprécise ({detail}), disposition de secours utilisée.");
    }

    static bool HasAnyPressure(List<float[]> list)
    {
        foreach (var row in list) foreach (float v in row) if (!float.IsNaN(v)) return true;
        return false;
    }

    bool FitSensorLayout(List<float[]> pList, List<float> force, List<Vector2> copRaw,
                         out Vector2[] positions, out float[] areas, out float meanError)
    {
        positions = null; areas = null; meanError = float.NaN;
        const int n = SensorCount;
        var rows = new List<int>();
        for (int r = 0; r < pList.Count; r++)
        {
            if (force[r] < 50f || float.IsNaN(copRaw[r].x)) continue;
            bool complete = true;
            foreach (float v in pList[r]) if (float.IsNaN(v)) { complete = false; break; }
            if (complete) rows.Add(r);
        }
        if (rows.Count < 200) return false;

        // 1) Surfaces
        var ata = new double[n, n]; var atb = new double[n];
        foreach (int r in rows) Accumulate(ata, atb, pList[r], 1.0, force[r]);
        double[] a = Solve(ata, atb);
        if (a == null) return false;

        // 2) Positions (X puis Y du fichier)
        var w = new double[n];
        var ataW = new double[n, n]; var atbX = new double[n]; var atbY = new double[n];
        foreach (int r in rows)
        {
            double s = 0;
            for (int i = 0; i < n; i++) { w[i] = a[i] * pList[r][i]; s += w[i]; }
            if (s <= 1e-6) continue;
            for (int i = 0; i < n; i++)
            {
                atbX[i] += w[i] * copRaw[r].x * s;
                atbY[i] += w[i] * copRaw[r].y * s;
                for (int j = 0; j < n; j++) ataW[i, j] += w[i] * w[j];
            }
        }
        double[] bx = Solve((double[,])ataW.Clone(), atbX);
        double[] by = Solve(ataW, atbY);
        if (bx == null || by == null) return false;

        // Contrôle : on recalcule le COP avec la disposition trouvée et on mesure l'écart moyen
        double errSum = 0;
        foreach (int r in rows)
        {
            double s = 0, px = 0, py = 0;
            for (int i = 0; i < n; i++) { double wi = a[i] * pList[r][i]; s += wi; px += wi * bx[i]; py += wi * by[i]; }
            if (s <= 1e-6) continue;
            errSum += System.Math.Abs(px / s - copRaw[r].x) + System.Math.Abs(py / s - copRaw[r].y);
        }
        meanError = (float)(errSum / (2 * rows.Count));
        if (meanError > 0.02f) return false;

        positions = new Vector2[n]; areas = new float[n];
        for (int i = 0; i < n; i++)
        {
            positions[i] = ToFootFrame(new Vector2((float)bx[i], (float)by[i]));
            areas[i] = (float)a[i];
        }
        return true;
    }

    // Ajoute une ligne (x, cible) aux équations normales AᵀA et Aᵀb
    static void Accumulate(double[,] ata, double[] atb, float[] x, double scale, double target)
    {
        int n = atb.Length;
        for (int i = 0; i < n; i++)
        {
            double xi = x[i] * scale;
            atb[i] += xi * target;
            for (int j = 0; j < n; j++) ata[i, j] += xi * x[j] * scale;
        }
    }

    // Résout M·s = b (élimination de Gauss avec pivot partiel). Renvoie null si le système est singulier.
    static double[] Solve(double[,] m, double[] b)
    {
        int n = b.Length;
        b = (double[])b.Clone();
        double trace = 0; for (int i = 0; i < n; i++) trace += m[i, i];
        for (int i = 0; i < n; i++) m[i, i] += 1e-12 * trace;   // très légère régularisation
        for (int c = 0; c < n; c++)
        {
            int piv = c;
            for (int r = c + 1; r < n; r++) if (System.Math.Abs(m[r, c]) > System.Math.Abs(m[piv, c])) piv = r;
            if (System.Math.Abs(m[piv, c]) < 1e-12) return null;
            if (piv != c)
            {
                for (int k = 0; k < n; k++) (m[c, k], m[piv, k]) = (m[piv, k], m[c, k]);
                (b[c], b[piv]) = (b[piv], b[c]);
            }
            for (int r = c + 1; r < n; r++)
            {
                double f = m[r, c] / m[c, c];
                if (f == 0) continue;
                for (int k = c; k < n; k++) m[r, k] -= f * m[c, k];
                b[r] -= f * b[c];
            }
        }
        var s = new double[n];
        for (int r = n - 1; r >= 0; r--)
        {
            double acc = b[r];
            for (int k = r + 1; k < n; k++) acc -= m[r, k] * s[k];
            s[r] = acc / m[r, r];
        }
        return s;
    }

    // 5e et 95e centiles du COP (x et y séparément), seulement quand le pied porte assez de poids
    void CopPercentiles(List<Vector2> cop, List<float> force, out Vector2 p05, out Vector2 p95)
    {
        var xs = new List<float>(); var ys = new List<float>();
        float minForce = copMinNorm * bodyWeightN;
        for (int i = 0; i < cop.Count; i++)
            if (!float.IsNaN(cop[i].x) && force[i] >= minForce) { xs.Add(cop[i].x); ys.Add(cop[i].y); }
        if (xs.Count < 10) { p05 = new Vector2(-0.5f, -0.5f); p95 = new Vector2(0.5f, 0.5f); return; }
        xs.Sort(); ys.Sort();
        int a = Mathf.FloorToInt(0.05f * (xs.Count - 1)), b = Mathf.CeilToInt(0.95f * (xs.Count - 1));
        p05 = new Vector2(xs[a], ys[a]);
        p95 = new Vector2(xs[b], ys[b]);
    }

    static bool TryGet(string[] cols, int i, out float v)
    {
        v = 0f;
        return i >= 0 && i < cols.Length &&
               float.TryParse(cols[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }

    void Update()
    {
        if (times.Count == 0 || (animator == null && timeline == null)) return;

        float t = CurrentAnimationTime() + offsetSeconds + times[0];
        Sample(t, out float l, out float r, out int lo, out int hi, out float a);

        float k = 1f - Mathf.Exp(-smoothing * ControlesLecture.DeltaLissage);   // temps réel en pause : suit la timeline
        LeftForceN  = Mathf.Lerp(LeftForceN,  l, k);
        RightForceN = Mathf.Lerp(RightForceN, r, k);
        LeftNorm  = LeftForceN  / bodyWeightN;
        RightNorm = RightForceN / bodyWeightN;

        if (HasCOP)
        {
            // Le COP n'est mis à jour que si le pied porte assez de poids ; sinon il reste à sa dernière position
            if (LeftNorm >= copMinNorm  && TrySampleCop(leftCop,  lo, hi, a, out Vector2 lc)) LeftCOP  = Vector2.Lerp(LeftCOP,  lc, k);
            if (RightNorm >= copMinNorm && TrySampleCop(rightCop, lo, hi, a, out Vector2 rc)) RightCOP = Vector2.Lerp(RightCOP, rc, k);
        }

        if (HasPressureMap)
        {
            SamplePressures(leftP,  lo, hi, a, k, LeftPressures);
            SamplePressures(rightP, lo, hi, a, k, RightPressures);
        }
    }

    // Interpole les 16 pressions entre deux lignes (case vide = 0) et les lisse dans le temps
    static void SamplePressures(List<float[]> list, int lo, int hi, float a, float k, float[] result)
    {
        float[] pLo = list[lo], pHi = list[hi];
        for (int i = 0; i < SensorCount; i++)
        {
            float vLo = float.IsNaN(pLo[i]) ? 0f : pLo[i];
            float vHi = float.IsNaN(pHi[i]) ? 0f : pHi[i];
            result[i] = Mathf.Lerp(result[i], Mathf.Lerp(vLo, vHi, a), k);
        }
    }

    // Synchronisation connue à l'avance (calculée hors Unity) : remplace la recherche du saut au Start
    public void ImposerSynchro(float decalage, float receptionSautAnimation)
    {
        autoSyncOnJump = false;
        offsetSeconds = decalage;
        MocapJumpLanding = receptionSautAnimation;
    }

    // Part du poids du corps sous chaque pied à un instant donné de l'animation (s), sans lissage.
    // Sert aux effets qui analysent toute la prise à l'avance.
    public bool TryLoadAt(float animationTime, out float leftNorm, out float rightNorm)
    {
        leftNorm = rightNorm = 0f;
        if (times.Count == 0) return false;
        Sample(animationTime + offsetSeconds + times[0], out float l, out float r, out _, out _, out _);
        leftNorm = l / bodyWeightN;
        rightNorm = r / bodyWeightN;
        return true;
    }

    // Temps courant (s) dans le clip joué par l'Animator
    float CurrentAnimationTime()
    {
        if (timeline != null) return (float)timeline.time;   // Timeline prioritaire
        if (animator == null) return 0f;
        var clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0) return 0f;
        var clip = clips[0].clip;
        float n = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
        n = clip.isLooping ? Mathf.Repeat(n, 1f) : Mathf.Clamp01(n);
        return n * clip.length;
    }

    // Interpolation linéaire entre deux échantillons (renvoie aussi les indices et le coefficient pour le COP)
    void Sample(float t, out float l, out float r, out int lo, out int hi, out float a)
    {
        hi = times.BinarySearch(t);
        if (hi < 0) hi = ~hi;
        if (hi <= 0)           { lo = hi = 0;               a = 0f; l = left[0];  r = right[0];  return; }
        if (hi >= times.Count) { lo = hi = times.Count - 1; a = 0f; l = left[^1]; r = right[^1]; return; }
        lo = hi - 1;
        a = Mathf.InverseLerp(times[lo], times[hi], t);
        l = Mathf.Lerp(left[lo],  left[hi],  a);
        r = Mathf.Lerp(right[lo], right[hi], a);
    }

    // Interpolation du COP en tolérant les cellules vides (NaN)
    static bool TrySampleCop(List<Vector2> cop, int lo, int hi, float a, out Vector2 v)
    {
        bool okLo = !float.IsNaN(cop[lo].x), okHi = !float.IsNaN(cop[hi].x);
        if (okLo && okHi) { v = Vector2.Lerp(cop[lo], cop[hi], a); return true; }
        if (okLo)         { v = cop[lo]; return true; }
        if (okHi)         { v = cop[hi]; return true; }
        v = Vector2.zero; return false;
    }

    void OnGUI()
    {
        if (!showDebug) return;
        string txt = $"Temps animation : {CurrentAnimationTime():F2} s  (décalage {offsetSeconds:+0.00;-0.00} s)\n" +
                     $"Gauche : {LeftForceN:F0} N ({LeftNorm:P0})\nDroite : {RightForceN:F0} N ({RightNorm:P0})";
        if (HasCOP) txt += $"\nCOP G : x {LeftCOP.x:+0.00;-0.00}  y {LeftCOP.y:+0.00;-0.00}\nCOP D : x {RightCOP.x:+0.00;-0.00}  y {RightCOP.y:+0.00;-0.00}";
        GUI.Label(new Rect(10, 10, 420, 110), txt);
    }
}
