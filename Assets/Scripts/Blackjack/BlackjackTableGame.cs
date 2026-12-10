using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Blackjack table with a dealer, set up in the casino (menu Casino/7).
//  - PLAY: the player sits down (CasinoPlayer.Sit). LEAVE: they stand up in front of the table.
//  - A row of poke buttons whose role changes with the moment (PLAY / BET / +25 / HIT ...).
//  - BET: chips are stacked on the circle (+5, +25, +100, ALL IN), only what can be paid.
//  - Guided tutorial on the first PLAY: a yellow frame surrounds the only button to press.
// Rules: 2 decks, the dealer draws to 16 and stands on 17, blackjack pays 3:2, a tie = bet returned.
public class BlackjackTableGame : MonoBehaviour
{
    [Header("Dealer and cards")]
    public BlackjackDealer dealer;
    public Material cardMaterial;
    [Tooltip("Shoe exit: the card comes out face down, oriented like this point.")]
    public Transform shoeExit;
    [Tooltip("In front of the dealer: the left hand passes the card to the right hand here.")]
    public Transform handoff;
    [Tooltip("First card of the player / of the dealer (orientation = reading direction of the cards).")]
    public Transform playerSpot, dealerSpot;
    public Transform discard;

    [Header("Chips")]
    public Transform betCircle;
    public Transform playerChips;
    public Transform chipTray;
    [Tooltip("Materials of the 5, 10, 25 and 100 chips.")]
    public Material[] chipMaterials = new Material[4];

    [Header("Player")]
    [Tooltip("Position and direction of the eyes once seated.")]
    public Transform seatEyes;
    [Tooltip("Where the player ends up standing after LEAVE (feet on the floor, facing the table).")]
    public Transform standSpot;

    [Header("Buttons (changing roles)")]
    public GameObject[] slots;
    public float slotSpacing = 0.145f;

    [Header("Display")]
    public TextMeshPro screen;
    public TextMeshPro screenMirror;
    public TextMeshPro playerTotal, dealerTotal;
    [Tooltip("Glowing yellow material of the tutorial frame.")]
    public Material highlightMaterial;

    [Header("Sounds")]
    public AudioSource sfx;
    public AudioClip winClip;

    // ================================================================ state

    private enum Phase { Idle, Betting, Picking, Busy, PlayerTurn }
    private Phase phase = Phase.Idle;

    private readonly List<int> shoe = new List<int>();
    private readonly Queue<int> forced = new Queue<int>();   // forced cards (tutorial hand)
    private readonly List<PlayingCard> playerCards = new List<PlayingCard>();
    private readonly List<PlayingCard> dealerCards = new List<PlayingCard>();
    private PlayingCard holeCard;
    private GameObject betStack;
    private int bet;
    private string message = "";

    private string[] slotAction;
    private TMP_Text[][] slotLabels;
    private Transform frame, arrow;
    private Bounds frameBounds;
    private bool frameOn;

    private AudioClip cardClip, chipClip;
    private static readonly int[] ChipValues = { 100, 25, 10, 5 };

    // ================================================================ guided tutorial

    private class Step
    {
        public string text, action, waitFor, highlight;
        public Step(string text, string action, string waitFor = null, string highlight = null)
        { this.text = text; this.action = action; this.waitFor = waitFor; this.highlight = highlight; }
    }

    private static bool tutorialDone;   // once per game session
    private List<Step> steps;
    private int stepIndex = -1;
    private bool waiting;
    private bool InTutorial => stepIndex >= 0;
    private Step CurrentStep => InTutorial ? steps[stepIndex] : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() { tutorialDone = false; }

    private void StartTutorial()
    {
        if (CasinoBank.Credits < 5) CasinoBank.Win(500);
        ClearBet(false);
        string chip = CasinoBank.Credits >= 25 ? "+25" : "+5";
        steps = new List<Step>
        {
            new Step("<b>Welcome to Blackjack!</b>\nBeat the dealer: get closer to <b>21</b> than him,\nwithout going over.", "NEXT"),
            new Step("<b>Card values</b>\n2 to 10 = their number.  J, Q, K = 10.\nAce = 1 or 11, whichever helps you.", "NEXT"),
            new Step("First, place a bet.\nPress <b>BET</b>.", "BET"),
            new Step("Pick your chips. You can only bet what you have.\nAdd a <b>" + chip.Substring(1) + "</b> chip.", chip),
            new Step("Your chips are on the circle.\nPress <b>OK</b> to confirm your bet.", "OK"),
            new Step("Now press <b>DEAL</b>.\nThe dealer gives you 2 cards, face up.", "DEAL", "dealt"),
            new Step("You have <b>12</b> (7 + 5).\nThe dealer shows a 10. His second card stays hidden\nuntil you finish.", "NEXT", null, "cards"),
            new Step("12 is low: you can safely take another card.\nPress <b>HIT</b>.", "HIT", "hit"),
            new Step("<b>20!</b> A very strong hand.\nKeep it: press <b>STAND</b>. Then the dealer plays.", "STAND", "resolved"),
            new Step("The dealer <b>must draw until 17</b>. He made 17, you had 20:\n<b>you win 1:1</b>. A Blackjack (Ace + 10 card) pays 3:2.\nOver 21 = you lose immediately.", "NEXT"),
            new Step("<b>Tutorial complete!</b>\nDrop your chips in the yellow circle, then A = DEAL.\nY = HIT, X = STAND, B = LEAVE. Good luck!", "NEXT"),
        };
        stepIndex = 0;
        waiting = false;
        phase = Phase.Betting;
        RefreshUI();
    }

