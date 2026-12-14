using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Réglages d'import automatiques des captures OptiTrack rangées dans Assets/DonneesPro/Optitrack :
//  - squelette Humanoid (pour jouer le mouvement sur Andrew) ;
//  - positions d'origine conservées (« Bake Into Pose » + « Original »), pour que les deux personnes d'un duo
//    gardent leur placement l'une par rapport à l'autre ;
//  - POSE DE RÉFÉRENCE : Unity prend par défaut la PREMIÈRE IMAGE de la capture comme pose de référence du squelette.
//    Si la personne a les avant-bras tournés à ce moment-là (EnroulerLaSoie2 : environ 110° au total), toute la prise
//    est décalée d'autant : poignets retournés (paume vers le haut), doigts tordus. On impose donc la vraie pose de
//    repos du squelette OptiTrack (pose en T, paumes vers le bas), la même pour toutes les prises ;
//  - PETITS DOIGTS : la détection automatique de Unity ne les a pas reliés pour les prises de Renping (le petit doigt
//    d'Andrew restait figé, à part des autres doigts) : on les relie s'ils manquent ;
//  - FIN COUPÉE : certaines prises refont les gestes de synchronisation (tours de poignet bras écartés) après le
//    mouvement. Ils sont coupés ici (table « Fins »), donc partout : Play, site, vidéos, analyses des features.
//    Une coupe faite à la main dans l'Inspector serait effacée au prochain import : la mettre dans la table.
public class ImportOptitrackPro : AssetPostprocessor
{
    public const string Dossier = "Assets/DonneesPro/Optitrack";

    // Changer ce numéro fait réimporter les captures
    public override uint GetVersion() => 4;

    // Fin du clip (s) des prises dont la fin contient des gestes de synchronisation (voir docs/REPRODUIRE.md 2.4).
    // Clé : nom du FBX sans extension. Les autres prises gardent toute leur durée.
    static readonly Dictionary<string, float> Fins = new()
    {
        { "Renping_Banlanchui2", 24.0f },   // tours de poignet de 24,4 s à 32,9 s
    };
    const float ImagesParSeconde = 120f;    // fréquence des captures OptiTrack

