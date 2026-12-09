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

    // VR: the keypad (chips, + / -, BUY, VIP, EXIT) comes in front of the player, at chest height,
    // tilted like a desk, within reach of the hands. Without a headset nothing moves.
    private System.Collections.IEnumerator Start()
    {
        for (float t = 0f; t < 10f && !VrComfort.HeadTracked(); t += Time.deltaTime) yield return null;
        if (!VrComfort.HeadTracked()) yield break;
        yield return new WaitForSeconds(1f);   // let the room put the player in front of the ATM
        var buy = FindKey("Key_Buy");
        var head = VrComfort.Head();
        if (buy == null || buy.parent == null || head == null) yield break;
        Transform pad = buy.parent;
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        if (fwd == Vector3.zero) fwd = Vector3.forward;
        pad.position = head.position + fwd * 0.42f - Vector3.up * 0.4f;
        pad.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(30f, 0f, 0f);
        Debug.Log("[ATM] Keypad moved within reach of the player (VR).");
    }

    private Transform FindKey(string name)
    {
        foreach (var t in transform.root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (t.name == name) return t;
        return null;
    }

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
