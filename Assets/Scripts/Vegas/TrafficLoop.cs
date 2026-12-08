using UnityEngine;

// Cars driving in a loop on the avenue (local X axis): at the end, they start again from the other side.
public class TrafficLoop : MonoBehaviour
{
    public Transform[] cars;
    public float[] speeds;          // m/s, sign = direction of traffic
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