    // Pose de repos du squelette OptiTrack (rotations locales, repère Unity), lue dans les FBX.
    // Les os absents de la liste ont une rotation nulle au repos.
    static readonly Dictionary<string, Quaternion> Repos = new()
    {
        { "Spine", new Quaternion(0.088856f, 0.000000f, 0.000000f, 0.996044f) },
        { "Spine2", new Quaternion(-0.092371f, 0.000000f, 0.000000f, 0.995725f) },
        { "Spine3", new Quaternion(-0.049721f, 0.000000f, 0.000000f, 0.998763f) },
        { "Spine4", new Quaternion(-0.024432f, 0.000000f, 0.000000f, 0.999701f) },
        { "Neck", new Quaternion(0.137851f, 0.000000f, 0.000000f, 0.990453f) },
        { "Head", new Quaternion(-0.052336f, 0.000000f, 0.000000f, 0.998630f) },
        { "LeftHandThumb1", new Quaternion(0.403058f, 0.127084f, -0.272532f, 0.864361f) },
        { "LeftHandThumb2", new Quaternion(0.000000f, 0.000000f, 0.300706f, 0.953717f) },
        { "LeftHandIndex1", new Quaternion(0.087156f, 0.000000f, 0.000000f, 0.996195f) },
        { "LeftHandMiddle1", new Quaternion(0.043619f, 0.000000f, 0.000000f, 0.999048f) },
        { "LeftHandRing1", new Quaternion(-0.043619f, 0.000000f, 0.000000f, 0.999048f) },
        { "LeftHandPinky1", new Quaternion(-0.087156f, 0.000000f, 0.000000f, 0.996195f) },
        { "RightHandThumb1", new Quaternion(0.403058f, -0.127084f, 0.272532f, 0.864361f) },
        { "RightHandThumb2", new Quaternion(0.000000f, 0.000000f, -0.300706f, 0.953717f) },
        { "RightHandIndex1", new Quaternion(0.087156f, 0.000000f, 0.000000f, 0.996195f) },
        { "RightHandMiddle1", new Quaternion(0.043619f, 0.000000f, 0.000000f, 0.999048f) },
        { "RightHandRing1", new Quaternion(-0.043619f, 0.000000f, 0.000000f, 0.999048f) },
        { "RightHandPinky1", new Quaternion(-0.087156f, 0.000000f, 0.000000f, 0.996195f) },
    };

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(Dossier)) return;
        var m = (ModelImporter)assetImporter;
        m.animationType = ModelImporterAnimationType.Human;
        m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        m.materialImportMode = ModelImporterMaterialImportMode.None;
        PoseDeRepos(m);
        PetitsDoigts(m);
    }

    static readonly string[] Phalanges = { "Proximal", "Intermediate", "Distal" };

    // Relie Pinky1/2/3 aux os « Little » du squelette Humanoid s'ils ne le sont pas. Renvoie vrai si changé.
    static bool PetitsDoigts(ModelImporter m)
    {
        var description = m.humanDescription;
        if (description.human == null || description.human.Length == 0 || description.skeleton == null) return false;
        var humains = new List<HumanBone>(description.human);
        var nomsSquelette = new HashSet<string>();
        foreach (var os in description.skeleton) nomsSquelette.Add(os.name);
        string prefixe = null;
        foreach (var h in humains) if (h.humanName == "Hips") prefixe = h.boneName.Substring(0, h.boneName.IndexOf('_') + 1);
        if (prefixe == null) return false;

        bool change = false;
        foreach (string cote in new[] { "Left", "Right" })
            for (int i = 0; i < 3; i++)
            {
                string humain = $"{cote} Little {Phalanges[i]}", os = $"{prefixe}{cote}HandPinky{i + 1}";
                if (!nomsSquelette.Contains(os) || humains.Exists(h => h.humanName == humain)) continue;
                humains.Add(new HumanBone { boneName = os, humanName = humain, limit = new HumanLimit { useDefaultValues = true } });
                change = true;
            }
        if (!change) return false;
        description.human = humains.ToArray();
        m.humanDescription = description;
        return true;
    }

    void OnPreprocessAnimation()
    {
        if (!assetPath.StartsWith(Dossier)) return;
        var m = (ModelImporter)assetImporter;
        var clips = m.defaultClipAnimations;
        Fins.TryGetValue(System.IO.Path.GetFileNameWithoutExtension(assetPath), out float fin);
        foreach (var c in clips)
        {
            if (fin > 0f) c.lastFrame = Mathf.Min(c.lastFrame, c.firstFrame + fin * ImagesParSeconde);
            c.loopTime = true;
            c.lockRootRotation = c.lockRootHeightY = c.lockRootPositionXZ = true;
            c.keepOriginalOrientation = c.keepOriginalPositionY = c.keepOriginalPositionXZ = true;
        }
        m.clipAnimations = clips;
    }

    // Renvoie vrai si la pose de référence a dû être corrigée
    static bool PoseDeRepos(ModelImporter m)
    {
        var description = m.humanDescription;
        var squelette = description.skeleton;
        if (squelette == null || squelette.Length == 0) return false;   // toute première importation : voir plus bas
        bool change = false;
        for (int i = 0; i < squelette.Length; i++)
        {
            string nom = squelette[i].name;
            int k = nom.IndexOf('_');            // « Renping_LeftHand », « Mathias_Spine »…
            if (k < 0 || nom.EndsWith("(Clone)")) continue;
            var q = Repos.TryGetValue(nom.Substring(k + 1), out var r) ? r : Quaternion.identity;
            if (Quaternion.Angle(squelette[i].rotation, q) < 0.01f) continue;
            squelette[i].rotation = q;
            change = true;
        }
        if (!change) return false;
        description.skeleton = squelette;
        m.humanDescription = description;
        return true;
    }

    static readonly HashSet<string> dejaReimportes = new();

    // Une capture importée pour la première fois a la pose de la première image : on la réimporte une fois corrigée
    static void OnPostprocessAllAssets(string[] importes, string[] supprimes, string[] deplaces, string[] anciens)
    {
        foreach (var chemin in importes)
        {
            if (!chemin.StartsWith(Dossier) || !chemin.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) continue;
            var m = AssetImporter.GetAtPath(chemin) as ModelImporter;
            if (m == null || !dejaReimportes.Add(chemin)) continue;   // une seule fois par fichier
            bool pose = PoseDeRepos(m), doigts = PetitsDoigts(m);
            if (!pose && !doigts) continue;
            Debug.Log($"[Tai Chi] {chemin} : squelette corrigé (pose de repos, petits doigts) et réimporté.");
            m.SaveAndReimport();
        }
    }
}