    private void NextStep()
    {
        waiting = false;
        stepIndex++;
        if (stepIndex >= steps.Count)
        {
            stepIndex = -1;
            tutorialDone = true;
            message = "Your turn! Grab your chips and drop them in the yellow circle.";
        }
        RefreshUI();
    }

    private void Raise(string ev)
    {
        if (InTutorial && waiting && CurrentStep.waitFor == ev) NextStep();
    }

    // SKIP: stops the tutorial where it is. A hand already dealt is played normally (with random cards from now on).
    private void SkipTutorial()
    {
        stepIndex = -1;
        waiting = false;
        tutorialDone = true;
        forced.Clear();
        if (phase == Phase.PlayerTurn) message = "Tutorial skipped. Finish this hand: HIT or STAND.";
        else if (phase == Phase.Picking) message = "Tutorial skipped. Add chips, then OK.";
        else
        {
            phase = Phase.Betting;
            message = bet > 0 ? "Tutorial skipped. Bet " + bet + ". Press DEAL to play." : "Tutorial skipped. Grab your chips and drop them in the yellow circle.";
        }
        RefreshUI();
    }

    // ================================================================ cycle de vie

    private void Start()
    {
        cardClip = MakeCardSound();
        chipClip = MakeChipSound();
        Shuffle();
        BuildFrame();
        slotAction = new string[slots.Length];
        slotLabels = new TMP_Text[slots.Length][];
        for (int i = 0; i < slots.Length; i++)
            slotLabels[i] = slots[i] != null ? slots[i].GetComponentsInChildren<TMP_Text>(true) : new TMP_Text[0];
        message = "";
        UpdateTotals();
        RefreshUI();
    }

    private void Update()
    {
        if (frameOn)
        {
            float s = 1f + 0.06f * Mathf.Sin(Time.time * 7f);
            frame.localScale = new Vector3(s, 1f, s);
            arrow.localPosition = frameBounds.center + Vector3.up * (frameBounds.extents.y + 0.07f + 0.02f * Mathf.Sin(Time.time * 5f));
            arrow.localRotation = Quaternion.Euler(0f, Time.time * 90f, 0f) * Quaternion.Euler(45f, 0f, 45f);
        }
    }

    private void LateUpdate()
    {
        // the totals always turn towards the player's eyes (the headset's centre eye in VR:
        // the camera with the highest depth is not always the one the player sees through)
        Transform eyes = VrComfort.Head();
        if (eyes == null) { var cam = PlayerCamera(); eyes = cam != null ? cam.transform : null; }
        if (eyes == null) return;
        foreach (var t in new[] { playerTotal, dealerTotal })
        {
            if (t == null) continue;
            Transform badge = BadgeOf(t);
            if (badge != t.transform)   // text 8 mm in front of its dark background: no flicker between them
            {
                var lp = t.transform.localPosition;
                if (lp.z > -0.008f) t.transform.localPosition = new Vector3(lp.x, lp.y, -0.008f);
            }
            Vector3 d = badge.position - eyes.position;
            if (d.sqrMagnitude > 1e-4f) badge.rotation = Quaternion.LookRotation(d);
        }
    }

    private static Camera PlayerCamera()
    {
        Camera best = null;
        foreach (var c in Camera.allCameras) if (best == null || c.depth > best.depth) best = c;
        return best;
    }

    // ================================================================ buttons

    // One method per slot: the role of each button changes with the phase.
    public void Slot0() => Press(0);
    public void Slot1() => Press(1);
    public void Slot2() => Press(2);
    public void Slot3() => Press(3);
    public void Slot4() => Press(4);
    public void Slot5() => Press(5);

