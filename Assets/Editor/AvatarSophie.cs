using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// AVATAR SOPHIE (Assets/Modeles/Sophie.fbx, modèle Mixamo féminin).
//
// Déjà appliqué (retiré du menu le 2026-12-14). Pour le refaire, Unity fermé : -executeMethod AvatarSophie.Auto -quit
//  1. règle l'import du modèle (Humanoid, Read/Write) ;
//  2. découpe son maillage comme celui d'Andrew : avant-bras gauche et droit (avec le composant HeatMapEMG de la
//     couleur EMG) et pieds gauche et droit deviennent des objets à part ; le reste reste le corps ;
//  3. enregistre le prefab Assets/Modeles/Sophie/Sophie_Avatar.prefab ;
//  4. dans chaque scène de captation : pose Sophie à la place du personnage (même position, même contrôleur
//     d'animation), reporte tous les liens (ReglagesCaptation, EMG, halos, semelles, caméra...) et retire l'ancien
//     personnage ainsi que l'essai « Avatar_Feminin ».
// Le mouvement vient du clip OptiTrack (Humanoid) : il se joue sur Sophie sans rien refaire.
public static class AvatarSophie
{
    const string CheminModele = "Assets/Modeles/Sophie.fbx";
    const string DossierSophie = "Assets/Modeles/Sophie";
    const string CheminPrefab = "Assets/Modeles/Sophie/Sophie_Avatar.prefab";
    // Hauteur d'Andrew dans les scènes (1,873 m d'origine x 0,7534 d'échelle)
    const float HauteurAndrew = 1.411f;   // m

    // groupes : 0 corps, 1 avant-bras gauche, 2 avant-bras droit, 3 pied gauche, 4 pied droit
    static readonly string[] NomsGroupes = { "Corps", "Avant_bras_Gauche", "Avant_bras_Droit" };

    static void Menu() => Executer(true);

    // Sans interface : Unity.exe -batchmode -quit -projectPath <projet> -executeMethod AvatarSophie.Auto
    public static void Auto() => Executer(false);

    static void Executer(bool dialogues)
    {
        if (EditorApplication.isPlaying) { if (dialogues) EditorUtility.DisplayDialog("Sophie", "Arrêtez d'abord le Play.", "OK"); return; }
        if (dialogues && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var prefab = PreparerPrefab(out string erreur);
        if (prefab == null) { Debug.LogError("[Sophie] " + erreur); if (dialogues) EditorUtility.DisplayDialog("Sophie", erreur, "OK"); return; }

        string depart = SceneManager.GetActiveScene().path;
        var chemins = ScenesCaptation.Lister();
        var rapport = new List<string>();
        int echecs = 0;
        try
        {
            for (int i = 0; i < chemins.Count; i++)
            {
                EditorUtility.DisplayProgressBar("Sophie", chemins[i], (float)i / chemins.Count);
                var scene = EditorSceneManager.OpenScene(chemins[i], OpenSceneMode.Single);
                string r;
                try { r = RemplacerDansLaScene(scene, prefab); }
                catch (System.Exception e) { r = "ERREUR : " + e.Message; Debug.LogException(e); }
                if (r.StartsWith("ERREUR")) echecs++;
                rapport.Add($"{scene.name} : {r}");
            }
        }
        finally { EditorUtility.ClearProgressBar(); }

        if (File.Exists(depart)) EditorSceneManager.OpenScene(depart, OpenSceneMode.Single);
        string texte = string.Join("\n", rapport);
        Debug.Log("[Sophie]\n" + texte);

        // L'essai « Avatar_Feminin » (déformation d'Andrew) n'est plus utile une fois toutes les scènes passées
        if (echecs == 0 && !AvatarFemininEncoreUtilise(chemins))
            foreach (var chemin in new[] { "Assets/Features/Avatar_Feminin.prefab", "Assets/Scripts/AvatarFeminin.cs", "Assets/Editor/AjouterAvatarFeminin.cs" })
                if (File.Exists(chemin)) AssetDatabase.DeleteAsset(chemin);

        if (dialogues) EditorUtility.DisplayDialog("Sophie", echecs == 0 ? "Terminé. Détail dans la Console." : $"{echecs} scène(s) en erreur : voir la Console.", "OK");
    }

    static bool AvatarFemininEncoreUtilise(List<string> scenes)
    {
        string guid = AssetDatabase.AssetPathToGUID("Assets/Features/Avatar_Feminin.prefab");
        return !string.IsNullOrEmpty(guid) && scenes.Any(s => File.ReadAllText(s).Contains(guid));
    }

    // ------------------------------------------------------------------ prefab

    static GameObject PreparerPrefab(out string erreur)
    {
        erreur = null;
        if (!File.Exists(CheminModele)) { erreur = "Assets/Modeles/Sophie.fbx est introuvable."; return null; }

        var importeur = AssetImporter.GetAtPath(CheminModele) as ModelImporter;
        if (importeur == null) { erreur = "Sophie.fbx n'est pas encore importé : cliquez dans Unity et réessayez."; return null; }
        if (importeur.animationType != ModelImporterAnimationType.Human || !importeur.isReadable)
        {
            importeur.animationType = ModelImporterAnimationType.Human;
            importeur.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importeur.isReadable = true;
            importeur.SaveAndReimport();
        }

        var existant = AssetDatabase.LoadAssetAtPath<GameObject>(CheminPrefab);
        if (existant != null) return existant;

        if (!AssetDatabase.IsValidFolder(DossierSophie)) AssetDatabase.CreateFolder("Assets/Modeles", "Sophie");
        PreparerMateriaux(importeur);

        var modele = AssetDatabase.LoadAssetAtPath<GameObject>(CheminModele);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(modele);
        try
        {
            var animator = inst.GetComponent<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            { erreur = "Sophie n'a pas d'Avatar Humanoid valide (Inspector du FBX > Rig > Humanoid > Configure)."; return null; }

            // Taille : la même qu'Andrew dans les scènes
            float hauteur = Hauteur(inst);
            if (hauteur > 0.01f) inst.transform.localScale *= HauteurAndrew / hauteur;

            Decouper(inst, animator);

            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, CheminPrefab);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Sophie] Prefab créé ({hauteur:0.00} m d'origine, mise à {HauteurAndrew:0.00} m comme Andrew).");
            return prefab;
        }
        finally { Object.DestroyImmediate(inst); }
    }

