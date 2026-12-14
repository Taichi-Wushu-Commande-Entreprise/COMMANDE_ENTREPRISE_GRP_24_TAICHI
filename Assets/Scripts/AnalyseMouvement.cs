using System.Collections.Generic;
using UnityEngine;

// Échantillons de la prise (positions du bassin, des mains et des pieds à chaque instant du clip), pour les features
// qui ont besoin de connaître le mouvement à l'avance (relâchement d'une force, pieds à fixer...).
// Le clip est parcouru une fois en entier avec l'Animator, puis l'Animator revient à l'instant en cours
// (même méthode que SpiralePiedMain). À appeler après les Start (par exemple au premier LateUpdate).
public class EchantillonsMouvement
{
    public float pas, duree;
    public int n;
    public Vector3[] bassin, mainG, mainD, piedG, piedD, boutG, boutD;   // bout = bout du majeur (ou la main si pas de doigts)
    public Quaternion[] rotPiedG, rotPiedD;
    public Vector3[] avant;            // direction « devant » du personnage (horizontale), à chaque instant (lue sur les hanches)
    public Vector3[] avantEpaules;     // direction « devant » lue sur la ligne des épaules (comme avant si l'avatar n'a pas d'épaules)
    public Vector3[] epaules;          // milieu de la ligne des épaules
    public float[] vitesseAvantG, vitesseAvantD;   // vitesse de chaque main vers l'avant, par rapport au bassin (m/s)
    public float debutUtile;           // fin du saut de synchronisation + marge (s)

    public int Indice(float t) => Mathf.Clamp(Mathf.RoundToInt(t / pas), 0, n - 1);
}

public static class AnalyseMouvement
{
    const int Demi = 6;   // vitesse sur une fenêtre de 0,2 s (efface le bruit de la capture)

    public static EchantillonsMouvement Echantillonner(Animator animator, InsolePlayback semelles, float apresSaut, float pas = 1f / 60f)
    {
        var clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0) return null;
        float duree = clips[0].clip.length;
        int n = Mathf.FloorToInt(duree / pas);
        if (n < 30) return null;

        Transform bassin = animator.GetBoneTransform(HumanBodyBones.Hips);
        Transform mg = animator.GetBoneTransform(HumanBodyBones.LeftHand), md = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform pg = animator.GetBoneTransform(HumanBodyBones.LeftFoot), pd = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        Transform cg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg), cd = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform ug = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm), ud = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform bg = animator.GetBoneTransform(HumanBodyBones.LeftMiddleDistal) ?? mg, bd = animator.GetBoneTransform(HumanBodyBones.RightMiddleDistal) ?? md;
        if (bassin == null || mg == null || md == null || pg == null || pd == null || cg == null || cd == null) return null;

        var e = new EchantillonsMouvement
        {
            pas = pas, duree = duree, n = n,
            bassin = new Vector3[n], mainG = new Vector3[n], mainD = new Vector3[n], piedG = new Vector3[n], piedD = new Vector3[n], boutG = new Vector3[n], boutD = new Vector3[n],
            rotPiedG = new Quaternion[n], rotPiedD = new Quaternion[n], avant = new Vector3[n],
            avantEpaules = new Vector3[n], epaules = new Vector3[n],
        };
        e.debutUtile = semelles != null && semelles.MocapJumpLanding >= 0f ? semelles.MocapJumpLanding + apresSaut : 0f;

        var etat = animator.GetCurrentAnimatorStateInfo(0);
        bool racine = animator.applyRootMotion;
        var culling = animator.cullingMode;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // sinon un personnage pas encore affiché reste figé pendant le parcours
        for (int i = 0; i < n; i++)
        {
            animator.Play(etat.fullPathHash, 0, i * pas / duree);
            animator.Update(0f);
            e.bassin[i] = bassin.position;
            e.mainG[i] = mg.position; e.mainD[i] = md.position;
            e.boutG[i] = bg.position; e.boutD[i] = bd.position;
            e.piedG[i] = pg.position; e.piedD[i] = pd.position;
            e.rotPiedG[i] = pg.rotation; e.rotPiedD[i] = pd.rotation;
            Vector3 lateral = cd.position - cg.position;   // vers la droite du personnage
            lateral.y = 0f;
            Vector3 devant = Vector3.Cross(lateral, Vector3.up);
            e.avant[i] = devant.sqrMagnitude > 1e-8f ? devant.normalized : animator.transform.forward;
            if (ug != null && ud != null)
            {
                Vector3 lat = ud.position - ug.position;   // vers la droite, sur la ligne des épaules
                lat.y = 0f;
                Vector3 dev = Vector3.Cross(lat, Vector3.up);
                e.avantEpaules[i] = dev.sqrMagnitude > 1e-8f ? dev.normalized : e.avant[i];
                e.epaules[i] = (ug.position + ud.position) * 0.5f;
            }
            else { e.avantEpaules[i] = e.avant[i]; e.epaules[i] = e.bassin[i] + Vector3.up * 0.5f; }
        }
        animator.Play(etat.fullPathHash, 0, etat.normalizedTime);   // retour à l'instant en cours
        animator.Update(0f);
        animator.applyRootMotion = racine;
        animator.cullingMode = culling;

        e.vitesseAvantG = VitessesAvant(e, e.mainG);
        e.vitesseAvantD = VitessesAvant(e, e.mainD);
        return e;
    }

    static float[] VitessesAvant(EchantillonsMouvement e, Vector3[] main)
    {
        var v = new float[e.n];
        for (int i = Demi; i < e.n - Demi; i++)
        {
            Vector3 a = main[i + Demi] - e.bassin[i + Demi], b = main[i - Demi] - e.bassin[i - Demi];
            v[i] = Vector3.Dot((a - b) / (2 * Demi * e.pas), e.avant[i]);
        }
        return v;
    }

    // Indices des pics de vitesse : les plus rapides d'abord, en écartant ceux trop proches d'un pic déjà retenu.
    // « fraction » : part de la plus grande vitesse de la prise (après le saut) que doit atteindre un pic.
    public static List<int> TrouverPics(float[] v, float pas, float debut, float fraction, float vitesseMin, float ecart)
    {
        float max = 0f;
        for (int i = 0; i < v.Length; i++) if (i * pas >= debut) max = Mathf.Max(max, v[i]);
        float seuil = Mathf.Max(vitesseMin, fraction * max);

        var ordre = new List<int>();
        for (int i = 1; i < v.Length - 1; i++)
            if (i * pas >= debut + 0.3f && v[i] >= seuil && v[i] >= v[i - 1] && v[i] > v[i + 1]) ordre.Add(i);
        ordre.Sort((a, b) => v[b].CompareTo(v[a]));

        var pics = new List<int>();
        foreach (int i in ordre)
            if (pics.TrueForAll(j => Mathf.Abs(i - j) * pas >= ecart)) pics.Add(i);
        pics.Sort();
        return pics;
    }

    // Instant courant dans le clip (s), à utiliser pour lire les échantillons
    public static bool TempsCourant(Animator animator, out float t)
    {
        t = 0f;
        var clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0) return false;
        t = Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f) * clips[0].clip.length;
        return true;
    }
}
