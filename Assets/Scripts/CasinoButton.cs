using UnityEngine;
using UnityEngine.Events;

// Casino "poke" button.
// Connect to the "When Select" event of an InteractableUnityEventWrapper -> CasinoButton.Press()
public class CasinoButton : MonoBehaviour
{
    [Header("Sound (spatial)")]
    [SerializeField] private AudioSource audioSource;   // 3D AudioSource placed on the button
    [SerializeField] private AudioClip pressClip;       // sound played on press (optional)

    [Header("Object to spawn (optional)")]
    [SerializeField] private GameObject prefabToSpawn;  // e.g. a chip
    [SerializeField] private Transform spawnPoint;      // where to spawn it

    [Header("Visual effect (optional)")]
    [SerializeField] private GameObject fxPrefab;       // ex : confettis
    [SerializeField] private float fxLifetime = 4f;

    [Header("Settings")]
    [SerializeField] private float cooldown = 0.5f;     // avoids double presses

    [Header("Other actions")]
    public UnityEvent onPressed;                        // to connect other things in the Inspector

    private float lastPressTime = -10f;

    [ContextMenu("Press")]
    public void Press()
    {
        if (Time.time - lastPressTime < cooldown) return;
        lastPressTime = Time.time;

        if (audioSource != null)
        {
            if (pressClip != null) audioSource.PlayOneShot(pressClip);
            else audioSource.Play();
        }

        if (prefabToSpawn != null && spawnPoint != null)
            Instantiate(prefabToSpawn, spawnPoint.position, spawnPoint.rotation);

        if (fxPrefab != null)
        {
            Transform at = spawnPoint != null ? spawnPoint : transform;
            var fx = Instantiate(fxPrefab, at.position + Vector3.up * 0.1f, Quaternion.identity);
            Destroy(fx, fxLifetime);
        }

        onPressed?.Invoke();
    }
}
