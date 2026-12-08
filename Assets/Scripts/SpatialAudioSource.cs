using UnityEngine;

// Automatically sets up an AudioSource as spatialized 3D sound.
// Add this component on the object that makes the sound (speaker, slot machine...).
[RequireComponent(typeof(AudioSource))]
public class SpatialAudioSource : MonoBehaviour
{
    [SerializeField] private bool loop = true;          // true for ambience, false for a one-off sound
    [SerializeField] private bool playOnStart = true;
    [SerializeField] private float minDistance = 1f;    // distance (m) at which the sound is at full volume
    [SerializeField] private float maxDistance = 15f;   // distance (m) at which it can no longer be heard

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
        src.spatialize = true;                          // HRTF (Meta XR Audio plugin if set up)
        src.rolloffMode = AudioRolloffMode.Logarithmic;
        src.minDistance = minDistance;
        src.maxDistance = maxDistance;
        src.dopplerLevel = 0f;
        src.loop = loop;
        src.playOnAwake = false;                        // playback is started in Start
    }
}
