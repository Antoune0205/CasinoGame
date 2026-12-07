using System.Collections.Generic;
using UnityEngine;
using TMPro;

// Blackjack jouable avec 3 boutons poke : Deal(), Hit(), Stand().
// Regles : croupier tire jusqu'a 17, blackjack paye 3:2, egalite = mise rendue.
public class BlackjackGame : MonoBehaviour
{
    [SerializeField] private TextMeshPro display;
    [SerializeField] private AudioSource cardAudio;
    [SerializeField] private AudioSource winAudio;
    [SerializeField] private int bet = 20;

    private static readonly string[] Ranks = { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };

    private readonly List<int> deck = new List<int>();
    private readonly List<int> player = new List<int>();
    private readonly List<int> dealer = new List<int>();
    private bool inRound;
    private string message = "Press DEAL (bet 20)";

    private void Start() { Show(false); }

    [ContextMenu("Deal")]
    public void Deal()
    {
        if (inRound) return;
        if (!CasinoBank.TryBet(bet)) { message = "Not enough credits!"; Show(false); return; }
        if (deck.Count < 15) NewDeck();
        player.Clear(); dealer.Clear();
        player.Add(Draw()); dealer.Add(Draw()); player.Add(Draw()); dealer.Add(Draw());
        inRound = true;
        message = "HIT or STAND?";
        if (Score(player) == 21) { Finish(); return; }
        Show(false);
    }

    [ContextMenu("Hit")]
    public void Hit()
    {
        if (!inRound) return;
        player.Add(Draw());
        int s = Score(player);
        if (s > 21) { inRound = false; message = "Bust! You lose -" + bet; Show(true); }
        else if (s == 21) Finish();
        else Show(false);
    }

    [ContextMenu("Stand")]
    public void Stand()
    {
        if (!inRound) return;
        Finish();
    }

    private void Finish()
    {
        inRound = false;
        int p = Score(player);
        bool playerBj = p == 21 && player.Count == 2;
        while (Score(dealer) < 17) dealer.Add(Draw());
        int d = Score(dealer);
        bool dealerBj = d == 21 && dealer.Count == 2;

        if (playerBj && !dealerBj) { Pay(bet + bet * 3 / 2); message = "BLACKJACK! +" + (bet * 3 / 2); }
        else if (d > 21 || p > d) { Pay(bet * 2); message = "You win! +" + bet; }
        else if (p == d) { Pay(bet); message = "Push, bet returned"; }
        else message = "Dealer wins. -" + bet;
        Show(true);
    }

    private void Pay(int amount)
    {
        CasinoBank.Win(amount);
        if (winAudio != null) winAudio.Play();
    }

    private void Show(bool revealDealer)
    {
        if (cardAudio != null && (player.Count > 0)) cardAudio.Play();
        string dealerLine = dealer.Count == 0 ? "-" :
            (revealDealer || !inRound) ? Hand(dealer) + "  (" + Score(dealer) + ")" : Card(dealer[0]) + "  ??";
        string playerLine = player.Count == 0 ? "-" : Hand(player) + "  (" + Score(player) + ")";
        display.text = "DEALER: " + dealerLine + "\nYOU: " + playerLine + "\n<size=70%>" + message + "   |   Credits " + CasinoBank.Credits + "</size>";
    }

    private void NewDeck()
    {
        deck.Clear();
        for (int i = 0; i < 52; i++) deck.Add(i);
        for (int i = deck.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (deck[i], deck[j]) = (deck[j], deck[i]); }
    }

    private int Draw() { int c = deck[deck.Count - 1]; deck.RemoveAt(deck.Count - 1); return c; }

    private static string Card(int c) => Ranks[c % 13]; // la couleur ne compte pas au blackjack

    private static string Hand(List<int> h)
    {
        var parts = new List<string>();
        foreach (int c in h) parts.Add(Card(c));
        return string.Join(" ", parts);
    }

    private static int Score(List<int> h)
    {
        int total = 0, aces = 0;
        foreach (int c in h)
        {
            int r = c % 13;
            if (r == 0) { aces++; total += 11; }
            else total += Mathf.Min(r + 1, 10);
        }
        while (total > 21 && aces > 0) { total -= 10; aces--; }
        return total;
    }
}
