using System.Collections.Generic;
using UnityEngine;
using TMPro;

// Blackjack jouable avec 3 boutons poke : Deal(), Hit(), Stand().
// Regles : croupier tire jusqu'a 17, blackjack paye 3:2, egalite = mise rendue.
// Tutoriel : s'ouvre au premier appui sur un bouton, ou quand on clique sur la table (mode desktop).
//   Pendant le tuto : DEAL = page suivante, HIT = page precedente, STAND = passer.
public class BlackjackGame : MonoBehaviour
{
    [SerializeField] private TextMeshPro display;
    [SerializeField] private AudioSource cardAudio;
    [SerializeField] private AudioSource winAudio;
    [SerializeField] private int bet = 20;

    private static readonly string[] Ranks = { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };
    private const float AreaRadius = 4f;   // objets "Blackjack" pris en compte pour le clic sur la table (m)

    private readonly List<int> deck = new List<int>();
    private readonly List<int> player = new List<int>();
    private readonly List<int> dealer = new List<int>();
    private bool inRound;
    private string message;

    private int tutorialPage = -1;   // -1 = tuto ferme
    private bool tutorialSeen;
    private Bounds area;
    private bool hasArea;

    public bool TutorialOpen => tutorialPage >= 0;
    public bool InRound => inRound;

    private void Start()
    {
        message = "Press DEAL (bet " + bet + ")";
        if (display != null)
        {
            // le tuto a plus de lignes que l'affichage de jeu : le texte se reduit pour tenir sur l'ecran
            display.enableAutoSizing = true;
            display.fontSizeMax = display.fontSize;
            display.fontSizeMin = display.fontSize * 0.3f;
        }
        ComputeArea();
        Show(false);
    }

    // ------------------------------------------------------------ boutons

    [ContextMenu("Deal")]
    public void Deal()
    {
        if (!tutorialSeen && !TutorialOpen) { OpenTutorial(); return; }
        if (TutorialOpen) { NextPage(); return; }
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
        if (!tutorialSeen && !TutorialOpen) { OpenTutorial(); return; }
        if (TutorialOpen) { if (tutorialPage > 0) { tutorialPage--; ShowTutorial(); } return; }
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
        if (!tutorialSeen && !TutorialOpen) { OpenTutorial(); return; }
        if (TutorialOpen) { CloseTutorial(); return; }
        if (!inRound) return;
        Finish();
    }

    // ------------------------------------------------------------ tutoriel

    [ContextMenu("Open tutorial")]
    public void OpenTutorial()
    {
        if (inRound) return;   // pas en pleine partie
        tutorialPage = 0;
        ShowTutorial();
    }

    private void NextPage()
    {
        if (tutorialPage < TutorialPageCount - 1) { tutorialPage++; ShowTutorial(); }
        else { CloseTutorial(); Deal(); }   // derniere page : DEAL lance la premiere main
    }

    private void CloseTutorial()
    {
        tutorialPage = -1;
        tutorialSeen = true;
        message = "Press DEAL (bet " + bet + ")";
        Show(false);
    }

    private const int TutorialPageCount = 4;

    private void ShowTutorial()
    {
        if (display == null) return;
        int win = bet, bj = bet * 3 / 2;
        string body;
        switch (tutorialPage)
        {
            case 0:
                body = "<b>HOW TO PLAY BLACKJACK</b>\n" +
                       "Beat the dealer: get closer to <b>21</b>\n" +
                       "than the dealer, <b>without going over</b>.";
                break;
            case 1:
                body = "<b>CARD VALUES</b>\n" +
                       "2 to 10 = their number\n" +
                       "J, Q, K = 10      A = 1 or 11";
                break;
            case 2:
                body = "<b>YOUR TURN</b>\n" +
                       "DEAL: bet " + bet + " credits, you get 2 cards\n" +
                       "HIT: take one more card\n" +
                       "STAND: keep your hand, the dealer plays";
                break;
            default:
                body = "<b>WHO WINS?</b>\n" +
                       "Over 21 = you lose. Dealer draws until 17.\n" +
                       "You win: +" + win + "    Blackjack (A + 10): +" + bj + "\n" +
                       "Tie: your bet is returned";
                break;
        }
        bool last = tutorialPage == TutorialPageCount - 1;
        string footer = last ? "DEAL: play!   HIT: back" : "DEAL: next   HIT: back   STAND: skip";
        display.text = body + "\n<size=65%><color=#FFD54A>" + footer + "   (" + (tutorialPage + 1) + "/" + TutorialPageCount + ")</color></size>";
    }

    // Zone cliquable (mode desktop) : la table + tout ce qui s'appelle "Blackjack" autour (ecran, panneau, pupitre...).
    private void ComputeArea()
    {
        hasArea = false;
        var table = GameObject.Find("Table_Blackjack");
        Vector3 center = table != null ? table.transform.position : transform.position;
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            bool related = r.transform.IsChildOf(transform) || (table != null && r.transform.IsChildOf(table.transform));
            if (!related)
                for (var t = r.transform; t != null; t = t.parent)
                    if (t.name.Contains("Blackjack")) { related = true; break; }
            if (!related) continue;
            Vector3 d = r.bounds.center - center; d.y = 0f;
            if (d.magnitude > AreaRadius) continue;
            if (!hasArea) { area = r.bounds; hasArea = true; }
            else area.Encapsulate(r.bounds);
        }
    }

    // Vrai si le rayon (clic souris) touche la zone du blackjack avant maxDist.
    public bool IsAimedBy(Ray ray, float maxDist)
    {
        return hasArea && area.IntersectRay(ray, out float d) && d <= maxDist;
    }

    // ------------------------------------------------------------ partie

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
        if (display == null) return;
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
