using UnityEngine;

// Voitures qui roulent en boucle sur l'avenue (axe X local) : arrivees au bout, elles repartent de l'autre cote.
public class TrafficLoop : MonoBehaviour
{
    public Transform[] cars;
    public float[] speeds;          // m/s, signe = sens de circulation
    public float halfLength = 120f;

    private void Update()
    {
        if (cars == null || speeds == null) return;
        for (int i = 0; i < cars.Length && i < speeds.Length; i++)
        {
            if (cars[i] == null) continue;
            var p = cars[i].localPosition;
            p.x += speeds[i] * Time.deltaTime;
            if (p.x > halfLength) p.x -= 2f * halfLength;
            else if (p.x < -halfLength) p.x += 2f * halfLength;
            cars[i].localPosition = p;
        }
    }
}
