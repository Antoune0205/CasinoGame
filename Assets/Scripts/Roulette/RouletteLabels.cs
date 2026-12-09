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

            Vector3 size = spot.lossyScale;
            float sx = Mathf.Abs(size.x), sz = Mathf.Abs(size.z);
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
            t.rectTransform.sizeDelta = new Vector2(big * 0.92f, small * 0.92f);
            // 3 mm above the top of the box (no flickering), flat, the top of the letters away from the player
            t.transform.position = spot.position + spot.up * (Mathf.Abs(size.y) * 0.5f + 0.003f);
            Vector3 away = Vector3.ProjectOnPlane(spot.position - seat, spot.up);
            if (away.sqrMagnitude < 1e-4f) away = spot.forward;
            // the long side of the box across the view: turn the text if the box is long the other way
            Vector3 longAxis = sx >= sz ? spot.right : spot.forward;
            if (Mathf.Abs(Vector3.Dot(longAxis.normalized, away.normalized)) > 0.7f)
                t.rectTransform.sizeDelta = new Vector2(small * 0.92f, big * 0.92f);
            t.transform.rotation = Quaternion.LookRotation(-spot.up, away);
            made++;
        }
        Debug.Log("[Roulette] " + made + " yellow box labels.");
    }
}
