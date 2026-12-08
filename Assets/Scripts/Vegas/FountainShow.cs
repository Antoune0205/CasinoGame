using UnityEngine;

// Spectacle de fontaine : les jets montent et descendent en vagues, change de figure toutes les "figureTime" s
// (vague, tous ensemble, un sur deux).
public class FountainShow : MonoBehaviour
{
    public ParticleSystem[] jets;
    public float baseSpeed = 6f;
    public float figureTime = 8f;

    private void Update()
    {
        if (jets == null) return;
        float t = Time.time;
        int figure = Mathf.FloorToInt(t / figureTime) % 3;
        for (int i = 0; i < jets.Length; i++)
        {
            var ps = jets[i];
            if (ps == null) continue;
            float k;
            switch (figure)
            {
                case 0: k = 0.55f + 0.45f * Mathf.Sin(t * 2.2f - i * 0.7f); break;               // vague qui tourne
                case 1: k = 0.5f + 0.5f * Mathf.Abs(Mathf.Sin(t * 1.4f)); break;                // tous ensemble
                default: k = (i % 2 == 0) == (Mathf.Sin(t * 1.8f) > 0f) ? 1f : 0.35f; break;   // un sur deux
            }
            var main = ps.main;
            main.startSpeed = baseSpeed * Mathf.Lerp(0.45f, 1f, k);
        }
    }
}
