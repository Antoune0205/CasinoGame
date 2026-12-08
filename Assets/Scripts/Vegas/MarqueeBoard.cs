using System.Collections;
using TMPro;
using UnityEngine;

// Ecran LED d'enseigne : fait defiler des messages (fondu enchaine), chacun dans sa couleur.
public class MarqueeBoard : MonoBehaviour
{
    public TextMeshPro text;
    [TextArea] public string[] messages = { "JACKPOT" };
    public Color[] colors = { new Color(1f, 0.8f, 0.3f) };
    public float hold = 2.6f;
    public float fade = 0.35f;

    private IEnumerator Start()
    {
        if (text == null || messages.Length == 0) yield break;
        for (int i = 0; ; i++)
        {
            text.text = messages[i % messages.Length];
            Color c = colors.Length > 0 ? colors[i % colors.Length] : Color.white;
            for (float t = 0f; t < 1f; t += Time.deltaTime / fade) { c.a = t; text.color = c; yield return null; }
            c.a = 1f; text.color = c;
            yield return new WaitForSeconds(hold);
            for (float t = 1f; t > 0f; t -= Time.deltaTime / fade) { c.a = t; text.color = c; yield return null; }
        }
    }
}