    private void Press(int i)
    {
        if (slotAction == null || i >= slotAction.Length || string.IsNullOrEmpty(slotAction[i])) return;
        string a = slotAction[i];
        if (a == "SKIP") { if (InTutorial && !waiting) SkipTutorial(); return; }
        if (InTutorial && (waiting || a != CurrentStep.action)) return;   // only the framed button responds
        Do(a);
        if (InTutorial && !waiting && a == CurrentStep.action)
        {
            if (CurrentStep.waitFor == null) NextStep();
            else { waiting = true; RefreshUI(); }
        }
    }

    private void Do(string a)
    {
        switch (a)
        {
            case "PLAY":
                if (seatEyes != null) CasinoPlayer.Sit(seatEyes);
                if (CasinoBank.Credits < 5) CasinoBank.Win(500);
                if (!tutorialDone) { StartTutorial(); return; }
                EnterBetting("Welcome back! Grab your chips and drop them in the yellow circle.");
                break;
            case "LEAVE":
                ClearBet(true);
                if (standSpot != null) CasinoPlayer.Stand(standSpot);
                phase = Phase.Idle;
                message = "";
                RefreshUI();
                break;
            case "RULES":
                StartTutorial();
                break;
            case "BET":
                phase = Phase.Picking;
                message = "Add chips. You have " + CasinoBank.Credits + " credits.";
                RefreshUI();
                break;
            case "+5": AddBet(5); break;
            case "+25": AddBet(25); break;
            case "+100": AddBet(100); break;
            case "ALLIN": SetBet(CasinoBank.Credits / 5 * 5); break;
            case "CLEAR":
                ClearBet(true);
                if (phase == Phase.Betting) message = "Your chips are back in front of you. Drop chips in the yellow circle.";
                RefreshUI();
                break;
            case "OK":
                EnterBetting(bet > 0 ? "Bet " + bet + ". Press DEAL to play." : "No bet yet. Drop chips in the yellow circle.");
                break;
            case "DEAL":
                if (InTutorial) { forced.Clear(); foreach (int c in new[] { 6, 48, 17, 32, 46 }) forced.Enqueue(c); }   // 7, 10 | 5, 7 hidden | 8
                StartCoroutine(Round());
                break;
            case "HIT": StartCoroutine(HitRoutine()); break;
            case "STAND": StartCoroutine(DealerTurn()); break;
            case "NEXT": break;
        }
    }

    // ================================================================ physical chips (BlackjackChipBetting)
    public bool AcceptsChips => !InTutorial && (phase == Phase.Betting || phase == Phase.Picking);
    public int CurrentBet => bet;

    // a real chip dropped on the bet circle
    public bool DropChip(int value)
    {
        if (!AcceptsChips) return false;
        if (bet + value > CasinoBank.Credits)
        {
            message = "Not enough credits for that chip (you have " + CasinoBank.Credits + ").";
            RefreshUI();
            return false;
        }
        AddBet(value);
        phase = Phase.Betting;
        message = "Bet <b>" + bet + "</b>. Drop more chips, or press DEAL.";
        RefreshUI();
        return true;
    }

    // ================================================================ bet

    private void AddBet(int v)
    {
        if (bet + v > CasinoBank.Credits) return;
        SetBet(bet + v);
    }

    private void SetBet(int v)
    {
        bet = Mathf.Max(0, v);
        if (betStack != null) Destroy(betStack);
        betStack = bet > 0 ? MakeStack(bet, betCircle.position) : null;
        if (betStack != null) StartCoroutine(Drop(betStack.transform));
        Click();
        message = "Bet " + bet + "  (you have " + CasinoBank.Credits + ")";
        RefreshUI();
    }

    private void ClearBet(bool slideBack)
    {
        bet = 0;
        if (betStack == null) return;
        if (slideBack) StartCoroutine(Slide(betStack.transform, playerChips.position, 0.35f, 0.03f, true));
        else Destroy(betStack);
        betStack = null;
    }

    private IEnumerator Drop(Transform t)
    {
        Vector3 end = t.position;
        yield return Tween(0.15f, e => t.position = end + Vector3.up * (0.04f * (1f - e)));
    }

    // ================================================================ a hand

    private IEnumerator Round()
    {
        phase = Phase.Busy;
        if (bet <= 0 || !CasinoBank.TryBet(bet)) { EnterBetting("Not enough credits for this bet."); yield break; }
        if (betStack == null) betStack = MakeStack(bet, betCircle.position);
        message = "Bets are placed...";
        RefreshUI();

        if (shoe.Count < 20)
        {
            message = "Shuffling the cards...";
            RefreshUI();
            Shuffle();
            yield return new WaitForSeconds(1.2f);
        }

        message = "Dealing...";
        RefreshUI();
        yield return DealCard(true, true);
        yield return DealCard(false, true);
        yield return DealCard(true, true);
        yield return DealCard(false, false);   // hidden card
        yield return dealer.Rest(true, 0.3f);

        int p = Total(playerCards);
        bool dealerBj = Total(dealerCards) == 21;
        if (p == 21 || dealerBj)
        {
            if (dealerBj) { message = "The dealer checks his hidden card..."; RefreshUI(); yield return new WaitForSeconds(0.6f); }
            yield return RevealHole();
            yield return Resolve();
            yield break;
        }

        phase = Phase.PlayerTurn;
        message = "You have " + p + ". HIT or STAND?";
        RefreshUI();
        Raise("dealt");
    }

