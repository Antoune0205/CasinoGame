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
        int made = 0;
        foreach (var id in game.SpotIds)
        {
            var spot = game.SpotTransform(id);
            if (spot == null) continue;

            // the box's old printed text is hidden (it flickered and would double the new one)
            if (spot.parent != null)
            {
                var printed = spot.parent.Find("Text_" + id) ?? spot.parent.Find("Texte_" + id);
                var old = printed != null ? printed.GetComponent<TMP_Text>() : null;
                if (old != null) old.enabled = false;
            }

            // world size and top of the box, from its renderer (works whatever the box's own axes are)
            var rend = spot.GetComponent<Renderer>();
            Bounds bb = rend != null ? rend.bounds : new Bounds(spot.position, new Vector3(0.05f, 0.002f, 0.05f));
            float sx = bb.size.x, sz = bb.size.z;
            float small = Mathf.Max(Mathf.Min(sx, sz), 0.02f), big = Mathf.Max(sx, sz);
            bool number = int.TryParse(id, out _);

            var t = new GameObject("Yellow_Label_" + id).AddComponent<TextMeshPro>();
            t.text = RouletteTableGame.ShortName(id).ToUpper();
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.color = new Color(1f, 0.88f, 0.1f);
            t.outlineWidth = 0.3f;
            t.outlineColor = new Color32(0, 0, 0, 255);
            t.enableAutoSizing = true;
            t.fontSizeMin = 0.05f;
            t.fontSizeMax = number ? small * 9f : small * 6f;
            // on top of the box (3 mm above its highest point), lying flat, facing up
            t.transform.position = new Vector3(bb.center.x, bb.max.y + 0.003f, bb.center.z);
            Vector3 away = spot.position - seat; away.y = 0f;
            if (away.sqrMagnitude < 1e-4f) away = Vector3.forward;
            away.Normalize();
            bool longAcross = Mathf.Abs(away.x) > Mathf.Abs(away.z) ? sz >= sx : sx >= sz;   // long side across the view?
            t.rectTransform.sizeDelta = longAcross ? new Vector2(big * 0.92f, small * 0.92f) : new Vector2(small * 0.92f, big * 0.92f);
            t.transform.rotation = Quaternion.LookRotation(Vector3.down, away);
            made++;
        }
        Debug.Log("[Roulette] " + made + " yellow box labels.");
    }
}