    // Textures extraites du FBX, puis matériaux URP Lit (peau/vêtements, cheveux) substitués à ceux du FBX
    static void PreparerMateriaux(ModelImporter importeur)
    {
        string dossierTextures = DossierSophie + "/Textures";
        if (!AssetDatabase.IsValidFolder(dossierTextures))
        {
            importeur.ExtractTextures(dossierTextures);
            AssetDatabase.Refresh();
            foreach (var guid in AssetDatabase.FindAssets("_Normal t:Texture2D", new[] { dossierTextures }))
                if (AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
                { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
        }

        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        bool remplace = false;
        foreach (var source in AssetDatabase.LoadAllAssetsAtPath(CheminModele).OfType<Material>().ToList())
        {
            bool cheveux = source.name.ToLower().Contains("hair");
            string chemin = $"{DossierSophie}/Sophie_{(cheveux ? "Cheveux" : "Corps")}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(chemin) != null) continue;

            var mat = new Material(shader) { name = cheveux ? "Sophie_Cheveux" : "Sophie_Corps" };
            var diffuse = Texture(dossierTextures, cheveux ? "1002_Diffuse" : "1001_Diffuse");
            var normale = Texture(dossierTextures, cheveux ? "1002_Normal" : "1001_Normal");
            if (diffuse != null) { mat.SetTexture("_BaseMap", diffuse); mat.SetTexture("_MainTex", diffuse); }
            mat.SetColor("_BaseColor", Color.white);
            if (normale != null) { mat.SetTexture("_BumpMap", normale); mat.EnableKeyword("_NORMALMAP"); }
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", cheveux ? 0.35f : 0.2f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (cheveux && mat.HasProperty("_AlphaClip"))
            {
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", 0.5f);
                mat.SetFloat("_Cull", 0f);          // cheveux visibles des deux côtés
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = 2450;
            }
            AssetDatabase.CreateAsset(mat, chemin);
            importeur.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), source.name), mat);
            remplace = true;
        }
        if (remplace) importeur.SaveAndReimport();
    }

    static Texture2D Texture(string dossier, string motif)
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { dossier }))
        {
            string chemin = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(chemin).Contains(motif)) return AssetDatabase.LoadAssetAtPath<Texture2D>(chemin);
        }
        return null;
    }

    // Hauteur du personnage (pose de repos), d'après les sommets de tous ses maillages
    static float Hauteur(GameObject personnage)
    {
        float min = float.MaxValue, max = float.MinValue;
        foreach (var r in personnage.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (r.sharedMesh == null || !r.sharedMesh.isReadable) continue;
            var m = r.transform.localToWorldMatrix;
            foreach (var v in r.sharedMesh.vertices)
            {
                float y = m.MultiplyPoint3x4(v).y;
                if (y < min) min = y;
                if (y > max) max = y;
            }
        }
        return max - min;
    }

    // Les avant-bras de Sophie sont les manches du haut : on les sépare du maillage qui en contient le plus
    static void Decouper(GameObject inst, Animator animator)
    {
        SkinnedMeshRenderer corps = null;
        List<int>[][] tris = null;
        int meilleur = 0;
        foreach (var r in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (r.sharedMesh == null || !r.sharedMesh.isReadable) continue;
            var t = Repartir(r, animator, out int compte);
            if (compte > meilleur) { meilleur = compte; corps = r; tris = t; }
        }
        if (corps == null || meilleur < 30)
        { Debug.LogWarning("[Sophie] Aucun avant-bras trouvé dans les maillages : couleur EMG non disponible."); return; }
        Debug.Log($"[Sophie] Avant-bras pris dans « {corps.name} » ({meilleur} triangles).");
        var mesh = corps.sharedMesh;

        var materiaux = corps.sharedMaterials;
        var parent = corps.transform.parent;
        for (int g = 0; g < NomsGroupes.Length; g++)
        {
            var nouveau = Extraire(mesh, tris[g], g == 0, out var utilises, NomsGroupes[g]);
            if (nouveau.vertexCount == 0 && g != 0) { Object.DestroyImmediate(nouveau); Debug.LogWarning($"[Sophie] Groupe {NomsGroupes[g]} vide : non créé."); continue; }
            AssetDatabase.CreateAsset(nouveau, $"{DossierSophie}/Sophie_{(g == 0 ? corps.name + "_sans_avant_bras" : NomsGroupes[g])}.asset");
            Debug.Log($"[Sophie] {NomsGroupes[g]} : {nouveau.vertexCount} sommets, {nouveau.triangles.Length / 3} triangles.");

            if (g == 0) { corps.sharedMesh = nouveau; continue; }

            var go = new GameObject(NomsGroupes[g]);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = corps.transform.localPosition;
            go.transform.localRotation = corps.transform.localRotation;
            go.transform.localScale = corps.transform.localScale;
            var r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = nouveau;
            r.bones = corps.bones;
            r.rootBone = corps.rootBone;
            r.localBounds = corps.localBounds;
            r.updateWhenOffscreen = corps.updateWhenOffscreen;
            r.quality = corps.quality;
            r.sharedMaterials = utilises.Select(u => materiaux[u]).ToArray();
            if (g <= 2)
            {
                var heat = go.AddComponent<HeatMapEMG>();
                var degrade = new Gradient();
                degrade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.06f, 0.06f), 1f) },
                                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
                heat.gradientThermique = degrade;
            }
        }
    }

    // Répartit les triangles d'un maillage : 0 = reste, 1 = avant-bras gauche, 2 = avant-bras droit (selon les poids de peau)
    static List<int>[][] Repartir(SkinnedMeshRenderer rendu, Animator animator, out int compteAvantBras)
    {
        var mesh = rendu.sharedMesh;
        int n = mesh.vertexCount;
        var bones = rendu.bones;
        var groupeDeOs = new int[bones.Length];
        var gauche = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        var droit = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        for (int i = 0; i < bones.Length; i++)
            groupeDeOs[i] = bones[i] == null ? 0 : bones[i] == gauche ? 1 : bones[i] == droit ? 2 : 0;

        var poids = new float[n * 3];
        var bw = mesh.boneWeights;
        for (int v = 0; v < n; v++)
        {
            Ajouter(poids, v, groupeDeOs, bw[v].boneIndex0, bw[v].weight0);
            Ajouter(poids, v, groupeDeOs, bw[v].boneIndex1, bw[v].weight1);
            Ajouter(poids, v, groupeDeOs, bw[v].boneIndex2, bw[v].weight2);
            Ajouter(poids, v, groupeDeOs, bw[v].boneIndex3, bw[v].weight3);
        }

        // Chaque triangle va à l'avant-bras qui pèse le plus sur ses trois sommets (au moins la moitié), sinon au reste
        int sous = mesh.subMeshCount;
        var tris = new List<int>[3][];
        for (int g = 0; g < 3; g++) { tris[g] = new List<int>[sous]; for (int s = 0; s < sous; s++) tris[g][s] = new List<int>(); }
        compteAvantBras = 0;
        for (int s = 0; s < sous; s++)
        {
            var t = mesh.GetTriangles(s);
            for (int k = 0; k < t.Length; k += 3)
            {
                int g = 0;
                float somme1 = poids[t[k] * 3 + 1] + poids[t[k + 1] * 3 + 1] + poids[t[k + 2] * 3 + 1];
                float somme2 = poids[t[k] * 3 + 2] + poids[t[k + 1] * 3 + 2] + poids[t[k + 2] * 3 + 2];
                if (somme1 >= 1.5f && somme1 >= somme2) g = 1;
                else if (somme2 >= 1.5f) g = 2;
                if (g > 0) compteAvantBras++;
                tris[g][s].Add(t[k]); tris[g][s].Add(t[k + 1]); tris[g][s].Add(t[k + 2]);
            }
        }
        return tris;
    }

    static void Ajouter(float[] poids, int v, int[] groupeDeOs, int os, float w)
    {
        if (w <= 0f || os < 0 || os >= groupeDeOs.Length) return;
        int g = groupeDeOs[os];
        if (g > 0) poids[v * 3 + g] += w;
    }

    // Nouveau maillage avec seulement les triangles donnés (par sous-maillage), sommets recompactés
    static Mesh Extraire(Mesh src, List<int>[] tris, bool garderSousMaillagesVides, out List<int> utilises, string nom)
    {
        int n = src.vertexCount;
        var remap = new int[n];
        for (int i = 0; i < n; i++) remap[i] = -1;
        var gardes = new List<int>();
        utilises = new List<int>();
        for (int s = 0; s < tris.Length; s++)
        {
            if (tris[s].Count == 0 && !garderSousMaillagesVides) continue;
            utilises.Add(s);
            foreach (int i in tris[s])
                if (remap[i] < 0) { remap[i] = gardes.Count; gardes.Add(i); }
        }

        var m = new Mesh { name = "Sophie_" + nom };
        if (gardes.Count > 65535) m.indexFormat = IndexFormat.UInt32;
        m.vertices = Prendre(src.vertices, gardes);
        var normales = src.normals; if (normales.Length == n) m.normals = Prendre(normales, gardes);
        var tangentes = src.tangents; if (tangentes.Length == n) m.tangents = Prendre(tangentes, gardes);
        var couleurs = src.colors32; if (couleurs.Length == n) m.colors32 = Prendre(couleurs, gardes);
        for (int c = 0; c < 4; c++)
        {
            var uv = new List<Vector4>();
            src.GetUVs(c, uv);
            if (uv.Count == n) m.SetUVs(c, Prendre(uv.ToArray(), gardes));
        }
        var poids = src.boneWeights; if (poids.Length == n) m.boneWeights = Prendre(poids, gardes);
        m.bindposes = src.bindposes;

        m.subMeshCount = utilises.Count;
        for (int k = 0; k < utilises.Count; k++)
            m.SetTriangles(tris[utilises[k]].Select(i => remap[i]).ToArray(), k, false);
        m.bounds = src.bounds;
        return m;
    }

    static T[] Prendre<T>(T[] source, List<int> indices)
    {
        var r = new T[indices.Count];
        for (int i = 0; i < r.Length; i++) r[i] = source[indices[i]];
        return r;
    }

    // ------------------------------------------------------------------ scènes

    static string RemplacerDansLaScene(Scene scene, GameObject prefab)
    {
        var reglages = Object.FindAnyObjectByType<ReglagesCaptation>(FindObjectsInactive.Include);
        if (reglages == null || reglages.animator == null) return "ignorée (pas de ReglagesCaptation).";

        var ancien = reglages.animator;
        if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(ancien.gameObject) == CheminPrefab) return "déjà Sophie.";

        var racineAncien = PrefabUtility.GetOutermostPrefabInstanceRoot(ancien.gameObject);
        if (racineAncien == null) racineAncien = ancien.gameObject;

        var nouveau = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        nouveau.transform.SetParent(racineAncien.transform.parent, false);
        nouveau.transform.SetPositionAndRotation(racineAncien.transform.position, racineAncien.transform.rotation);
        nouveau.name = racineAncien.name;
        nouveau.SetActive(racineAncien.activeSelf);
        nouveau.transform.SetSiblingIndex(racineAncien.transform.GetSiblingIndex());

        var an = nouveau.GetComponent<Animator>();
        an.runtimeAnimatorController = ancien.runtimeAnimatorController;
        an.applyRootMotion = ancien.applyRootMotion;
        an.updateMode = ancien.updateMode;
        an.cullingMode = ancien.cullingMode;

        // Table « ancien objet → nouvel objet »
        var carte = new Dictionary<Object, Object>
        {
            { ancien, an }, { racineAncien, nouveau }, { racineAncien.transform, nouveau.transform },
        };
        foreach (HumanBodyBones h in System.Enum.GetValues(typeof(HumanBodyBones)))
        {
            if (h == HumanBodyBones.LastBone) continue;
            var vieux = ancien.GetBoneTransform(h);
            var neuf = an.GetBoneTransform(h);
            if (vieux != null && neuf != null) carte[vieux] = neuf;
        }

        // Couleur EMG : les deux avant-bras d'Andrew deviennent ceux de Sophie, du même côté
        var emg = Object.FindAnyObjectByType<LecteurEMG_Dual>(FindObjectsInactive.Include);
        var neufs = nouveau.GetComponentsInChildren<HeatMapEMG>(true);
        var neufGauche = neufs.FirstOrDefault(h => h.name.Contains("Gauche"));
        var neufDroit = neufs.FirstOrDefault(h => h.name.Contains("Droit"));
        if (emg != null)
        {
            Relier(emg.heatmapBrasGauche, ancien, neufGauche, neufDroit, carte);
            Relier(emg.heatmapBrasDroit, ancien, neufGauche, neufDroit, carte);
        }

        // Reporte tous les liens des composants de la scène
        int liens = 0;
        foreach (var racine in scene.GetRootGameObjects())
            foreach (var mb in racine.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                if (mb.transform.IsChildOf(racineAncien.transform) || mb.transform.IsChildOf(nouveau.transform)) continue;
                var so = new SerializedObject(mb);
                var p = so.GetIterator();
                bool modifie = false;
                while (p.NextVisible(true))
                {
                    if (p.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var v = p.objectReferenceValue;
                    if (v != null && carte.TryGetValue(v, out var cible)) { p.objectReferenceValue = cible; modifie = true; liens++; }
                }
                if (modifie) so.ApplyModifiedPropertiesWithoutUndo();
            }

        Object.DestroyImmediate(racineAncien);

        // Essai « Avatar_Feminin » retiré
        var features = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Features");
        if (features != null)
        {
            var essai = features.transform.Find("Avatar_Feminin");
            if (essai != null) Object.DestroyImmediate(essai.gameObject);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return $"Sophie en place ({liens} lien(s) reporté(s)).";
    }

    // Associe l'ancien HeatMapEMG (du côté où se trouve son avant-bras) au nouveau, et reprend ses réglages
    static void Relier(HeatMapEMG ancienne, Animator ancien, HeatMapEMG neufGauche, HeatMapEMG neufDroit, Dictionary<Object, Object> carte)
    {
        if (ancienne == null) return;
        var rendu = ancienne.GetComponent<Renderer>();
        var centre = rendu != null ? rendu.bounds.center : ancienne.transform.position;
        var g = ancien.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        var d = ancien.GetBoneTransform(HumanBodyBones.RightLowerArm);
        bool gauche = g != null && d != null ? Vector3.Distance(centre, g.position) <= Vector3.Distance(centre, d.position) : ancienne.name.Contains("Left");
        var cible = gauche ? neufGauche : neufDroit;
        if (cible == null) return;
        carte[ancienne] = cible;

        // réglages d'Andrew (dégradé, intensité...) repris tels quels
        var src = new SerializedObject(ancienne);
        var dst = new SerializedObject(cible);
        var p = src.GetIterator();
        bool premier = true;
        while (p.NextVisible(premier))
        {
            premier = false;
            if (p.name.StartsWith("m_")) continue;
            dst.CopyFromSerializedProperty(p);
        }
        dst.ApplyModifiedPropertiesWithoutUndo();
    }
}
