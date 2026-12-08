using UnityEngine;

// Replacement head (photo mapped on an ellipsoid): the character's original head is
// squashed by shrinking the Head bone, and this object follows the bone after the animation and the IK (dealer's gaze).
// The face is also made slightly emissive (emission = the photo itself) so it is easy to see in the dark casino.
public class PhotoHead : MonoBehaviour
{
    public Transform headBone;
    public Vector3 localOffset;                       // center of the head, in the bone's space (without scale)
    public Quaternion localRotation = Quaternion.identity;

    [Tooltip("The face's own brightness (0 = scene lighting only).")]
    [Range(0f, 2f)] public float glow = 0.6f;

    private void Start()
    {
        var r = GetComponent<Renderer>();
        if (r == null || glow <= 0f) return;
        var mats = r.materials;                       // copies: the .mat files are not modified
        var face = mats[0];
        Texture tex = face.HasProperty("_BaseMap") ? face.GetTexture("_BaseMap") : face.mainTexture;
        face.EnableKeyword("_EMISSION");
        face.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        if (face.HasProperty("_EmissionMap")) face.SetTexture("_EmissionMap", tex);
        if (face.HasProperty("_EmissionColor")) face.SetColor("_EmissionColor", Color.white * glow);
        if (mats.Length > 1 && mats[1].HasProperty("_EmissionColor"))
        {
            // back of the skull (hair): a little too, otherwise the head looks cut out
            var hair = mats[1];
            hair.EnableKeyword("_EMISSION");
            hair.SetColor("_EmissionColor", (hair.HasProperty("_BaseColor") ? hair.GetColor("_BaseColor") : hair.color) * glow);
        }
        r.materials = mats;
    }

    private void LateUpdate()
    {
        if (headBone == null) return;
        headBone.localScale = Vector3.one * 0.001f;   // hides the original head (humanoid animations don't touch the scale)
        transform.SetPositionAndRotation(headBone.position + headBone.rotation * localOffset,
                                         headBone.rotation * localRotation);
    }
}
