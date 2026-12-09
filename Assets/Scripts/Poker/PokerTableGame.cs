using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Oculus.Interaction;
using TMPro;
using UnityEngine;

// Poker table with a dealer (Casino Hold'em), set up in the casino (menu "Casino/17").
// Same ideas as the blackjack table (BlackjackTableGame):
//  - PLAY: the player sits down (CasinoPlayer.Sit). LEAVE: they stand up in front of the table.
//  - A row of poke buttons whose role changes with the moment (PLAY / DEAL / CALL / FOLD ...).
//  - Physical chips: the player's chips (CasinoBank) are stacked in front of them, on the right. To bet the ANTE,
//    the player picks up a chip and drops it on the gold ANTE circle. Grabbing a chip in the middle of a stack also
//    takes every chip above it. A chip dropped anywhere else goes back to the player's stacks.
//  - The dealer deals with his hands (BlackjackDealer: IK), from the shoe.
//  - Guided tutorial on the first PLAY: a yellow frame surrounds the only thing to do.
// Rules (Casino Hold'em, the poker played against the house):
//  1. ANTE, then DEAL: 2 cards for the player (face up), 2 for the dealer (face down), 3 shared cards (the flop).
//  2. CALL (pay 2x the ante) to see the last 2 shared cards, or FOLD (the ante is lost).
//  3. Best 5-card hand with your 2 cards + the 5 shared cards. The dealer must have a pair of 4s or better ("qualify"):
//     if not, the ante pays 1:1 and the call comes back. If he qualifies: the best hand wins, ante and call pay 1:1.
public class PokerTableGame : MonoBehaviour
{
    [Header("Dealer and cards")]
    public BlackjackDealer dealer;
    public Material cardMaterial;
    [Tooltip("Shoe exit: the card comes out face down, oriented like this point.")]
    public Transform shoeExit;
    [Tooltip("In front of the dealer: the left hand passes the card to the right hand here.")]
    public Transform handoff;
    [Tooltip("First card of the player / of the dealer / of the shared cards (orientation = reading direction).")]
    public Transform playerSpot, dealerSpot, boardSpot;
    public Transform discard;

    [Header("Chips")]
    public Transform anteCircle;
    public Transform callCircle;
    public Transform playerChips;
    public Transform chipTray;
    [Tooltip("Materials of the 5, 10, 25 and 100 chips.")]
    public Material[] chipMaterials = new Material[4];
    [Tooltip("Grabbable chip (Assets/Casino/Prefabs/Chip.prefab): the player's chips are made from it.")]
    public GameObject chipPrefab;
    [Tooltip("Material of the 1 chip (white).")]
    public Material whiteChipMaterial;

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
    public TextMeshPro playerHandText, dealerHandText;
    [Tooltip("Glowing yellow material of the tutorial frame.")]
    public Material highlightMaterial;

    [Header("Sounds")]
    public AudioSource sfx;
    public AudioClip winClip;

    // ================================================================ state

    private enum Phase { Idle, Betting, Busy, Decision }
    private Phase phase = Phase.Idle;

    private const float CardGap = 0.07f;   // distance between two cards side by side

    private readonly List<int> deck = new List<int>();
    private readonly Queue<int> forced = new Queue<int>();   // forced cards (tutorial hand)
    private readonly List<PlayingCard> playerCards = new List<PlayingCard>();
    private readonly List<PlayingCard> dealerCards = new List<PlayingCard>();
    private readonly List<PlayingCard> boardCards = new List<PlayingCard>();
    private bool dealerHidden;
    private GameObject anteStack, callStack;
    private int bet, lastBet, call;
    private string message = "";

    private string[] slotAction;
    private TMP_Text[][] slotLabels;
    private Transform frame, arrow;
    private Bounds frameBounds;
    private bool frameOn;

    private AudioClip cardClip, chipClip;
    private static readonly int[] ChipValues = { 100, 25, 10, 5 };

    // ================================================================ physical chips of the player

    private const float ChipDiameter = 0.04f, ChipThick = 0.005f;
    private const int HomePerColumn = 12;            // chips per stack in front of the player, then a new stack behind
    private const float BetRadius = 0.1f;            // a chip dropped this close to the circle's centre goes onto it
    private const float MaxDropHeight = 0.35f;       // ...if it is dropped at most this high above the felt
    private const string BetKey = "ANTE";

    private class TableChip
    {
        public GameObject go;
        public Rigidbody rb;
        public Grabbable grab;
        public Collider[] cols;
        public int type;                 // CasinoBank chip type (0 = 1, 1 = 5, 2 = 10, 3 = 25, 4 = 100)
        public string pile;              // "H<type>" = player's stack, BetKey = the ante circle; null = in hand
        public bool held;
        public bool aimIn;               // VR: the controller ray points into the ante circle while the chip is held
        public readonly List<TableChip> riders = new List<TableChip>();   // chips carried on top of this one
        public Coroutine move;
        public int Value => CasinoBank.ChipValues[type];
    }

    private readonly List<TableChip> chips = new List<TableChip>();
    private readonly Dictionary<string, List<TableChip>> piles = new Dictionary<string, List<TableChip>>();
    private TextMeshPro betLabel;
    private Transform chipRoot;
    private Renderer anteRing;
    private bool homeDirty;
    private static string HomeKey(int type) => "H" + type;
    private static bool IsHome(string key) => key != null && key.Length == 2 && key[0] == 'H';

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