    private IEnumerator HitRoutine()
    {
        phase = Phase.Busy;
        RefreshUI();
        yield return DealCard(true, true);
        yield return dealer.Rest(true, 0.3f);
        int p = Total(playerCards);
        if (p > 21) { yield return Resolve(); yield break; }   // bust: the dealer collects without playing
        if (p == 21) { yield return DealerTurn(); yield break; }
        phase = Phase.PlayerTurn;
        message = "You have " + p + ". HIT or STAND?";
        RefreshUI();
        Raise("hit");
    }

    private IEnumerator DealerTurn()
    {
        phase = Phase.Busy;
        message = "Dealer's turn.";
        RefreshUI();
        yield return RevealHole();
        while (Total(dealerCards) < 17)
        {
            yield return new WaitForSeconds(0.35f);
            yield return DealCard(false, true);
        }
        yield return dealer.Rest(true, 0.3f);
        yield return Resolve();
    }

    private IEnumerator Resolve()
    {
        phase = Phase.Busy;
        int p = Total(playerCards), d = Total(dealerCards);
        bool playerBj = p == 21 && playerCards.Count == 2;
        bool dealerBj = d == 21 && dealerCards.Count == 2;
        int payout;   // what the player gets back (bet included)

        if (p > 21) { payout = 0; message = "Bust! You lose " + bet + "."; }
        else if (playerBj && !dealerBj) { payout = bet + bet * 3 / 2; message = "BLACKJACK! You win " + (bet * 3 / 2) + "!"; }
        else if (dealerBj && !playerBj) { payout = 0; message = "Dealer has Blackjack. You lose " + bet + "."; }
        else if (d > 21) { payout = bet * 2; message = "Dealer busts! You win " + bet + "!"; }
        else if (p > d) { payout = bet * 2; message = "You win " + bet + "!"; }
        else if (p == d) { payout = bet; message = "Push. Your bet comes back."; }
        else { payout = 0; message = "Dealer wins. You lose " + bet + "."; }
        RefreshUI();

        if (betStack == null) betStack = MakeStack(bet, betCircle.position);
        if (payout > bet)
        {
            if (winClip != null && sfx != null) sfx.PlayOneShot(winClip, 0.7f);
            var win = MakeStack(payout - bet, chipTray.position);   // the dealer puts the winnings next to the bet
            Click();
            yield return CarryWithHand(win.transform, betCircle.position + betCircle.right * 0.05f, 0.55f);
            yield return new WaitForSeconds(0.6f);
            StartCoroutine(Slide(win.transform, playerChips.position, 0.5f, 0.04f, true));
            yield return Slide(betStack.transform, playerChips.position, 0.5f, 0.04f, true);
            Click();
        }
        else if (payout == bet)
        {
            yield return new WaitForSeconds(0.6f);
            yield return Slide(betStack.transform, playerChips.position, 0.5f, 0.04f, true);
            Click();
        }
        else
        {
            yield return new WaitForSeconds(0.8f);
            yield return CarryWithHand(betStack.transform, chipTray.position, 0.6f, true);   // the dealer collects the bet
            Click();
        }
        betStack = null;
        if (payout > 0) CasinoBank.Win(payout);
        RefreshUI();

        yield return new WaitForSeconds(1.5f);
        yield return CollectCards();

        string result = message;
        if (CasinoBank.Credits < 5) { CasinoBank.Win(500); result += " The house offers you 500 credits."; }
        bet = 0;   // like a real table: every hand, you place your chips again
        EnterBetting(result + " Drop chips in the yellow circle for the next hand.");
        Raise("resolved");
    }

    // ================================================================ dealer gestures

