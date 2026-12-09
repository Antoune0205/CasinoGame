using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Oculus.Interaction;
using TMPro;
using UnityEngine;

// Blackjack table with a dealer, set up in the casino (menu Casino/7).
//  - PLAY: the player sits down (CasinoPlayer.Sit). LEAVE: they stand up in front of the table.
//  - A row of poke buttons whose role changes with the moment (PLAY / BET / +25 / HIT ...).
//  - Physical chips, like the roulette: the player's chips (CasinoBank) are stacked in front of them, on the right.
//    To bet, the player picks up a chip (VR hand/controller, or mouse in desktop mode) and drops it on the gold
//    circle: if it is close enough, it slides onto it. Grabbing a chip in the middle of a stack also takes every
//    chip above it. A chip dropped anywhere else goes back to the player's stacks.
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
    public TextMeshPro screenMirror;
    public TextMeshPro playerTotal, dealerTotal;
    [Tooltip("Glowing yellow material of the tutorial frame.")]
    public Material highlightMaterial;

    [Header("Sounds")]
    public AudioSource sfx;
    public AudioClip winClip;

    // ================================================================ state

    private enum Phase { Idle, Betting, Busy, PlayerTurn }
    private Phase phase = Phase.Idle;

    private readonly List<int> shoe = new List<int>();
    private readonly Queue<int> forced = new Queue<int>();   // forced cards (tutorial hand)
    private readonly List<PlayingCard> playerCards = new List<PlayingCard>();
    private readonly List<PlayingCard> dealerCards = new List<PlayingCard>();
    private PlayingCard holeCard;
    private GameObject betStack;
    private int bet, lastBet;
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
    private const float BetRadius = 0.12f;           // a chip dropped this close to the circle's centre goes onto it
    private const float MaxDropHeight = 0.35f;       // ...if it is dropped at most this high above the felt
    private const string BetKey = "BET";

    private class TableChip
    {
        public GameObject go;
        public Rigidbody rb;
        public Grabbable grab;
        public Collider[] cols;
        public int type;                 // CasinoBank chip type (0 = 1, 1 = 5, 2 = 10, 3 = 25, 4 = 100)
        public string pile;              // "H<type>" = player's stack, BetKey = the bet circle; null = in hand
        public bool held;
        public readonly List<TableChip> riders = new List<TableChip>();   // chips carried on top of this one
        public Coroutine move;
        public int Value => CasinoBank.ChipValues[type];
    }

    private readonly List<TableChip> chips = new List<TableChip>();
    private readonly Dictionary<string, List<TableChip>> piles = new Dictionary<string, List<TableChip>>();
    private TextMeshPro betLabel;
    private Transform chipRoot;
    private Renderer betRing;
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

    private void StartTutorial()
    {
        if (CasinoBank.Credits < 5) CasinoBank.Win(500);
        ClearAllBets();
        steps = new List<Step>
        {
            new Step("<b>Welcome to Blackjack!</b>\nBeat the dealer: get closer to <b>21</b> than him,\nwithout going over.", "NEXT"),
            new Step("<b>Card values</b>\n2 to 10 = their number.  J, Q, K = 10.\nAce = 1 or 11, whichever helps you.", "NEXT"),
            new Step("These are <b>your chips</b>, on your right.\nWhite <b>1</b>, red <b>5</b>, blue <b>10</b>, green <b>25</b>, black <b>100</b>.", "NEXT", null, "chips"),
            new Step("<b>Pick up a chip</b> and put it on the <b>gold circle</b>: that's your bet.\nDrop it close to the circle: it slides on by itself.\nGrab a chip in the middle of a stack to take the chips above it too.", "PLACE", null, "circle"),
            new Step("Your chip is on the circle. You can add more chips.\nNow press <b>DEAL</b>.\nThe dealer gives you 2 cards, face up.", "DEAL", "dealt"),
            new Step("You have <b>12</b> (7 + 5).\nThe dealer shows a 10. His second card stays hidden\nuntil you finish.", "NEXT", null, "cards"),
            new Step("12 is low: you can safely take another card.\nPress <b>HIT</b>.", "HIT", "hit"),
            new Step("<b>20!</b> A very strong hand.\nKeep it: press <b>STAND</b>. Then the dealer plays.", "STAND", "resolved"),
            new Step("The dealer <b>must draw until 17</b>. He made 17, you had 20:\n<b>you win 1:1</b>. A Blackjack (Ace + 10 card) pays 3:2.\nOver 21 = you lose immediately.", "NEXT"),
            new Step("<b>Tutorial complete!</b>\nPut chips on the circle to bet, DEAL to play, CLEAR to take them back,\nRULES to see this again, LEAVE to stand up. Good luck!", "NEXT"),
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
            message = "Your turn! Put chips on the circle, then DEAL.";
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
        else
        {
            phase = Phase.Betting;
            homeDirty = true;
            message = bet > 0 ? "Tutorial skipped. Bet " + bet + ". Press DEAL to play." : "Tutorial skipped. Put chips on the circle, then DEAL.";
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
            var ring = transform.parent.Find("Bet_Circle") ?? transform.parent.Find("Cercle_Mise");   // (name before the translation)
            if (ring != null) betRing = ring.GetComponent<Renderer>();
        }
        for (int t = 0; t < CasinoBank.ChipTypes; t++) piles[HomeKey(t)] = new List<TableChip>();
        piles[BetKey] = new List<TableChip>();
        CasinoBank.Changed += OnBankChanged;

        UpdateTotals();
        RefreshUI();
    }

    private void OnDestroy() { CasinoBank.Changed -= OnBankChanged; }

    private void OnBankChanged() { homeDirty = true; }

    private void Update()
    {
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

        // the totals always turn towards the player
        Camera cam = PlayerCamera();
        if (cam == null) return;
        foreach (var t in new[] { playerTotal, dealerTotal })
        {
            if (t == null) continue;
            Transform badge = BadgeOf(t);
            Vector3 d = badge.position - cam.transform.position;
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
        if (a == "DEAL" && BetOnCircle() <= 0) { message = "Put at least one chip on the circle first."; RefreshUI(); return; }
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
                EnterBetting("Welcome back! Put chips on the circle, then DEAL.");
                break;
            case "LEAVE":
                ClearAllBets();
                DespawnChips();
                if (standSpot != null) CasinoPlayer.Stand(standSpot);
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
                EnterBetting(Rebet(lastBet) ? "Same bet as last time: " + lastBet + ". Press DEAL to play."
                                            : "Not enough chips to repeat your last bet.");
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

    // ================================================================ bet (physical chips)

    private int BetOnCircle() => piles.TryGetValue(BetKey, out var p) ? p.Sum(c => c.Value) : 0;

    private int FreeChipsValue() => Enumerable.Range(0, CasinoBank.ChipTypes).Sum(t => piles[HomeKey(t)].Count * CasinoBank.ChipValues[t]);

    // Where chip number "index" of a stack sits: player's stacks on the right (one per colour, a new stack behind
    // every HomePerColumn chips), or the bet circle.
    private Vector3 PileSlot(string key, int index)
    {
        if (IsHome(key))
        {
            int t = key[1] - '0', col = index / HomePerColumn, row = index % HomePerColumn;
            Vector3 basePos = playerChips != null ? playerChips.position : transform.position;
            return basePos + transform.right * ((t - 2) * 0.055f) + transform.forward * (col * 0.05f)
                   + transform.up * (ChipThick * (row + 0.5f));
        }
        return betCircle.position + transform.up * (0.0005f + ChipThick * (index + 0.5f));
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
            if (h && !c.held) PickUp(c);
            else if (!h && c.held) Release(c);
        }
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
            message = "Holding <b>" + v + "</b>. Drop it on the circle to bet, anywhere else to put it back.";
            RefreshUI();
        }
    }

    // A chip is released: onto the circle if it is close enough (and betting is open), otherwise back home.
    private void Release(TableChip c)
    {
        c.held = false;
        var group = new List<TableChip> { c };
        group.AddRange(c.riders);
        c.riders.Clear();
        foreach (var r in group) SetCollidable(r, true);

        bool near = NearBet(c.go.transform.position);
        if (near && phase == Phase.Betting)
        {
            foreach (var g in group) { g.pile = BetKey; piles[BetKey].Add(g); }
            LayoutPile(BetKey);
            RecountBet();
            Click();
            message = "Bet <b>" + bet + "</b>. Add more chips, or press DEAL to play.";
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

    // Is a point above (or very close to) the bet circle?
    private bool NearBet(Vector3 p)
    {
        if (betCircle == null) return false;
        Vector3 d = p - betCircle.position;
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

    // Amount written above the bet circle when it has chips.
    private void UpdateBetLabel()
    {
        var pile = piles[BetKey];
        if (pile.Count == 0)
        {
            if (betLabel != null) Destroy(betLabel.gameObject);
            betLabel = null;
            return;
        }
        if (betLabel == null)
        {
            var go = new GameObject("Bet_Amount", typeof(RectTransform));
            go.transform.SetParent(chipRoot, false);
            betLabel = go.AddComponent<TextMeshPro>();
            betLabel.fontSize = 0.32f;
            betLabel.fontStyle = FontStyles.Bold;
            betLabel.alignment = TextAlignmentOptions.Center;
            betLabel.color = new Color(1f, 0.85f, 0.3f);
            betLabel.textWrappingMode = TextWrappingModes.NoWrap;
            betLabel.rectTransform.sizeDelta = new Vector2(0.08f, 0.03f);
        }
        betLabel.text = pile.Sum(c => c.Value).ToString();
        betLabel.transform.position = PileSlot(BetKey, pile.Count) + Vector3.up * 0.018f;
        betLabel.transform.rotation = transform.rotation * Quaternion.Euler(50f, 0f, 0f);
    }

    private void RecountBet()
    {
        if (phase == Phase.Busy || phase == Phase.PlayerTurn) return;   // during a hand, "bet" is the committed bet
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

    // REBET: the same amount on the circle, with the chips the player has (largest first).
    private bool Rebet(int amount)
    {
        if (amount <= 0) return false;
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
    // They are grouped under one object (betStack) so the dealer can carry them.
    private bool CommitBet()
    {
        var pile = piles[BetKey];
        if (pile.Count == 0) return false;
        var counts = new int[CasinoBank.ChipTypes];
        foreach (var c in pile) counts[c.type]++;
        if (!CasinoBank.TakeChips(counts)) return false;

        var root = new GameObject("Bet_Chips").transform;
        root.SetParent(transform, false);
        root.position = betCircle.position;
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
        betStack = root.gameObject;
        return true;
    }

    // ================================================================ a hand

    private IEnumerator Round()
    {
        phase = Phase.Busy;
        bet = BetOnCircle();
        if (bet <= 0 || !CommitBet()) { bet = 0; phase = Phase.Betting; ClearAllBets(); EnterBetting("Not enough chips for this bet."); yield break; }
        lastBet = bet;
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
        phase = Phase.Betting;
        bet = 0;
        SyncHome();   // the winnings become real chips in front of the player
        bool again = lastBet > 0 && Rebet(lastBet);   // the same bet goes back on the circle for the next hand
        EnterBetting(result + (again ? " Same bet? Press DEAL, or move chips to change it." : " Put chips on the circle, then DEAL."));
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
        t.transform.parent != null && (t.transform.parent.name.EndsWith("Badge") || t.transform.parent.name.StartsWith("Badge"))   // "Player_Badge" (before the translation: "Badge_Joueur")
            ? t.transform.parent : t.transform;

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

    private static string Label(string action)
    {
        switch (action)
        {
            default: return action;
        }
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
                else if (lastBet > 0 && lastBet <= CasinoBank.Credits) list.Add("REBET");
                list.Add("RULES");
                list.Add("LEAVE");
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
            if (CurrentStep.highlight == "chips")
                for (int t = 0; t < CasinoBank.ChipTypes; t++)
                    foreach (var c in piles[HomeKey(t)]) if (c.go != null) targets.AddRange(c.go.GetComponentsInChildren<MeshRenderer>());
            if (CurrentStep.highlight == "circle" && betRing != null) targets.Add(betRing);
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
            if (!waiting) text += "\n<size=70%><color=#FFD54A>>> " + (CurrentStep.action == "PLACE" ? "Put a chip on the highlighted circle" : "Press the highlighted button") + "</color>   (SKIP to skip the tutorial)</size>";
            if (playerCards.Count > 0) text += "\n<size=70%>YOU " + PlayerText() + "     DEALER " + DealerText() + "</size>";
        }
        else if (phase == Phase.Idle)
            text = "<b>BLACKJACK</b>\nPress <b>PLAY</b> to sit at the table.\n<size=70%>Credits " + CasinoBank.Credits + "</size>";
        else
        {
            text = "<b>" + message + "</b>";
            if (playerCards.Count > 0) text += "\nYOU <color=#FFD54A>" + PlayerText() + "</color>     DEALER <color=#FFD54A>" + DealerText() + "</color>";
            text += "\n<size=75%>Bet <color=#FFD54A>" + bet + "</color>     Chips in front of you <color=#FFD54A>" + (phase == Phase.Betting ? FreeChipsValue() : CasinoBank.Credits) + "</color></size>";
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
