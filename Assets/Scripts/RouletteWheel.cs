using System.Collections;
using UnityEngine;
using TMPro;

// Roulette europeenne : la roue et la bille tournent, ralentissent, puis le resultat s'affiche.
// Appeler Spin() depuis un bouton poke (InteractableUnityEventWrapper > When Select).
public class RouletteWheel : MonoBehaviour
{
    [SerializeField] private Transform wheel;        // partie qui tourne (cases)
    [SerializeField] private Transform ballPivot;    // pivot de la bille (meme centre que la roue)
    [SerializeField] private AudioSource spinAudio;  // bruit de la bille
    [SerializeField] private AudioSource winAudio;   // carillon a la fin
    [SerializeField] private TextMeshPro resultText; // panneau d'affichage
    [SerializeField] private float spinTime = 6f;

    // Ordre reel des numeros sur une roue europeenne
    public static readonly int[] Order = { 0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10, 5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26 };
    private static readonly int[] Reds = { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };

    public static bool IsRed(int n) => System.Array.IndexOf(Reds, n) >= 0;

    private bool spinning;

    [ContextMenu("Spin")]
    public void Spin()
    {
        if (!spinning && wheel != null && ballPivot != null) StartCoroutine(SpinRoutine());
    }

    private IEnumerator SpinRoutine()
    {
        spinning = true;
        if (resultText != null) resultText.text = "No more bets...";
        if (spinAudio != null) spinAudio.Play();

        int index = Random.Range(0, Order.Length);
        float wheelSpeed = 300f, ballSpeed = -620f, t = 0f;
        while (t < spinTime)
        {
            float k = 1f - t / spinTime;
            wheel.Rotate(0f, wheelSpeed * k * Time.deltaTime, 0f, Space.Self);
            ballPivot.Rotate(0f, ballSpeed * k * k * Time.deltaTime, 0f, Space.Self);
            t += Time.deltaTime;
            yield return null;
        }

        // la bille tombe dans la case choisie
        float target = wheel.localEulerAngles.y + index * 360f / Order.Length;
        float start = ballPivot.localEulerAngles.y;
        float delta = Mathf.DeltaAngle(start, target);
        for (float u = 0f; u < 1f; u += Time.deltaTime / 0.7f)
        {
            ballPivot.localRotation = Quaternion.Euler(0f, start + delta * Mathf.SmoothStep(0f, 1f, u), 0f);
            yield return null;
        }
        ballPivot.localRotation = Quaternion.Euler(0f, target, 0f);

        int n = Order[index];
        string color = n == 0 ? "GREEN" : (IsRed(n) ? "RED" : "BLACK");
        if (resultText != null)
        {
            resultText.text = n + " " + color;
            resultText.color = n == 0 ? new Color(0.2f, 1f, 0.3f) : (IsRed(n) ? new Color(1f, 0.25f, 0.25f) : Color.white);
        }
        if (spinAudio != null) spinAudio.Stop();
        if (winAudio != null) winAudio.Play();
        spinning = false;
    }
}
