using UnityEngine;

/// <summary>
/// Vue « maison de poupée » : quand la caméra passe derrière un mur du dojo, ce mur (et ce qui y est accroché)
/// devient invisible pour ne pas boucher la vue. L'avant de l'objet (axe Z bleu) pointe vers l'EXTÉRIEUR.
/// </summary>
public class MursEscamotables : MonoBehaviour
{
    public Transform[] murs;
    Renderer[][] rendus;

    void Start()
    {
        rendus = new Renderer[murs.Length][];
        for (int i = 0; i < murs.Length; i++) rendus[i] = murs[i].GetComponentsInChildren<Renderer>();
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null) return;
        for (int i = 0; i < murs.Length; i++)
        {
            // 0.4 m de marge : le mur disparaît avant que la caméra ne le touche
            bool visible = Vector3.Dot(cam.transform.position - murs[i].position, murs[i].forward) < -0.4f;
            foreach (var r in rendus[i]) r.enabled = visible;
        }
    }
}
