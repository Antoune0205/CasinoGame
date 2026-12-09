using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Big yellow numbers / names on every box of the roulette layout, readable from the player's seat,
// so you can see in the headset where to drop your chips. Added at runtime: nothing to set up.
public class RouletteLabels : MonoBehaviour
{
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
        foreach (var g in FindObjectsByType<RouletteTableGame>(FindObjectsSortMode.None))
            if (g.GetComponent<RouletteLabels>() == null) g.gameObject.AddComponent<RouletteLabels>();
    }

    private System.Collections.IEnumerator Start()
    {
        yield return null;   // the game collects its boxes in Awake/Start
        var game = GetComponent<RouletteTableGame>();
        if (game == null) yield break;
        Vector3 seat = game.seatEyes != null ? game.seatEyes.position : transform.position;
        foreach (var id in game.SpotIds)
        {
            var spot = game.SpotTransform(id);
            if (spot == null || spot.parent == null) continue;
            // the box's own printed text ("Text_<id>", or "Texte_<id>" in scenes built before the translation)
            var printed = spot.parent.Find("Text_" + id) ?? spot.parent.Find("Texte_" + id);
            var t = printed != null ? printed.GetComponent<TMP_Text>() : null;
            if (t == null) continue;
            t.color = new Color(1f, 0.88f, 0.1f);
            t.fontStyle = FontStyles.Bold;
            t.outlineWidth = 0.3f;
            t.outlineColor = new Color32(0, 0, 0, 255);
            t.enableAutoSizing = true;
            t.fontSizeMin = 0.05f;
            t.fontSizeMax = t.fontSize * 1.6f;
            // was 0.5 mm above the box top: it flickered (z-fighting). Now 3 mm above.
            float top = spot.lossyScale.y * 0.5f;
            Vector3 p = spot.position + spot.up * (top + 0.003f);
            t.transform.position = new Vector3(t.transform.position.x, p.y, t.transform.position.z);
        }
    }
}
