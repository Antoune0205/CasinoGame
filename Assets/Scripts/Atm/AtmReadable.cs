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

    // The keypad stays where it is (on the ATM). Each key gets a coloured raised base right under its own label,
    // so the text sits on the colour: green BUY, red EXIT, gold VIP, light grey for + / - / CLEAR.
    // The base is sized on the key's panel only (not on its ray or other helpers), in the keypad's own plane.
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
            var old = key.Find("Key_Base");
            if (old != null) Destroy(old.gameObject);
            Renderer panelR = null;
            foreach (var r in key.GetComponentsInChildren<Renderer>(true)) if (r.name == "ButtonPanel") { panelR = r; break; }
            var label = key.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (panelR == null || label == null) continue;

            // size of the key's panel, measured in the keypad plane (world metres)
            Bounds lb = panelR.localBounds;
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 w = panelR.transform.TransformPoint(corner);
                Vector3 l = Quaternion.Inverse(pad.rotation) * (w - pad.position);   // keypad axes, world units
                min = Vector3.Min(min, l); max = Vector3.Max(max, l);
            }
            float w0 = Mathf.Max(max.x - min.x, 0.04f), h0 = Mathf.Max(max.y - min.y, 0.02f);
            bool small = label.text.Trim().Length <= 1;   // + and -
            float width = w0 + 0.03f, height = small ? h0 + 0.035f : h0 + 0.05f;

            var baseGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseGo.name = "Key_Base";
            Destroy(baseGo.GetComponent<Collider>());
            baseGo.transform.SetParent(key, true);
            baseGo.transform.rotation = pad.rotation;
            // centred on the label, its front face 3 mm behind the label (pad.forward points into the keypad)
            const float thick = 0.015f;
            baseGo.transform.position = label.transform.position + pad.forward * (0.003f + thick / 2f);
            Vector3 ls = key.lossyScale;
            baseGo.transform.localScale = new Vector3(width / Mathf.Max(ls.x, 1e-4f), height / Mathf.Max(ls.y, 1e-4f), thick / Mathf.Max(ls.z, 1e-4f));
            Color c = key.name.Contains("Buy") ? new Color(0.15f, 0.75f, 0.25f)
                    : key.name.Contains("Exit") ? new Color(0.85f, 0.15f, 0.15f)
                    : key.name.Contains("Vip") ? new Color(1f, 0.75f, 0.15f)
                    : new Color(0.75f, 0.75f, 0.8f);
            if (shader != null) baseGo.GetComponent<MeshRenderer>().material = new Material(shader) { color = c };

            // the label: bigger + and -, dark text on the light grey keys, always drawn over the key
            if (small) label.fontSize *= 1.6f;
            if (!key.name.Contains("Buy") && !key.name.Contains("Exit")) label.color = new Color(0.08f, 0.08f, 0.1f);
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