    // Tutorial hand: you A-K of hearts, dealer 9-9, flop K-7-2, turn A, river 5.
    // After the flop you have a pair of Kings; at the end Two Pair (Aces and Kings) beats the dealer's pair of 9s.
    // (card id = suit * 13 + rank, suits: spades, hearts, clubs, diamonds; rank 0 = Ace ... 12 = King)
    private static readonly int[] TutorialCards = { 13, 34, 25, 47, 38, 19, 1, 26, 43 };

    private void StartTutorial()
    {
        if (CasinoBank.Credits < 30) CasinoBank.Win(500);
        ClearAllBets();
        steps = new List<Step>
        {
            new Step("<b>Welcome to Casino Hold'em!</b>\nThe poker of casinos: you play <b>against the dealer</b>.\nMake the best <b>5-card hand</b> with your 2 cards + 5 shared cards.", "NEXT"),
            new Step("<b>Hands, from weakest to strongest</b>\nHigh card, Pair, Two Pair, Three of a kind, Straight,\nFlush, Full House, Four of a kind, Straight Flush.", "NEXT"),
            new Step("These are <b>your chips</b>, on your right.\nWhite <b>1</b>, red <b>5</b>, blue <b>10</b>, green <b>25</b>, black <b>100</b>.", "NEXT", null, "chips"),
            new Step("<b>Grab a chip</b> (TRIGGER), <b>aim at the ANTE circle</b> with the ray\nand release the trigger: that's your bet.\nKeep twice as much in front of you, to be able to CALL.", "PLACE", null, "circle"),
            new Step("Your ante is placed. Press <b>A</b> to <b>DEAL</b>.\nYou get 2 cards face up, the dealer 2 face down,\nthen 3 <b>shared cards</b> (the flop) for both of you.", "DEAL", "dealt"),
            new Step("You have a <b>pair of Kings</b> (your King + the King on the table)\nwith an Ace. That's a strong hand!", "NEXT", null, "cards"),
            new Step("<b>CALL</b> = you pay <b>2x your ante</b> to see the last 2 shared cards.\n<b>FOLD</b> = you give up and lose your ante.\nWith a pair of Kings, press <b>A</b> to <b>CALL</b> (X = FOLD).", "CALL", "resolved"),
            new Step("The dealer must have a <b>pair of 4s or better</b> to play (\"qualify\").\nHe had a pair of 9s, you had <b>Two Pair</b>: <b>you win</b>!\nAnte and call pay 1:1. If he doesn't qualify, the ante pays and the call comes back.", "NEXT"),
            new Step("<b>Tutorial complete!</b>\nAnte: grab a chip, aim at the ANTE circle, release the trigger.\nA = DEAL / CALL, X = FOLD, Y = take back chips, B = LEAVE. Good luck!", "NEXT"),
        };
        stepIndex = 0;
        waiting = false;
        phase = Phase.Betting;
        homeDirty = true;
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
            message = "Your turn! Put chips on ANTE, then DEAL.";
        }
        RefreshUI();
    }

    private void Raise(string ev)
    {
        if (InTutorial && waiting && CurrentStep.waitFor == ev) NextStep();
    }

    // SKIP: stops the tutorial where it is. A hand already dealt is played normally.
    private void SkipTutorial()
    {
        stepIndex = -1;
        waiting = false;
        tutorialDone = true;
        if (phase == Phase.Decision) message = "Tutorial skipped. CALL or FOLD?";
        else if (phase != Phase.Busy)
        {
            forced.Clear();
            phase = Phase.Betting;
            homeDirty = true;
            message = bet > 0 ? "Tutorial skipped. Ante " + bet + ". Press DEAL to play." : "Tutorial skipped. Put chips on ANTE, then DEAL.";
        }
        RefreshUI();
    }

    // ================================================================ life cycle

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

        chipRoot = new GameObject("Player_Chips").transform;
        chipRoot.SetParent(transform, false);
        if (transform.parent != null)
        {
            var ring = transform.parent.Find("Ante_Circle");
            if (ring != null) anteRing = ring.GetComponent<Renderer>();
        }
        for (int t = 0; t < CasinoBank.ChipTypes; t++) piles[HomeKey(t)] = new List<TableChip>();
        piles[BetKey] = new List<TableChip>();
        CasinoBank.Changed += OnBankChanged;

        UpdateHands();
        RefreshUI();
    }

    private void OnDestroy() { CasinoBank.Changed -= OnBankChanged; }

    private void OnBankChanged() { homeDirty = true; }

    public bool IsBetting => phase == Phase.Betting;
    private bool SeatedHere => CasinoPlayer.Seated && seatEyes != null && CasinoPlayer.SeatPose == seatEyes;

    private void Update()
    {
        // the player stood up without LEAVE (B on the controller during a hand): fold if a decision is waiting,
        // and once the hand is over, clear the table as LEAVE does
        if (!SeatedHere)
        {
            if (phase == Phase.Decision) StartCoroutine(FoldRoutine());
            else if (phase == Phase.Betting) Do("LEAVE");
        }
        UpdateChips();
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
        // chips carried on top of a held chip follow it
        foreach (var c in chips)
        {
            if (!c.held || c.go == null) continue;
            Transform h = c.go.transform;
            for (int k = 0; k < c.riders.Count; k++)
                if (c.riders[k].go != null)
                    c.riders[k].go.transform.SetPositionAndRotation(h.position + h.up * (ChipThick * (k + 1)), h.rotation);
        }
        // the hand badges face the player's seat: they stay still (they don't swing around in VR)
        if (seatEyes == null) return;
        foreach (var t in new[] { playerHandText, dealerHandText })
        {
            if (t == null) continue;
            Transform badge = BadgeOf(t);
            Vector3 d = badge.position - seatEyes.position;
            d.y = 0f;
            if (d.sqrMagnitude > 1e-4f) badge.rotation = Quaternion.LookRotation(d);
        }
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
        if (a == "DEAL" && !CanDeal()) { RefreshUI(); return; }
        if (InTutorial && (waiting || a != CurrentStep.action)) return;   // only the framed button responds
        Do(a);
        if (InTutorial && !waiting && a == CurrentStep.action)
        {
            if (CurrentStep.waitFor == null) NextStep();
            else { waiting = true; RefreshUI(); }
        }
    }

    // An ante is on the circle, and the player keeps enough chips in front of them to CALL (2x the ante).
    private bool CanDeal()
    {
        int ante = BetOnCircle();
        if (ante <= 0) { message = "Put at least one chip on ANTE first."; return false; }
        if (FreeChipsValue() < 2 * ante)
        {
            message = "Keep <b>" + (2 * ante) + "</b> in front of you to be able to CALL (2x your ante).\nTake some chips off the ANTE circle.";
            return false;
        }
        return true;
    }

    private void Do(string a)
    {
        switch (a)
        {
            case "PLAY":
                if (seatEyes != null) CasinoPlayer.Sit(seatEyes);
                if (CasinoBank.Credits < 15) CasinoBank.Win(500);
                if (!tutorialDone) { StartTutorial(); return; }
                EnterBetting("Welcome back! Put chips on ANTE, then DEAL.");
                break;
            case "LEAVE":
                ClearAllBets();
                DespawnChips();
                if (standSpot != null && SeatedHere) CasinoPlayer.Stand(standSpot);
                phase = Phase.Idle;
                message = "";
                RefreshUI();
                break;
            case "RULES":
                StartTutorial();
                break;
            case "CLEAR":
                ClearAllBets();
                EnterBetting("Your chips are back in front of you.");
                break;
            case "REBET":
                EnterBetting(Rebet(lastBet) ? "Same ante as last time: " + lastBet + ". Press DEAL to play."
                                            : "Not enough chips to repeat your last ante.");
                break;
            case "DEAL":
                forced.Clear();
                if (InTutorial) foreach (int c in TutorialCards) forced.Enqueue(c);
                StartCoroutine(Round());
                break;
            case "CALL": StartCoroutine(CallRoutine()); break;
            case "FOLD": StartCoroutine(FoldRoutine()); break;
            case "NEXT": break;
        }
    }

    // ================================================================ bet (physical chips)

    private int BetOnCircle() => piles.TryGetValue(BetKey, out var p) ? p.Sum(c => c.Value) : 0;

    private int FreeChipsValue() => Enumerable.Range(0, CasinoBank.ChipTypes).Sum(t => piles[HomeKey(t)].Count * CasinoBank.ChipValues[t]);

    // Where chip number "index" of a stack sits: player's stacks on the right (one per colour, a new stack behind
    // every HomePerColumn chips), or the ante circle.
    private Vector3 PileSlot(string key, int index)
    {
        if (IsHome(key))
        {
            int t = key[1] - '0', col = index / HomePerColumn, row = index % HomePerColumn;
            Vector3 basePos = playerChips != null ? playerChips.position : transform.position;
            return basePos + transform.right * ((t - 2) * 0.055f) + transform.forward * (col * 0.05f)
                   + transform.up * (ChipThick * (row + 0.5f));
        }
        return anteCircle.position + transform.up * (0.0005f + ChipThick * (index + 0.5f));
    }

    private Material ChipMaterial(int type)
    {
        if (type == 0)
        {
            if (whiteChipMaterial == null && chipMaterials != null && chipMaterials.Length > 0 && chipMaterials[0] != null)
            {
                whiteChipMaterial = new Material(chipMaterials[0]) { name = "Chip_White_Runtime" };
                whiteChipMaterial.color = new Color(0.92f, 0.92f, 0.9f);
                if (whiteChipMaterial.HasProperty("_BaseColor")) whiteChipMaterial.SetColor("_BaseColor", new Color(0.92f, 0.92f, 0.9f));
            }
            return whiteChipMaterial;
        }
        return chipMaterials != null && chipMaterials.Length >= type ? chipMaterials[type - 1] : null;   // 5 red, 10 blue, 25 green, 100 black
    }

    private TableChip SpawnChip(int type, Vector3 pos)
    {
        GameObject prefab = chipPrefab;
#if UNITY_EDITOR
        if (prefab == null) prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Casino/Prefabs/Chip.prefab");
#endif
        GameObject go;
        if (prefab != null) go = Instantiate(prefab, pos, transform.rotation, chipRoot);
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);   // no prefab: still works with the mouse, not with VR hands
            go.transform.SetParent(chipRoot, false);
            go.transform.SetPositionAndRotation(pos, transform.rotation);
            go.AddComponent<Rigidbody>();
        }
        go.name = "Chip_" + CasinoBank.ChipValues[type];
        go.transform.localScale = new Vector3(ChipDiameter, ChipThick / 2f, ChipDiameter);   // Unity cylinder is 2 units high
        var mat = ChipMaterial(type);
        var rend = go.GetComponent<MeshRenderer>();
        if (mat != null && rend != null) rend.sharedMaterial = mat;
        foreach (var label in go.GetComponentsInChildren<TMP_Text>(true))
        {
            label.text = CasinoBank.ChipValues[type].ToString();
            label.color = type == 0 ? new Color(0.1f, 0.1f, 0.1f) : Color.white;
        }
        var c = new TableChip
        {
            go = go,
            rb = go.GetComponent<Rigidbody>(),
            grab = go.GetComponent<Grabbable>(),
            cols = go.GetComponentsInChildren<Collider>(true),
            type = type,
        };
        c.rb.isKinematic = true;   // chips stay neatly stacked; they only move when held or when the game moves them
        c.rb.interpolation = RigidbodyInterpolation.None;
        chips.Add(c);
        return c;
    }

    private void DestroyChip(TableChip c)
    {
        chips.Remove(c);
        if (c.pile != null && piles.TryGetValue(c.pile, out var p)) p.Remove(c);
        if (c.go != null) Destroy(c.go);
    }

    private void DespawnChips()
    {
        foreach (var c in chips.ToList()) DestroyChip(c);
        foreach (var p in piles.Values) p.Clear();
        RecountBet();
    }

    // The player's stacks always show their chips (CasinoBank) minus the chips on the circle.
    private void SyncHome()
    {
        homeDirty = false;
        if (phase == Phase.Idle || !CasinoPlayer.Seated) return;
        for (int t = 0; t < CasinoBank.ChipTypes; t++)
        {
            var home = piles[HomeKey(t)];
            int onCircle = chips.Count(x => x.type == t && x.pile == BetKey);
            int want = Mathf.Max(0, CasinoBank.ChipCount(t) - onCircle);
            while (home.Count > want) DestroyChip(home[home.Count - 1]);
            while (home.Count < want)
            {
                var c = SpawnChip(t, PileSlot(HomeKey(t), home.Count) + Vector3.up * 0.05f);
                c.pile = HomeKey(t);
                home.Add(c);
            }
            LayoutPile(HomeKey(t));
        }
        RefreshUI();
    }

    private bool IsHeld(TableChip c)
    {
        if (c.grab != null && c.grab.SelectingPointsCount > 0) return true;   // VR hand or controller
        if (SimpleGrab.IsHeld(c.rb)) return true;                             // controller grab (trigger)
#if UNITY_EDITOR
        if (DesktopTestController.Held != null && DesktopTestController.Held == c.rb) return true;   // mouse (desktop mode)
#endif
        return false;
    }

    private void UpdateChips()
    {
        if (homeDirty && !chips.Any(x => x.held)) SyncHome();
        foreach (var c in chips.ToList())
        {
            if (c.go == null) { chips.Remove(c); continue; }
            bool h = IsHeld(c);
            if (h) c.aimIn = AimAtCircle(c);
            if (h && !c.held) PickUp(c);
            else if (!h && c.held) Release(c);
        }
    }

    // VR: seated, the ante circle can be far from the hand, so a held chip also goes where the controller ray points.
    private bool AimAtCircle(TableChip c)
    {
        if (anteCircle == null || phase != Phase.Betting || !SimpleGrab.TryGetAim(c.rb, out Ray ray)) return false;
        var plane = new Plane(transform.up, anteCircle.position);
        if (!plane.Raycast(ray, out float d) || d > 3f) return false;
        return Vector3.ProjectOnPlane(ray.GetPoint(d) - anteCircle.position, transform.up).magnitude <= BetRadius * 1.3f;
    }

    // A chip is picked up: it leaves its stack, and the chips above it come along.
    private void PickUp(TableChip c)
    {
        c.held = true;
        if (c.move != null) { StopCoroutine(c.move); c.move = null; }
        c.riders.Clear();
        string from = c.pile;
        if (from != null && piles.TryGetValue(from, out var pile))
        {
            int i = pile.IndexOf(c);
            if (i >= 0)
            {
                int end = IsHome(from) ? Mathf.Min(pile.Count, (i / HomePerColumn + 1) * HomePerColumn) : pile.Count;
                for (int k = i + 1; k < end; k++) c.riders.Add(pile[k]);
                pile.RemoveRange(i, end - i);
            }
        }
        c.pile = null;
        foreach (var r in c.riders)
        {
            if (r.move != null) { StopCoroutine(r.move); r.move = null; }
            r.pile = null;
            SetCollidable(r, false);   // the chips on top don't block the hand or the mouse
        }
        if (from != null) LayoutPile(from);
        RecountBet();
        Click();
        if (!InTutorial && phase == Phase.Betting)
        {
            int v = c.Value + c.riders.Sum(x => x.Value);
            message = "Holding <b>" + v + "</b>. Aim at the ANTE circle with the ray (or put it on the circle) and release the trigger.\nRelease anywhere else to put it back.";
            RefreshUI();
        }
    }

    // A chip is released: onto the ante circle if it is close enough (and betting is open), otherwise back home.
    private void Release(TableChip c)
    {
        c.held = false;
        var group = new List<TableChip> { c };
        group.AddRange(c.riders);
        c.riders.Clear();
        foreach (var r in group) SetCollidable(r, true);

        bool near = NearBet(c.go.transform.position) || c.aimIn;   // dropped on the circle, or aimed at it with the ray
        c.aimIn = false;
        if (near && phase == Phase.Betting)
        {
            foreach (var g in group) { g.pile = BetKey; piles[BetKey].Add(g); }
            LayoutPile(BetKey);
            RecountBet();
            Click();
            message = "Ante <b>" + bet + "</b>. Add more chips, or press DEAL to play.";
            if (InTutorial && CurrentStep.action == "PLACE") NextStep();
            else RefreshUI();
            return;
        }

        var touched = new HashSet<string>();
        foreach (var g in group) { g.pile = HomeKey(g.type); piles[g.pile].Add(g); touched.Add(g.pile); }
        foreach (var k in touched) LayoutPile(k);
        RecountBet();
        if (near && phase != Phase.Betting) message = "No more bets during the hand.";
        RefreshUI();
    }

    // Is a point above (or very close to) the ante circle?
    private bool NearBet(Vector3 p)
    {
        if (anteCircle == null) return false;
        Vector3 d = p - anteCircle.position;
        float height = Vector3.Dot(d, transform.up);
        if (height < -0.05f || height > MaxDropHeight) return false;
        return Vector3.ProjectOnPlane(d, transform.up).magnitude <= BetRadius;
    }

    private static void SetCollidable(TableChip c, bool on)
    {
        if (c.cols == null) return;
        foreach (var col in c.cols) if (col != null) col.enabled = on;
    }

    // Slides every chip of a stack to its place (the held ones stay in the hand).
    private void LayoutPile(string key)
    {
        if (!piles.TryGetValue(key, out var pile)) return;
        for (int i = 0; i < pile.Count; i++)
        {
            var c = pile[i];
            if (c.held || c.go == null) continue;
            if (c.move != null) StopCoroutine(c.move);
            c.move = StartCoroutine(MoveChip(c, PileSlot(key, i)));
        }
        if (key == BetKey) UpdateBetLabel();
    }

    private IEnumerator MoveChip(TableChip c, Vector3 to)
    {
        Transform t = c.go.transform;
        if (!c.rb.isKinematic) c.rb.linearVelocity = Vector3.zero;
        c.rb.isKinematic = true;
        Vector3 from = t.position;
        Quaternion r0 = t.rotation, r1 = transform.rotation;
        float arc = Mathf.Min(0.05f, Vector3.Distance(from, to) * 0.3f);
        yield return Tween(0.2f, e =>
        {
            if (t == null) return;
            t.SetPositionAndRotation(Vector3.Lerp(from, to, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * arc), Quaternion.Slerp(r0, r1, e));
        });
        c.move = null;
    }

    // Amount written above the ante circle when it has chips.
    private void UpdateBetLabel()
    {
        var pile = piles[BetKey];
        if (pile.Count == 0)
        {
            if (betLabel != null) Destroy(betLabel.gameObject);
            betLabel = null;
            return;
        }
        if (betLabel == null) betLabel = MakeAmountLabel(chipRoot);
        betLabel.text = pile.Sum(c => c.Value).ToString();
        betLabel.transform.position = PileSlot(BetKey, pile.Count) + Vector3.up * 0.018f;
        betLabel.transform.rotation = transform.rotation * Quaternion.Euler(50f, 0f, 0f);
    }

    private static TextMeshPro MakeAmountLabel(Transform parent)
    {
        var go = new GameObject("Amount", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshPro>();
        t.fontSize = 0.32f;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = new Color(1f, 0.85f, 0.3f);
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.rectTransform.sizeDelta = new Vector2(0.08f, 0.03f);
        return t;
    }

    private void RecountBet()
    {
        if (phase == Phase.Busy || phase == Phase.Decision) return;   // during a hand, "bet" is the committed ante
        bet = BetOnCircle();
        if (betLabel != null && bet <= 0) UpdateBetLabel();
    }

    // CLEAR: every chip on the circle goes back to the player's stacks.
    private void ClearAllBets()
    {
        var pile = piles[BetKey];
        var touched = new HashSet<string>();
        foreach (var c in pile) { c.pile = HomeKey(c.type); piles[c.pile].Add(c); touched.Add(c.pile); }
        pile.Clear();
        UpdateBetLabel();
        foreach (var k in touched) LayoutPile(k);
        RecountBet();
        if (touched.Count > 0) Click();
    }

    // REBET: the same ante on the circle, with the chips the player has (largest first).
    private bool Rebet(int amount)
    {
        if (amount <= 0 || FreeChipsValue() < amount * 3) return false;   // ante + enough left to CALL
        int left = amount;
        var taken = new List<TableChip>();
        for (int t = CasinoBank.ChipTypes - 1; t >= 0 && left > 0; t--)
        {
            var home = piles[HomeKey(t)];
            int used = 0;
            while (left >= CasinoBank.ChipValues[t] && home.Count > used)
            {
                taken.Add(home[home.Count - 1 - used]);
                used++;
                left -= CasinoBank.ChipValues[t];
            }
        }
        if (left > 0) return false;
        foreach (var c in taken) { piles[c.pile].Remove(c); c.pile = BetKey; piles[BetKey].Add(c); }
        for (int t = 0; t < CasinoBank.ChipTypes; t++) LayoutPile(HomeKey(t));
        LayoutPile(BetKey);
        RecountBet();
        Click();
        return true;
    }

    // DEAL: the chips on the circle are paid to the house (CasinoBank) and can't be picked up any more.
    // They are grouped under one object (anteStack) so the dealer can carry them.
    private bool CommitBet()
    {
        var pile = piles[BetKey];
        if (pile.Count == 0) return false;
        var counts = new int[CasinoBank.ChipTypes];
        foreach (var c in pile) counts[c.type]++;
        if (!CasinoBank.TakeChips(counts)) return false;

        var root = new GameObject("Ante_Chips").transform;
        root.SetParent(transform, false);
        root.position = anteCircle.position;
        for (int i = 0; i < pile.Count; i++)
        {
            var c = pile[i];
            if (c.move != null) { StopCoroutine(c.move); c.move = null; }
            c.go.transform.SetPositionAndRotation(PileSlot(BetKey, i), transform.rotation);
            c.go.transform.SetParent(root, true);
            SetCollidable(c, false);
            if (c.grab != null) c.grab.enabled = false;
            foreach (var t in c.go.GetComponentsInChildren<Transform>(true))
                if (t != c.go.transform && t.name.StartsWith("ISDK")) t.gameObject.SetActive(false);   // no more grabbing
            chips.Remove(c);
        }
        if (betLabel != null) betLabel.transform.SetParent(root, true);
        betLabel = null;
        pile.Clear();
        anteStack = root.gameObject;
        return true;
    }

    // ================================================================ a hand

    private IEnumerator Round()
    {
        phase = Phase.Busy;
        bet = BetOnCircle();
        call = 0;
        if (bet <= 0 || !CommitBet()) { bet = 0; phase = Phase.Betting; ClearAllBets(); EnterBetting("Not enough chips for this ante."); yield break; }
        lastBet = bet;
        message = "Ante placed...";
        RefreshUI();

        if (forced.Count == 0)
        {
            message = "Shuffling the cards...";
            RefreshUI();
            Shuffle();   // one deck, shuffled for every hand
            yield return new WaitForSeconds(0.8f);
        }

        message = "Dealing...";
        RefreshUI();
        dealerHidden = true;
        yield return DealCard(playerCards, playerSpot, true);
        yield return DealCard(dealerCards, dealerSpot, false);
        yield return DealCard(playerCards, playerSpot, true);
        yield return DealCard(dealerCards, dealerSpot, false);
        yield return new WaitForSeconds(0.3f);
        message = "The flop: 3 shared cards.";
        RefreshUI();
        for (int i = 0; i < 3; i++) yield return DealCard(boardCards, boardSpot, true);
        yield return dealer.Rest(true, 0.3f);

        phase = Phase.Decision;
        message = "You have <b>" + PlayerHand().Name + "</b>.\nCALL (pay " + (2 * bet) + ") or FOLD?";
        RefreshUI();
        Raise("dealt");
    }

    // CALL: 2x the ante goes on the CALL box, then the turn and the river, then the showdown.
    private IEnumerator CallRoutine()
    {
        phase = Phase.Busy;
        int amount = 2 * bet;
        if (!CasinoBank.TryBet(amount))
        {
            phase = Phase.Decision;
            message = "Not enough chips to CALL " + amount + ". You can only FOLD.";
            RefreshUI();
            yield break;
        }
        call = amount;
        message = "You call " + call + ". The last 2 shared cards...";
        callStack = MakeStack(call, playerChips.position);
        Click();
        StartCoroutine(Slide(callStack.transform, callCircle.position, 0.35f, 0.04f));
        RefreshUI();
        yield return new WaitForSeconds(0.4f);

        yield return DealCard(boardCards, boardSpot, true);   // turn
        yield return new WaitForSeconds(0.2f);
        yield return DealCard(boardCards, boardSpot, true);   // river
        yield return dealer.Rest(true, 0.3f);

        message = "Showdown! The dealer turns his cards over.";
        RefreshUI();
        yield return RevealDealer();
        yield return Resolve();
    }

    // FOLD: the ante is lost. The dealer still shows his cards (to learn), then collects.
    private IEnumerator FoldRoutine()
    {
        phase = Phase.Busy;
        message = "You fold. You lose your ante of " + bet + ".";
        RefreshUI();
        yield return RevealDealer();
        yield return new WaitForSeconds(0.6f);
        if (anteStack != null) yield return CarryWithHand(anteStack.transform, chipTray.position, 0.6f, true);
        anteStack = null;
        Click();
        yield return new WaitForSeconds(1.2f);
        yield return EndHand(message);
    }

    private IEnumerator Resolve()
    {
        phase = Phase.Busy;
        var p = PlayerHand();
        var d = DealerHand();
        int payout;   // what the player gets back (bets included)

        if (!d.DealerQualifies)
        {
            payout = bet * 2 + call;
            message = "The dealer has only " + d.Name + ": he doesn't qualify (pair of 4s needed).\nAnte pays <b>+" + bet + "</b>, your call comes back.";
        }
        else if (p.score > d.score)
        {
            payout = (bet + call) * 2;
            message = "<b>You win</b> with " + p.Name + "!\nThe dealer had " + d.Name + ". <b>+" + (bet + call) + "</b>";
        }
        else if (p.score < d.score)
        {
            payout = 0;
            message = "The dealer wins with " + d.Name + ".\nYou had " + p.Name + ". You lose " + (bet + call) + ".";
        }
        else
        {
            payout = bet + call;
            message = "Tie: " + p.Name + " each. Your bets come back.";
        }
        RefreshUI();

        if (anteStack == null) anteStack = MakeStack(bet, anteCircle.position);
        var stacks = new List<GameObject> { anteStack };
        if (callStack != null) stacks.Add(callStack);
        int winnings = payout - bet - call;

        if (winnings > 0)
        {
            if (winClip != null && sfx != null) sfx.PlayOneShot(winClip, 0.7f);
            var win = MakeStack(winnings, chipTray.position);   // the dealer puts the winnings next to the bets
            Click();
            yield return CarryWithHand(win.transform, anteCircle.position - transform.right * 0.06f, 0.55f);
            yield return new WaitForSeconds(0.6f);
            stacks.Add(win);
        }
        if (payout > 0)
        {
            yield return new WaitForSeconds(0.4f);
            foreach (var s in stacks) StartCoroutine(Slide(s.transform, playerChips.position, 0.5f, 0.04f, true));
            yield return new WaitForSeconds(0.55f);
            Click();
        }
        else
        {
            yield return new WaitForSeconds(0.8f);
            foreach (var s in stacks) yield return CarryWithHand(s.transform, chipTray.position, 0.5f, true);   // the dealer collects
            Click();
        }
        anteStack = null;
        callStack = null;
        if (payout > 0) CasinoBank.Win(payout);
        RefreshUI();

        yield return new WaitForSeconds(2f);
        yield return EndHand(message);
        Raise("resolved");
    }

    // Cards collected, chips back in front of the player, same ante proposed again.
    private IEnumerator EndHand(string result)
    {
        yield return CollectCards();
        if (CasinoBank.Credits < 15) { CasinoBank.Win(500); result += "\nThe house offers you 500 credits."; }
        phase = Phase.Betting;
        bet = 0;
        call = 0;
        SyncHome();   // the winnings become real chips in front of the player
        bool again = lastBet > 0 && Rebet(lastBet);
        EnterBetting(result + (again ? "\nSame ante? Press DEAL." : "\nPut chips on ANTE, then DEAL."));
    }

    private PokerHand PlayerHand() => PokerHand.Best(playerCards.Concat(boardCards).Select(c => c.Id).ToList());
    private PokerHand DealerHand() => PokerHand.Best(dealerCards.Concat(boardCards).Select(c => c.Id).ToList());

    // ================================================================ dealer gestures

    // Position of card number "index" of a row of cards (side by side, from left to right as seen by the player).
    private static Vector3 CardSlot(Transform spot, int index) =>
        spot.position + spot.right * (CardGap * index) + spot.up * (0.0006f * index);

    // One card: the left hand draws it from the shoe, the right hand takes it and puts it down (or slides it) in its place.
    private IEnumerator DealCard(List<PlayingCard> row, Transform spot, bool faceUp)
    {
        Vector3 target = CardSlot(spot, row.Count);

        var card = PlayingCard.Create(Draw(), cardMaterial, transform);
        Quaternion down = shoeExit.rotation * Quaternion.Euler(0f, 0f, 180f);
        card.transform.SetPositionAndRotation(shoeExit.position, down);
        row.Add(card);

        // 1. both hands get into place
        dealer.LookAt(shoeExit.position);
        var r = StartCoroutine(dealer.MoveHand(true, handoff.position + Vector3.up * 0.03f, 0.25f));
        yield return dealer.MoveHand(false, shoeExit.position + Vector3.up * 0.03f, 0.2f);
        yield return r;

        // 2. the left hand slides the card out of the shoe to the right hand
        PlaySound(cardClip, card.transform.position, 0.5f);
        yield return MoveCard(card.transform, handoff.position, down, 0.22f, 0.01f, false);
        StartCoroutine(dealer.Rest(false, 0.3f));

        // 3. the right hand carries the card as far as its arm allows, turning it over if needed
        dealer.LookAt(target);
        Vector3 carry = dealer.Reachable(target + Vector3.up * 0.01f, true);
        Quaternion final = spot.rotation * (faceUp ? Quaternion.identity : Quaternion.Euler(0f, 0f, 180f));
        Vector3 startPos = card.transform.position;
        yield return Tween(0.36f, e =>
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
        UpdateHands();
        dealer.LookAt(null);
    }

    // The dealer turns his 2 cards over.
    private IEnumerator RevealDealer()
    {
        if (!dealerHidden) yield break;
        foreach (var card in dealerCards)
        {
            dealer.LookAt(card.transform.position);
            yield return dealer.MoveHand(true, card.transform.position + Vector3.up * 0.03f, 0.25f);
            Vector3 basePos = card.transform.position;
            Quaternion baseRot = dealerSpot.rotation;
            PlaySound(cardClip, basePos, 0.6f);
            yield return Tween(0.35f, e =>
            {
                Vector3 p = basePos + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 0.05f);
                card.transform.SetPositionAndRotation(p, baseRot * Quaternion.Euler(0f, 0f, 180f * (1f - e)));
                dealer.SetRight(p + Vector3.up * 0.03f);
            });
            card.transform.SetPositionAndRotation(basePos, baseRot);
        }
        dealerHidden = false;
        UpdateHands();
        dealer.LookAt(null);
        StartCoroutine(dealer.Rest(true, 0.3f));
        yield return new WaitForSeconds(0.3f);
    }

    // The dealer collects the player's cards, the shared cards then his own, and puts them in the discard tray.
    private IEnumerator CollectCards()
    {
        foreach (var hand in new[] { playerCards, boardCards, dealerCards })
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
        dealerHidden = false;
        UpdateHands();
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

    // ================================================================ chips (stacks moved by the dealer)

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
                AddStackChip(root.transform, n++, chipMaterials != null && chipMaterials.Length > 3 ? chipMaterials[3 - v] : null);   // 100 black, 25 green, 10 blue, 5 red
            }
        }
        while (amount > 0 && n < 30) { amount--; AddStackChip(root.transform, n++, ChipMaterial(0)); }   // 1s (white)
        return root;
    }

    private static void AddStackChip(Transform root, int n, Material mat)
    {
        var chip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(chip.GetComponent<Collider>());
        chip.name = "Chip";
        chip.transform.SetParent(root, false);
        chip.transform.localScale = new Vector3(0.039f, 0.0017f, 0.039f);
        // slight irregularity: a real stack is never perfectly straight
        chip.transform.localPosition = new Vector3(UnityEngine.Random.Range(-0.0012f, 0.0012f), 0.0017f + n * 0.0035f, UnityEngine.Random.Range(-0.0012f, 0.0012f));
        chip.transform.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        if (mat != null) chip.GetComponent<MeshRenderer>().sharedMaterial = mat;
    }

    // ================================================================ cards and hands

    private void Shuffle()
    {
        deck.Clear();
        for (int i = 0; i < 52; i++) deck.Add(i);
        for (int i = deck.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); (deck[i], deck[j]) = (deck[j], deck[i]); }
    }

    private int Draw()
    {
        if (forced.Count > 0)
        {
            int f = forced.Dequeue();
            deck.Remove(f);
            return f;
        }
        if (deck.Count == 0) Shuffle();
        int c = deck[deck.Count - 1];
        deck.RemoveAt(deck.Count - 1);
        return c;
    }

    private string PlayerText() => playerCards.Count == 0 ? "" : PlayerHand().ShortName;

    private string DealerText()
    {
        if (dealerCards.Count == 0) return "";
        return dealerHidden ? "?" : DealerHand().ShortName;
    }

    private void UpdateHands()
    {
        SetBadge(playerHandText, PlayerText());
        SetBadge(dealerHandText, DealerText());
        RefreshScreen();
    }

    // the hand's text sits on a small "..._Badge" panel (dark background)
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
        homeDirty = true;   // make sure the player's chips are on the table
        RefreshUI();
    }

    private List<string> VisibleActions()
    {
        var list = new List<string>();
        if (InTutorial)
        {
            if (!waiting)
            {
                if (CurrentStep.action != "PLACE") list.Add(CurrentStep.action);   // PLACE: done with a chip, no button
                list.Add("SKIP");
            }
            return list;
        }
        switch (phase)
        {
            case Phase.Idle: list.Add("PLAY"); break;
            case Phase.Betting:
                if (bet > 0) { list.Add("DEAL"); list.Add("CLEAR"); }
                else if (lastBet > 0 && lastBet * 3 <= CasinoBank.Credits) list.Add("REBET");
                list.Add("RULES");
                list.Add("LEAVE");
                break;
            case Phase.Decision: list.Add("CALL"); list.Add("FOLD"); break;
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
            foreach (var t in slotLabels[i]) t.text = actions[i];
            var lp = slots[i].transform.localPosition;
            slots[i].transform.localPosition = new Vector3((i - (n - 1) / 2f) * slotSpacing, lp.y, lp.z);
        }

        // yellow tutorial frame
        frameOn = false;
        if (InTutorial && !waiting)
        {
            var targets = new List<Renderer>();
            if (CurrentStep.highlight == "cards")
                foreach (var c in playerCards.Concat(boardCards)) targets.Add(c.GetComponent<Renderer>());
            if (CurrentStep.highlight == "chips")
                for (int t = 0; t < CasinoBank.ChipTypes; t++)
                    foreach (var c in piles[HomeKey(t)]) if (c.go != null) targets.AddRange(c.go.GetComponentsInChildren<MeshRenderer>());
            if (CurrentStep.highlight == "circle" && anteRing != null) targets.Add(anteRing);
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
            if (!waiting) text += "\n<size=70%><color=#FFD54A>>> " + (CurrentStep.action == "PLACE" ? "Put a chip on the highlighted ANTE circle" : "Press the highlighted button") + "</color>   (SKIP to skip the tutorial)</size>";
            if (playerCards.Count > 0) text += "\n<size=70%>YOU " + PlayerText() + "     DEALER " + DealerText() + "</size>";
        }
        else if (phase == Phase.Idle)
            text = "<b>CASINO HOLD'EM POKER</b>\nPress <b>PLAY</b> to sit at the table.\n<size=70%>Credits " + CasinoBank.Credits + "</size>";
        else
        {
            text = "<b>" + message + "</b>";
            if (playerCards.Count > 0) text += "\nYOU <color=#FFD54A>" + PlayerText() + "</color>     DEALER <color=#FFD54A>" + DealerText() + "</color>";
            text += "\n<size=75%>Ante <color=#FFD54A>" + bet + "</color>   Call <color=#FFD54A>" + call + "</color>   Chips in front of you <color=#FFD54A>"
                    + (phase == Phase.Betting ? FreeChipsValue() : CasinoBank.Credits) + "</color></size>";
        }
        if (screen != null) screen.text = text;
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

    private void Click() { if (anteCircle != null) PlaySound(chipClip, anteCircle.position, 0.8f); }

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
