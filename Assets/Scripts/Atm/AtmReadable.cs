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
        panel = ReadablePanel.Create("ATM_Panel", 1100f, 40f, Vector3.zero, TMPro.TextAlignmentOptions.Left);
    }

    private void OnDestroy() { if (panel != null) Destroy(panel.gameObject); }

    private void LateUpdate()
    {
        if (atm == null || atm.Screen == null) { panel.Hide(); return; }
        // the panel takes the place of the ATM screen (fixed, 2 cm in front of it); the old text is hidden
        var scr = atm.Screen;
        if (scr.enabled) scr.enabled = false;
        Vector3 pos = scr.transform.position - scr.transform.forward * 0.02f;
        panel.ShowAt(scr.text, pos, scr.transform.rotation);
    }
}
