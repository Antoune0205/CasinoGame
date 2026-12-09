using System.Collections.Generic;
using System.Linq;

// Poker hand evaluation: the best 5-card hand among up to 7 cards (Texas / Casino Hold'em).
// Card ids are those of PlayingCard: rank = id % 13 (0 = Ace, 1 = 2 ... 12 = King), suit = id / 13.
// Score: the higher, the better (category first, then the card values that break ties).
public struct PokerHand
{
    public enum Category { HighCard, Pair, TwoPair, ThreeOfAKind, Straight, Flush, FullHouse, FourOfAKind, StraightFlush }

    public Category category;
    public long score;
    public int[] values;   // values (2..14) that decide, most important first: e.g. Two Pair A,K + kicker 9 -> 14,13,9

    // Value of a card for poker: 2..14 (Ace = 14).
    public static int Value(int id) { int r = id % 13; return r == 0 ? 14 : r + 1; }
    public static int Suit(int id) => id / 13;

    // Best hand among the given cards (5 to 7 cards).
    public static PokerHand Best(IList<int> cards)
    {
        var best = new PokerHand { score = -1 };
        int n = cards.Count;
        if (n < 5) return Evaluate5(cards.ToArray(), n);
        var pick = new int[5];
        for (int a = 0; a < n; a++)
        for (int b = a + 1; b < n; b++)
        for (int c = b + 1; c < n; c++)
        for (int d = c + 1; d < n; d++)
        for (int e = d + 1; e < n; e++)
        {
            pick[0] = cards[a]; pick[1] = cards[b]; pick[2] = cards[c]; pick[3] = cards[d]; pick[4] = cards[e];
            var h = Evaluate5(pick, 5);
            if (h.score > best.score) best = h;
        }
        return best;
    }

    // Evaluates exactly these cards (5, or fewer when only the first cards are known).
    private static PokerHand Evaluate5(int[] cards, int n)
    {
        var vals = new int[n];
        for (int i = 0; i < n; i++) vals[i] = Value(cards[i]);
        bool flush = n == 5 && cards.Take(n).All(c => Suit(c) == Suit(cards[0]));
        int straightHigh = n == 5 ? StraightHigh(vals) : 0;

        // groups of same value: biggest groups first, then highest value
        var groups = vals.GroupBy(v => v).Select(g => (value: g.Key, count: g.Count()))
                         .OrderByDescending(g => g.count).ThenByDescending(g => g.value).ToList();

        Category cat;
        List<int> order;
        if (flush && straightHigh > 0) { cat = Category.StraightFlush; order = new List<int> { straightHigh }; }
        else if (groups[0].count == 4) { cat = Category.FourOfAKind; order = groups.Select(g => g.value).ToList(); }
        else if (groups[0].count == 3 && groups.Count > 1 && groups[1].count >= 2) { cat = Category.FullHouse; order = new List<int> { groups[0].value, groups[1].value }; }
        else if (flush) { cat = Category.Flush; order = vals.OrderByDescending(v => v).ToList(); }
        else if (straightHigh > 0) { cat = Category.Straight; order = new List<int> { straightHigh }; }
        else if (groups[0].count == 3) { cat = Category.ThreeOfAKind; order = groups.Select(g => g.value).ToList(); }
        else if (groups[0].count == 2 && groups.Count > 1 && groups[1].count == 2) { cat = Category.TwoPair; order = groups.Select(g => g.value).ToList(); }
        else if (groups[0].count == 2) { cat = Category.Pair; order = groups.Select(g => g.value).ToList(); }
        else { cat = Category.HighCard; order = vals.OrderByDescending(v => v).ToList(); }

        long score = (long)cat;
        for (int i = 0; i < 5; i++) score = score * 15 + (i < order.Count ? order[i] : 0);
        return new PokerHand { category = cat, score = score, values = order.ToArray() };
    }

    // Highest card of a straight (5 for A-2-3-4-5), or 0.
    private static int StraightHigh(int[] vals)
    {
        var set = new HashSet<int>(vals);
        if (set.Count != 5) return 0;
        int max = vals.Max(), min = vals.Min();
        if (max - min == 4) return max;
        if (set.SetEquals(new[] { 14, 2, 3, 4, 5 })) return 5;
        return 0;
    }

    // Casino Hold'em: the dealer plays only with a pair of 4s or better.
    public bool DealerQualifies => category > Category.Pair || (category == Category.Pair && values[0] >= 4);

    public static string ValueName(int v, bool plural = false)
    {
        string s;
        switch (v)
        {
            case 14: s = "Ace"; break;
            case 13: s = "King"; break;
            case 12: s = "Queen"; break;
            case 11: s = "Jack"; break;
            default: return v + (plural ? "s" : "");
        }
        return plural ? s + "s" : s;
    }

    // Name shown to the player, e.g. "Two Pair, Aces and Kings".
    public string Name
    {
        get
        {
            if (values == null || values.Length == 0) return "";
            switch (category)
            {
                case Category.StraightFlush: return values[0] == 14 ? "Royal Flush" : "Straight Flush";
                case Category.FourOfAKind: return "Four " + ValueName(values[0], true);
                case Category.FullHouse: return "Full House";
                case Category.Flush: return "Flush";
                case Category.Straight: return "Straight";
                case Category.ThreeOfAKind: return "Three " + ValueName(values[0], true);
                case Category.TwoPair: return "Two Pair, " + ValueName(values[0], true) + " and " + ValueName(values[1], true);
                case Category.Pair: return "Pair of " + ValueName(values[0], true);
                default: return ValueName(values[0]) + " high";
            }
        }
    }

    // Short name for the small badges on the table.
    public string ShortName
    {
        get
        {
            if (values == null || values.Length == 0) return "";
            switch (category)
            {
                case Category.TwoPair: return "Two Pair";
                case Category.Pair: return "Pair of " + ValueName(values[0], true);
                default: return Name;
            }
        }
    }
}
