using UnityEngine;
using UnityEngine.SceneManagement;

// ATM room: the ATM screen is copied on a readable panel in front of the player (dark background, big text).
// Added at runtime next to every AtmMachine: nothing to set up.
public class AtmReadable : MonoBehaviour
{
    private AtmMachine atm;
    private ReadablePanel panel;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        Attach();
    }

    private static void OnLoaded(Scene s, LoadSceneMode m) => Attach();

    private static void Attach()
    {
        foreach (var a in FindObjectsByType<AtmMachine>(FindObjectsSortMode.None))
            if (a.GetComponent<AtmReadable>() == null) a.gameObject.AddComponent<AtmReadable>();
    }

    private void Awake()
    {
        atm = GetComponent<AtmMachine>();
        panel = ReadablePanel.Create("ATM_Panel", 720f, 26f, new Vector3(0f, -0.05f, 1.0f), TMPro.TextAlignmentOptions.Left);
    }

    private void OnDestroy() { if (panel != null) Destroy(panel.gameObject); }

    private void LateUpdate()
    {
        if (atm == null || atm.Screen == null) { panel.Hide(); return; }
        panel.Show(atm.Screen.text);
    }
}
