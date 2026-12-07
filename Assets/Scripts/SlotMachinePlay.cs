using System.Collections;
using UnityEngine;
using TMPro;

// Machine a sous jouable : un appui (poke) lance 3 rouleaux, 3 symboles identiques = gain.
public class SlotMachinePlay : MonoBehaviour
{
    [SerializeField] private TextMeshPro reelsText;   // les 3 rouleaux
    [SerializeField] private TextMeshPro infoText;    // credits / resultat
    [SerializeField] private AudioSource spinAudio;
    [SerializeField] private AudioSource winAudio;
    [SerializeField] private GameObject winFx;        // confettis (optionnel)
    [SerializeField] private int bet = 10;

    private static readonly string[] Symbols = { "7", "BAR", "$", "X", "O" };
    private static readonly int[] Payout = { 50, 20, 10, 5, 3 }; // multiplicateur de la mise pour 3 identiques
    private bool spinning;

    private void OnEnable() { CasinoBank.Changed += Refresh; Refresh(); }
    private void OnDisable() { CasinoBank.Changed -= Refresh; }

    private void Refresh()
    {
        if (infoText != null && !spinning) infoText.text = "Bet " + bet + "  |  Credits " + CasinoBank.Credits;
    }

    [ContextMenu("Play")]
    public void Play()
    {
        if (spinning) return;
        if (!CasinoBank.TryBet(bet))
        {
            if (infoText != null) infoText.text = "Not enough credits!";
            return;
        }
        StartCoroutine(Spin());
    }

    private IEnumerator Spin()
    {
        spinning = true;
        if (spinAudio != null) spinAudio.Play();
        int[] result = { Pick(), Pick(), Pick() };
        // petit coup de pouce : 1 chance sur 6 d'avoir un triple
        if (Random.value < 1f / 6f) result[1] = result[2] = result[0];

        int[] shown = new int[3];
        float t = 0f;
        while (t < 2.4f)
        {
            for (int r = 0; r < 3; r++)
                shown[r] = t < 1.2f + r * 0.5f ? Random.Range(0, Symbols.Length) : result[r];
            reelsText.text = Symbols[shown[0]] + "  |  " + Symbols[shown[1]] + "  |  " + Symbols[shown[2]];
            t += 0.08f;
            yield return new WaitForSeconds(0.08f);
        }
        reelsText.text = Symbols[result[0]] + "  |  " + Symbols[result[1]] + "  |  " + Symbols[result[2]];
        if (spinAudio != null) spinAudio.Stop();

        spinning = false;
        if (result[0] == result[1] && result[1] == result[2])
        {
            int gain = bet * Payout[result[0]];
            CasinoBank.Win(gain);
            if (infoText != null) infoText.text = "JACKPOT! +" + gain;
            if (winAudio != null) winAudio.Play();
            if (winFx != null) Destroy(Instantiate(winFx, reelsText.transform.position, Quaternion.identity), 4f);
        }
        else
        {
            if (infoText != null) infoText.text = "No luck...  Credits " + CasinoBank.Credits;
        }
    }

    private static int Pick() => Random.Range(0, Symbols.Length);
}
