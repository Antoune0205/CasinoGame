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

    // The keypad stays where it is (on the ATM). Each key gets a coloured raised base (2 cm thick) so it stands out
    // clearly on the black panel: green BUY, red EXIT, gold VIP, light grey for + / - / CLEAR.
    private System.Collections.IEnumerator Start()
    {
        yield return null;
        var buy = FindKey("Key_Buy");
        if (buy == null || buy.parent == null) yield break;
        Transform pad = buy.parent;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        int n = 0;
        foreach (Transform key in pad)
        {
            if (!key.name.StartsWith("Key_")) continue;
            var rends = key.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
            var baseGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseGo.name = "Key_Base";
            Destroy(baseGo.GetComponent<Collider>());
            baseGo.transform.SetParent(key, true);
            baseGo.transform.rotation = pad.rotation;
            baseGo.transform.position = b.center + pad.forward * 0.012f;   // just behind the key, on the panel
            Vector3 ls = key.lossyScale;
            baseGo.transform.localScale = new Vector3(size * 1.25f / Mathf.Max(ls.x, 1e-4f), size * 1.25f / Mathf.Max(ls.y, 1e-4f), 0.02f / Mathf.Max(ls.z, 1e-4f));
            Color c = key.name.Contains("Buy") ? new Color(0.15f, 0.75f, 0.25f)
                    : key.name.Contains("Exit") ? new Color(0.85f, 0.15f, 0.15f)
                    : key.name.Contains("Vip") ? new Color(1f, 0.75f, 0.15f)
                    : new Color(0.75f, 0.75f, 0.8f);
            if (shader != null) baseGo.GetComponent<MeshRenderer>().material = new Material(shader) { color = c };
            n++;
        }
        Debug.Log("[ATM] " + n + " keys given a raised coloured base.");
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
