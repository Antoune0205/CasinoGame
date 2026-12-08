using UnityEngine;

// Tete de remplacement (photo plaquee sur un ellipsoide) : la tete d'origine du personnage est
// ecrasee en reduisant l'os Head, et cet objet suit l'os apres l'animation et l'IK (regard du croupier).
// Le visage est aussi rendu un peu lumineux (emission = la photo elle-meme) pour bien le voir dans le casino sombre.
public class PhotoHead : MonoBehaviour
{
    public Transform headBone;
    public Vector3 localOffset;                       // centre de la tete, dans le repere de l'os (sans echelle)
    public Quaternion localRotation = Quaternion.identity;

    [Tooltip("Luminosite propre du visage (0 = eclairage de la scene seulement).")]
    [Range(0f, 2f)] public float glow = 0.6f;

    private void Start()
    {
        var r = GetComponent<Renderer>();
        if (r == null || glow <= 0f) return;
        var mats = r.materials;                       // copies : les fichiers .mat ne sont pas modifies
        var face = mats[0];
        Texture tex = face.HasProperty("_BaseMap") ? face.GetTexture("_BaseMap") : face.mainTexture;
        face.EnableKeyword("_EMISSION");
        face.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        if (face.HasProperty("_EmissionMap")) face.SetTexture("_EmissionMap", tex);
        if (face.HasProperty("_EmissionColor")) face.SetColor("_EmissionColor", Color.white * glow);
        if (mats.Length > 1 && mats[1].HasProperty("_EmissionColor"))
        {
            // arriere du crane (cheveux) : un peu aussi, sinon la tete parait decoupee
            var hair = mats[1];
            hair.EnableKeyword("_EMISSION");
            hair.SetColor("_EmissionColor", (hair.HasProperty("_BaseColor") ? hair.GetColor("_BaseColor") : hair.color) * glow);
        }
        r.materials = mats;
    }

    private void LateUpdate()
    {
        if (headBone == null) return;
        headBone.localScale = Vector3.one * 0.001f;   // cache la tete d'origine (les animations humanoides ne touchent pas l'echelle)
        transform.SetPositionAndRotation(headBone.position + headBone.rotation * localOffset,
                                         headBone.rotation * localRotation);
    }
}