    // One card: the left hand draws it from the shoe, the right hand takes it and puts it down (or slides it) in its place.
    private IEnumerator DealCard(bool toPlayer, bool faceUp)
    {
        var hand = toPlayer ? playerCards : dealerCards;
        Transform spot = toPlayer ? playerSpot : dealerSpot;
        int i = hand.Count;
        Vector3 target = spot.position + spot.right * (0.024f * i) + spot.forward * (0.012f * i) + spot.up * (0.0006f * i);

        var card = PlayingCard.Create(Draw(), cardMaterial, transform);
        Quaternion down = shoeExit.rotation * Quaternion.Euler(0f, 0f, 180f);
        card.transform.SetPositionAndRotation(shoeExit.position, down);
        hand.Add(card);
        if (!faceUp) holeCard = card;

        // 1. both hands get into place
        dealer.LookAt(shoeExit.position);
        var r = StartCoroutine(dealer.MoveHand(true, handoff.position + Vector3.up * 0.03f, 0.3f));
        yield return dealer.MoveHand(false, shoeExit.position + Vector3.up * 0.03f, 0.25f);
        yield return r;

        // 2. the left hand slides the card out of the shoe to the right hand
        PlaySound(cardClip, card.transform.position, 0.5f);
        yield return MoveCard(card.transform, handoff.position, down, 0.28f, 0.01f, false);
        StartCoroutine(dealer.Rest(false, 0.35f));

        // 3. the right hand carries the card as far as its arm allows, turning it over if needed
        dealer.LookAt(target);
        Vector3 carry = dealer.Reachable(target + Vector3.up * 0.01f, true);
        Quaternion final = spot.rotation * (faceUp ? Quaternion.identity : Quaternion.Euler(0f, 0f, 180f));
        Vector3 startPos = card.transform.position;
        yield return Tween(0.42f, e =>
        {
            Vector3 p = Vector3.Lerp(startPos, carry, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 0.05f);
            Quaternion yaw = Quaternion.Slerp(shoeExit.rotation, spot.rotation, e);
            card.transform.SetPositionAndRotation(p, yaw * Quaternion.Euler(0f, 0f, faceUp ? 180f * (1f - e) : 180f));
            dealer.SetRight(p + Vector3.up * 0.025f);
        });

        // 4. released: the card slides on the felt to its place
        PlaySound(cardClip, card.transform.position, 0.8f);
        Vector3 from = card.transform.position;
        float dist = Vector3.Distance(from, target);
        yield return Tween(Mathf.Clamp(dist * 1.4f, 0.08f, 0.3f), e =>
        {
            float s = 1f - (1f - e) * (1f - e);   // decelerates
            card.transform.SetPositionAndRotation(Vector3.Lerp(from, target, s), final);
        });
        card.transform.SetPositionAndRotation(target, final);
        UpdateTotals();
        dealer.LookAt(null);
    }

