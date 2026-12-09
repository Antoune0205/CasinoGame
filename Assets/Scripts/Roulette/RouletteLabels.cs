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
            if (spot == null) continue;
            Vector3 size = spot.lossyScale;
            float small = Mathf.Min(Mathf.Abs(size.x), Mathf.Abs(size.z));
            if (small <= 0.001f) small = 0.05f;
            bool number = int.TryParse(id, out _);
            string txt = RouletteTableGame.ShortName(id).ToUpper();

            var t = new GameObject("Label_" + id).AddComponent<TextMeshPro>();
            t.text = txt;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.color = new Color(1f, 0.88f, 0.1f);
            t.outlineWidth = 0.3f;
            t.outlineColor = new Color32(0, 0, 0, 255);
            t.enableAutoSizing = true;
            t.fontSizeMin = 0.05f;
            t.fontSizeMax = number ? small * 9f : small * 6f;
            float big = Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.z));
            t.rectTransform.sizeDelta = new Vector2(big * 0.9f, small * 0.9f);   // long side of the box across the view
            t.transform.SetParent(spot, true);
            t.transform.position = spot.position + spot.up * 0.004f;
            // lies on the felt, the top of the letters pointing away from the player
            Vector3 away = Vector3.ProjectOnPlane(spot.position - seat, spot.up);
            if (away.sqrMagnitude < 1e-4f) away = spot.forward;
            t.transform.rotation = Quaternion.LookRotation(-spot.up, away);
            // the box may be stretched: keep the text unstretched
            Vector3 l = t.transform.lossyScale;
            t.transform.localScale = new Vector3(t.transform.localScale.x / Mathf.Abs(l.x), t.transform.localScale.y / Mathf.Abs(l.y), t.transform.localScale.z / Mathf.Abs(l.z));
        }
    }
}
