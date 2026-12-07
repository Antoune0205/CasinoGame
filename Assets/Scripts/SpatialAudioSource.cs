using UnityEngine;

// Configure automatiquement un AudioSource en son 3D spatialise.
// Ajoute ce composant sur l'objet qui emet le son (enceinte, machine a sous...).
[RequireComponent(typeof(AudioSource))]
public class SpatialAudioSource : MonoBehaviour
{
    [SerializeField] private bool loop = true;          // true pour une ambiance, false pour un son ponctuel
    [SerializeField] private bool playOnStart = true;
    [SerializeField] private float minDistance = 1f;    // distance (m) ou le son est a plein volume
    [SerializeField] private float maxDistance = 15f;   // distance (m) ou on ne l'entend plus

    private void Reset() { Apply(); }
    private void OnValidate() { Apply(); }

    private void Start()
    {
        Apply();
        var src = GetComponent<AudioSource>();
        if (playOnStart && src.clip != null && !src.isPlaying) src.Play();
    }

    private void Apply()
    {
        var src = GetComponent<AudioSource>();
        if (src == null) return;
        src.spatialBlend = 1f;                          // 100 % 3D
        src.spatialize = true;                          // HRTF (plugin Meta XR Audio si configure)
        src.rolloffMode = AudioRolloffMode.Logarithmic;
        src.minDistance = minDistance;
        src.maxDistance = maxDistance;
        src.dopplerLevel = 0f;
        src.loop = loop;
        src.playOnAwake = false;                        // on gere le demarrage dans Start
    }
}