    private IEnumerator RevealHole()
    {
        if (holeCard == null) yield break;
        var card = holeCard;
        dealer.LookAt(card.transform.position);
        yield return dealer.MoveHand(true, card.transform.position + Vector3.up * 0.03f, 0.3f);
        Vector3 basePos = card.transform.position;
        Quaternion baseRot = dealerSpot.rotation;
        PlaySound(cardClip, basePos, 0.6f);
        yield return Tween(0.4f, e =>
        {
            Vector3 p = basePos + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 0.05f);
            card.transform.SetPositionAndRotation(p, baseRot * Quaternion.Euler(0f, 0f, 180f * (1f - e)));
            dealer.SetRight(p + Vector3.up * 0.03f);
        });
        card.transform.SetPositionAndRotation(basePos, baseRot);
        holeCard = null;
        UpdateTotals();
        dealer.LookAt(null);
        StartCoroutine(dealer.Rest(true, 0.3f));
        yield return new WaitForSeconds(0.25f);
    }

    // The dealer collects the player's cards then their own and puts them in the discard tray.
    private IEnumerator CollectCards()
    {
        foreach (var hand in new[] { playerCards, dealerCards })
        {
            if (hand.Count == 0) continue;
            Vector3 center = hand[0].transform.position;
            Vector3 grab = dealer.Reachable(center + Vector3.up * 0.01f, true);
            dealer.LookAt(center);
            yield return dealer.MoveHand(true, grab + Vector3.up * 0.02f, 0.3f);

            var starts = new List<Vector3>();
            foreach (var c in hand) starts.Add(c.transform.position);
            yield return Tween(0.25f, e =>
            {
                for (int k = 0; k < hand.Count; k++)
                    hand[k].transform.position = Vector3.Lerp(starts[k], grab + Vector3.up * (0.0006f * k), e);
            });
            PlaySound(cardClip, grab, 0.5f);

            Vector3 d0 = grab;
            yield return Tween(0.4f, e =>
            {
                Vector3 p = Vector3.Lerp(d0, discard.position, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 0.04f);
                for (int k = 0; k < hand.Count; k++) hand[k].transform.position = p + Vector3.up * (0.0006f * k);
                dealer.SetRight(p + Vector3.up * 0.025f);
            });
            foreach (var c in hand) Destroy(c.gameObject);
            hand.Clear();
        }
        holeCard = null;
        UpdateTotals();
        dealer.LookAt(null);
        yield return dealer.Rest(true, 0.3f);
    }

    // The dealer takes an object (as far as possible), brings it closer and puts it at "to".
    private IEnumerator CarryWithHand(Transform obj, Vector3 to, float duration, bool destroyAtEnd = false)
    {
        Vector3 objPos = obj.position;
        Vector3 reach = dealer.Reachable(objPos, true);
        dealer.LookAt(objPos);
        yield return dealer.MoveHand(true, reach + Vector3.up * 0.03f, 0.3f);
        if (Vector3.Distance(reach, objPos) > 0.01f) yield return Slide(obj, reach, 0.2f, 0f);
        Vector3 toReach = dealer.Reachable(to, true);
        Vector3 a = obj.position;
        yield return Tween(duration, e =>
        {
            Vector3 p = Vector3.Lerp(a, toReach, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 0.04f);
            obj.position = p;
            dealer.SetRight(p + Vector3.up * 0.03f);
        });
        if (Vector3.Distance(toReach, to) > 0.01f) yield return Slide(obj, to, 0.2f, 0f);
        dealer.LookAt(null);
        StartCoroutine(dealer.Rest(true, 0.3f));
        if (destroyAtEnd) Destroy(obj.gameObject);
    }

    // ================================================================ small animation tools

    private static IEnumerator Tween(float duration, Action<float> step)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, duration))
        {
            step(Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        step(1f);
    }

    private IEnumerator MoveCard(Transform card, Vector3 to, Quaternion rot, float duration, float arc, bool rightHand)
    {
        Vector3 from = card.position;
        yield return Tween(duration, e =>
        {
            Vector3 p = Vector3.Lerp(from, to, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * arc);
            card.SetPositionAndRotation(p, rot);
            if (rightHand) dealer.SetRight(p + Vector3.up * 0.025f); else dealer.SetLeft(p + Vector3.up * 0.025f);
        });
    }

    private static IEnumerator Slide(Transform obj, Vector3 to, float duration, float arc, bool destroyAtEnd = false)
    {
        if (obj == null) yield break;
        Vector3 from = obj.position;
        yield return Tween(duration, e => { if (obj != null) obj.position = Vector3.Lerp(from, to, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * arc); });
        if (destroyAtEnd && obj != null) Destroy(obj.gameObject);
    }

    // ================================================================ chips

    private GameObject MakeStack(int amount, Vector3 pos)
    {
        var root = new GameObject("Chips_" + amount);
        root.transform.SetParent(transform, false);
        root.transform.position = pos;
        int n = 0;
        for (int v = 0; v < ChipValues.Length && n < 30; v++)
        {
            while (amount >= ChipValues[v] && n < 30)
            {
                amount -= ChipValues[v];
                var chip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(chip.GetComponent<Collider>());
                chip.name = "Chip_" + ChipValues[v];
                chip.transform.SetParent(root.transform, false);
                chip.transform.localScale = new Vector3(0.039f, 0.0017f, 0.039f);
                // slight irregularity: a real stack is never perfectly straight
                chip.transform.localPosition = new Vector3(UnityEngine.Random.Range(-0.0012f, 0.0012f), 0.0017f + n * 0.0035f, UnityEngine.Random.Range(-0.0012f, 0.0012f));
                chip.transform.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                var mat = chipMaterials != null && chipMaterials.Length > 3 ? chipMaterials[3 - v] : null;   // 100 black, 25 green, 10 blue, 5 red
                if (mat != null) chip.GetComponent<MeshRenderer>().sharedMaterial = mat;
                n++;
            }
        }
        return root;
    }

    // ================================================================ cards and scores

    private void Shuffle()
    {
        shoe.Clear();
        for (int d = 0; d < 2; d++) for (int i = 0; i < 52; i++) shoe.Add(i);
        for (int i = shoe.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); (shoe[i], shoe[j]) = (shoe[j], shoe[i]); }
    }

    private int Draw()
    {
        if (forced.Count > 0) return forced.Dequeue();
        int c = shoe[shoe.Count - 1];
        shoe.RemoveAt(shoe.Count - 1);
        return c;
    }

    private static int Total(List<PlayingCard> hand, PlayingCard skip = null)
    {
        int total = 0, aces = 0;
        foreach (var c in hand)
        {
            if (c == skip) continue;
            total += c.Points;
            if (c.Rank == 0) aces++;
        }
        while (total > 21 && aces > 0) { total -= 10; aces--; }
        return total;
    }

    private string PlayerText()
    {
        if (playerCards.Count == 0) return "";
        int p = Total(playerCards);
        return p > 21 ? "BUST " + p : (p == 21 && playerCards.Count == 2 ? "BLACKJACK" : p.ToString());
    }

    private string DealerText()
    {
        if (dealerCards.Count == 0) return "";
        if (holeCard != null) return Total(dealerCards, holeCard) + " + ?";
        int d = Total(dealerCards);
        return d > 21 ? "BUST " + d : d.ToString();
    }

    private void UpdateTotals()
    {
        SetBadge(playerTotal, PlayerText());
        SetBadge(dealerTotal, DealerText());
        RefreshScreen();
    }

    // the total's text sits on a small "..._Badge" panel (dark background) that turns towards the player
    private static Transform BadgeOf(TextMeshPro t) =>
        t.transform.parent != null && t.transform.parent.name.EndsWith("Badge") ? t.transform.parent : t.transform;

    private static void SetBadge(TextMeshPro t, string text)
    {
        if (t == null) return;
        t.text = text;
        BadgeOf(t).gameObject.SetActive(!string.IsNullOrEmpty(text));
    }

    // ================================================================ display and buttons

    private void EnterBetting(string msg)
    {
        phase = Phase.Betting;
        message = msg;
        RefreshUI();
    }

    private static string Label(string action)
    {
        switch (action)
        {
            case "ALLIN": return "ALL IN";
            default: return action;
        }
    }

    private List<string> VisibleActions()
    {
        var list = new List<string>();
        if (InTutorial) { if (!waiting) { list.Add(CurrentStep.action); list.Add("SKIP"); } return list; }
        int c = CasinoBank.Credits;
        switch (phase)
        {
            case Phase.Idle: list.Add("PLAY"); break;
            case Phase.Betting:
                // bets are made with the real chips (BlackjackChipBetting): no BET / RULES buttons here
                if (bet > 0 && bet <= c) list.Add("DEAL");
                if (bet > 0) list.Add("CLEAR");   // take your chips back (Y)
                list.Add("LEAVE");
                break;
            case Phase.Picking:
                foreach (var (a, v) in new[] { ("+5", 5), ("+25", 25), ("+100", 100) }) if (bet + v <= c) list.Add(a);
                if (c >= 5 && bet < c / 5 * 5) list.Add("ALLIN");
                if (bet > 0) list.Add("CLEAR");
                list.Add("OK");
                break;
            case Phase.PlayerTurn: list.Add("HIT"); list.Add("STAND"); break;
        }
        return list;
    }

    private void RefreshUI()
    {
        if (slotAction == null) return;   // not started yet
        var actions = VisibleActions();
        int n = Mathf.Min(actions.Count, slots.Length);
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == null) continue;
            bool on = i < n;
            slotAction[i] = on ? actions[i] : null;
            slots[i].SetActive(on);
            if (!on) continue;
            foreach (var t in slotLabels[i]) t.text = Label(actions[i]);
            var lp = slots[i].transform.localPosition;
            slots[i].transform.localPosition = new Vector3((i - (n - 1) / 2f) * slotSpacing, lp.y, lp.z);
        }

        // yellow tutorial frame
        frameOn = false;
        if (InTutorial && !waiting)
        {
            var targets = new List<Renderer>();
            if (CurrentStep.highlight == "cards") { foreach (var c in playerCards) targets.Add(c.GetComponent<Renderer>()); }
            for (int i = 0; i < n; i++)
                if (slotAction[i] == CurrentStep.action && CurrentStep.action != "NEXT") targets.AddRange(slots[i].GetComponentsInChildren<Renderer>());
            if (targets.Count == 0)   // NEXT: frame the NEXT button (not SKIP)
                for (int i = 0; i < n; i++) if (slotAction[i] == "NEXT") targets.AddRange(slots[i].GetComponentsInChildren<Renderer>());
            frameOn = ShowFrame(targets);
        }
        frame.gameObject.SetActive(frameOn);
        arrow.gameObject.SetActive(frameOn);
        RefreshScreen();
    }

    private void RefreshScreen()
    {
        string text;
        if (InTutorial)
        {
            text = "<color=#FFD54A><size=70%>TUTORIAL  " + (stepIndex + 1) + " / " + steps.Count + "</size></color>\n" + CurrentStep.text;
            if (!waiting) text += "\n<size=70%><color=#FFD54A>>> Press the highlighted button</color>   (SKIP to skip the tutorial)</size>";
            if (playerCards.Count > 0) text += "\n<size=70%>YOU " + PlayerText() + "     DEALER " + DealerText() + "</size>";
        }
        else if (phase == Phase.Idle)
            text = "<b>BLACKJACK</b>\nPress <b>PLAY</b> to sit at the table.\n<size=70%>Credits " + CasinoBank.Credits + "</size>";
        else
        {
            text = "<b>" + message + "</b>";
            if (playerCards.Count > 0) text += "\nYOU <color=#FFD54A>" + PlayerText() + "</color>     DEALER <color=#FFD54A>" + DealerText() + "</color>";
            text += "\n<size=75%>Bet <color=#FFD54A>" + bet + "</color>     Credits <color=#FFD54A>" + CasinoBank.Credits + "</color></size>";
        }
        if (screen != null) screen.text = text;
        if (screenMirror != null) screenMirror.text = text;
    }

    // ---------------------------------------------------------------- yellow frame

    private void BuildFrame()
    {
        frame = new GameObject("Tutorial_Frame").transform;
        frame.SetParent(transform, false);
        for (int i = 0; i < 4; i++) Bar(frame, "Rim_" + i);
        arrow = Bar(transform, "Tutorial_Arrow").transform;
        arrow.localScale = Vector3.one * 0.03f;
        frame.gameObject.SetActive(false);
        arrow.gameObject.SetActive(false);
    }

    private GameObject Bar(Transform parent, string name)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(go.GetComponent<Collider>());
        go.name = name;
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<MeshRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (highlightMaterial != null) r.sharedMaterial = highlightMaterial;
        return go;
    }

    // Flat frame (in the table's space) around the given objects.
    private bool ShowFrame(List<Renderer> rends)
    {
        bool any = false;
        Bounds b = default;
        foreach (var r in rends)
        {
            if (r == null || r.transform.IsChildOf(frame) || r.transform == arrow) continue;
            Bounds w = r.bounds;
            for (int k = 0; k < 8; k++)
            {
                Vector3 c = w.center + Vector3.Scale(w.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                Vector3 l = transform.InverseTransformPoint(c);
                if (!any) { b = new Bounds(l, Vector3.zero); any = true; } else b.Encapsulate(l);
            }
        }
        if (!any) return false;
        frameBounds = b;
        const float pad = 0.015f, th = 0.006f;
        float sx = b.size.x + 2f * pad, sz = b.size.z + 2f * pad, y = b.max.y - b.center.y + 0.003f;
        frame.localPosition = b.center;
        frame.localRotation = Quaternion.identity;
        Place(frame.GetChild(0), new Vector3(0f, y, sz / 2f), new Vector3(sx + th, th, th));
        Place(frame.GetChild(1), new Vector3(0f, y, -sz / 2f), new Vector3(sx + th, th, th));
        Place(frame.GetChild(2), new Vector3(sx / 2f, y, 0f), new Vector3(th, th, sz + th));
        Place(frame.GetChild(3), new Vector3(-sx / 2f, y, 0f), new Vector3(th, th, sz + th));
        return true;
    }

    private static void Place(Transform t, Vector3 p, Vector3 s) { t.localPosition = p; t.localScale = s; }

    // ================================================================ sounds (generated, no audio file needed)

    private void Click() { if (betCircle != null) PlaySound(chipClip, betCircle.position, 0.8f); }

    private void PlaySound(AudioClip clip, Vector3 at, float volume)
    {
        if (sfx == null || clip == null) return;
        sfx.transform.position = at;
        sfx.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
        sfx.PlayOneShot(clip, volume);
    }

    // "frrt" of a card sliding on the felt: filtered noise with a fast attack
    private static AudioClip MakeCardSound()
    {
        const int rate = 44100; int n = rate / 8;
        var data = new float[n];
        var rng = new System.Random(1);
        float lp = 0f, prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / n;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += 0.35f * (noise - lp);              // low-pass
            float hp = lp - prev; prev = lp;          // high-pass: removes the bass
            float env = Mathf.Min(1f, t * 40f) * Mathf.Pow(1f - t, 3f);
            data[i] = hp * env * 2.2f;
        }
        var clip = AudioClip.Create("Card", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // "click" of ceramic chips: a few short, ringing impacts
    private static AudioClip MakeChipSound()
    {
        const int rate = 44100; int n = rate / 4;
        var data = new float[n];
        var rng = new System.Random(2);
        float[] hits = { 0f, 0.035f, 0.06f, 0.1f };
        foreach (float h in hits)
        {
            int start = (int)(h * rate);
            float f = 2900f + (float)rng.NextDouble() * 900f;
            for (int i = 0; i < rate / 20 && start + i < n; i++)
            {
                float t = (float)i / rate;
                float s = Mathf.Sin(2f * Mathf.PI * f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * f * 1.7f * t) * 0.3f + (float)(rng.NextDouble() - 0.5) * 0.4f * Mathf.Exp(-t * 900f);
                data[start + i] += s * Mathf.Exp(-t * 90f) * 0.5f;
            }
        }
        var clip = AudioClip.Create("Chips", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
