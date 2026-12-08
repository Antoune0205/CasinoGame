using UnityEngine;

// "Chaser" bulbs of the Las Vegas signs: one bulb in every "pattern" is off
// and the pattern moves forward by "speed" steps per second. Twinkle: random switching on (sparkle).
public class NeonChaser : MonoBehaviour
{
    public Renderer[] bulbs;
    public Material onMaterial, offMaterial;
    [Min(2)] public int pattern = 3;
    public float speed = 8f;
    public bool twinkle;

    private int lastStep = int.MinValue;

    private void Update()
    {
        if (bulbs == null || onMaterial == null || offMaterial == null) return;
        int step = Mathf.FloorToInt(Time.time * speed);
        if (step == lastStep) return;
        lastStep = step;
        for (int i = 0; i < bulbs.Length; i++)
        {
            if (bulbs[i] == null) continue;
            bool on = twinkle ? Random.value > 0.25f : ((i + step) % pattern) != 0;
            bulbs[i].sharedMaterial = on ? onMaterial : offMaterial;
        }
    }
}
