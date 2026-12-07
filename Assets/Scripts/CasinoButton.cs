using UnityEngine;
using UnityEngine.Events;

// Bouton "poke" du casino.
// A brancher sur l'evenement "When Select" d'un InteractableUnityEventWrapper -> CasinoButton.Press()
public class CasinoButton : MonoBehaviour
{
    [Header("Son (spatial)")]
    [SerializeField] private AudioSource audioSource;   // AudioSource 3D place sur le bouton
    [SerializeField] private AudioClip pressClip;       // son joue a l'appui (optionnel)

    [Header("Objet a faire apparaitre (optionnel)")]
    [SerializeField] private GameObject prefabToSpawn;  // ex : un jeton
    [SerializeField] private Transform spawnPoint;      // ou le faire apparaitre

    [Header("Effet visuel (optionnel)")]
    [SerializeField] private GameObject fxPrefab;       // ex : confettis
    [SerializeField] private float fxLifetime = 4f;

    [Header("Reglages")]
    [SerializeField] private float cooldown = 0.5f;     // evite les doubles appuis

    [Header("Autres actions")]
    public UnityEvent onPressed;                        // pour brancher d'autres choses dans l'Inspector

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
