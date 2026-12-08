using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using TMPro;
using ithappy.Casino;

// Machine a sous jouable.
// Appui sur PLAY : mise, puis les VRAIS rouleaux de la machine tournent (script du pack PresetUVSlotMachine)
// et s'arretent sur une combinaison gagnante ou perdante. L'ecran au-dessus affiche le resultat et les credits.
// Si la machine n'a pas de rouleaux animes, on retombe sur l'affichage texte des rouleaux.
public class SlotMachinePlay : MonoBehaviour
{
    [SerializeField] private TextMeshPro reelsText;   // ecran : etat / resultat
    [SerializeField] private TextMeshPro infoText;    // ecran : mise / credits
    [SerializeField] private AudioSource spinAudio;
    [SerializeField] private AudioSource winAudio;
    [SerializeField] private GameObject winFx;        // confettis (optionnel)
    [SerializeField] private int bet = 10;
    [SerializeField, Range(0f, 1f)] private float winChance = 0.2f;

    [Header("Ecran plein (menu Casino/12)")]
    [SerializeField] private Transform screenAnchor;   // ou apparait le grand ecran de jeu
    [SerializeField] private Transform seatEyes;       // yeux du joueur assis sur le tabouret
    [SerializeField] private Transform standSpot;      // ou le joueur se releve
    public Transform ScreenAnchor => screenAnchor;
    public Transform SeatEyes => seatEyes;
    public Transform StandSpot => standSpot;

    private static readonly string[] Symbols = { "7", "BAR", "$", "X", "O" };
    private static readonly int[] Payout = { 50, 20, 10, 5, 3 };

    private PresetUVSlotMachine machine;
    private readonly List<int> winPresets = new List<int>();
    private readonly List<int> losePresets = new List<int>();
    private bool spinning;

    private void Awake()
    {
        machine = GetComponentInParent<PresetUVSlotMachine>();
        if (machine == null) return;

        // la machine ne joue plus toute seule : c'est le joueur qui lance
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(PresetUVSlotMachine).GetField("autoPlay", flags)?.SetValue(machine, false);

        // repere les combinaisons gagnantes / perdantes configurees dans le pack
        var list = typeof(PresetUVSlotMachine).GetField("presets", flags)?.GetValue(machine) as List<PresetUVSlotMachine.ResultPreset>;
        if (list != null)
            for (int i = 0; i < list.Count; i++)
                (list[i].isWin ? winPresets : losePresets).Add(i);
    }

    private void OnEnable() { CasinoBank.Changed += Refresh; Refresh(); }
    private void OnDisable() { CasinoBank.Changed -= Refresh; }

    private void Refresh()
    {
        if (infoText != null && !spinning) infoText.text = "Bet " + bet + "  |  Credits " + CasinoBank.Credits;
    }

    // Test dans l'editeur (clic droit sur le composant) : donne 100 jetons et ouvre l'ecran.
    [ContextMenu("Test : +100 jetons et jouer")]
    private void TestPlay() { CasinoBank.Win(100); Play(); }

    public void Play()
    {
        // grand ecran de la machine (comme l'ATM) s'il existe dans la scene
        if (SlotScreen.Instance != null) { SlotScreen.Instance.Open(this); return; }
        if (spinning || (machine != null && machine.IsSpinning)) return;
        if (!CasinoBank.TryBet(bet))
        {
            if (infoText != null) infoText.text = "Not enough credits!";
            return;
        }
        StartCoroutine(machine != null && winPresets.Count > 0 && losePresets.Count > 0 ? SpinReal() : SpinText());
    }

    // ------------------------------------------------------------------ appele par le grand ecran
    public void SpinMachine(bool win)
    {
        if (reelsText != null) reelsText.text = "SPINNING...";
        if (infoText != null) infoText.text = "Good luck!";
        if (spinAudio != null) spinAudio.Play();
        if (machine == null || winPresets.Count == 0 || losePresets.Count == 0) return;
        var pool = win ? winPresets : losePresets;
        machine.SpinPresetByIndex(pool[Random.Range(0, pool.Count)]);
    }

    public void ShowResult(bool win, int gain)
    {
        if (spinAudio != null) spinAudio.Stop();
        if (win) Celebrate(gain);
        else
        {
            if (reelsText != null) reelsText.text = "NO LUCK";
            Refresh();
        }
    }

    // ------------------------------------------------------------------ vrais rouleaux
    private IEnumerator SpinReal()
    {
        spinning = true;
        bool win = Random.value < winChance;
        var pool = win ? winPresets : losePresets;
        machine.SpinPresetByIndex(pool[Random.Range(0, pool.Count)]);
        if (reelsText != null) reelsText.text = "SPINNING...";
        if (infoText != null) infoText.text = "Good luck!";
        if (spinAudio != null) spinAudio.Play();

        yield return null;
        while (machine.IsSpinning) yield return null;
        if (spinAudio != null) spinAudio.Stop();

        spinning = false;
        if (win)
        {
            int gain = bet * Random.Range(3, 11);
            CasinoBank.Win(gain);
            Celebrate(gain);
        }
        else
        {
            if (reelsText != null) reelsText.text = "NO LUCK";
            Refresh();
        }
    }

    // ------------------------------------------------------------------ secours : rouleaux en texte
    private IEnumerator SpinText()
    {
        spinning = true;
        if (spinAudio != null) spinAudio.Play();
        int[] result = { Pick(), Pick(), Pick() };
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
        if (spinAudio != null) spinAudio.Stop();
        spinning = false;
        if (result[0] == result[1] && result[1] == result[2])
        {
            int gain = bet * Payout[result[0]];
            CasinoBank.Win(gain);
            Celebrate(gain);
        }
        else if (infoText != null) infoText.text = "No luck...  Credits " + CasinoBank.Credits;
    }

    private void Celebrate(int gain)
    {
        if (reelsText != null) reelsText.text = "JACKPOT!";
        if (infoText != null) infoText.text = "+" + gain + "  |  Credits " + CasinoBank.Credits;
        if (winAudio != null) winAudio.Play();
        if (winFx != null && reelsText != null) Destroy(Instantiate(winFx, reelsText.transform.position, Quaternion.identity), 4f);
    }

    private static int Pick() => Random.Range(0, Symbols.Length);
}
