using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Oculus.Interaction;
using TMPro;
using UnityEngine;

// Roulette table with a dealer, set up in the casino (menu Casino/10). Same idea as the blackjack:
//  - PLAY: the player sits down (CasinoPlayer.Sit). LEAVE: they stand up in front of the table.
//  - Physical chips: the player's chips (CasinoBank) are stacked in front of them, on the right. To bet, the player
//    picks up a chip (VR hand/controller, or mouse in desktop mode) and drops it on the layout: if it is close enough
//    to a box, it slides onto it. Grabbing a chip in the middle of a stack also takes every chip above it.
//    A chip dropped anywhere else goes back to the player's stacks. VIEW toggles the view above the layout.
//  - SPIN: the view moves above the wheel to follow the ball, then comes back to the player's seat.
//  - The dealer spins the wheel and the ball, puts the "dolly" on the winning number, collects and pays.
//  - Guided tutorial on the first PLAY (SKIP to skip it): a yellow frame surrounds the button (or the box) to use.
// European roulette (a single 0): even-money bets 1:1, dozen 2:1, straight number 35:1.
public class RouletteTableGame : MonoBehaviour
{
    [Header("Dealer")]
    public BlackjackDealer dealer;

    [Header("Wheel (everything is in the space of 'center', at the height of the felt)")]
    public Transform center;
    public Transform rotor;
    public Transform ball;
    public Transform turret;
    public float trackRadius = 0.33f, trackHeight = 0.095f;
    public float pocketRadius = 0.198f, pocketHeight = 0.062f;

    [Header("Felt")]
    [Tooltip("Parent of the boxes 'Spot_RED', 'Spot_17'... (each box has a collider + ray that calls PickSpot).")]
    public Transform layout;
    public Transform dolly;
    public Transform playerChips;
    public Transform chipTray;
    [Tooltip("Materials of the 5, 10, 25 and 100 chips.")]
    public Material[] chipMaterials = new Material[4];
    [Tooltip("Grabbable chip (Assets/Casino/Prefabs/Chip.prefab): the player's chips are made from it.")]
    public GameObject chipPrefab;
    [Tooltip("Material of the 1 chip (white).")]
    public Material whiteChipMaterial;

    [Header("Player and views")]
    public Transform seatEyes;
    public Transform standSpot;
    [Tooltip("Top-down view of the layout during betting.")]
    public Transform viewLayout;
    [Tooltip("View above the wheel during the spin.")]
    public Transform viewWheel;
    public float viewMoveTime = 0.9f;

    [Header("Buttons (changing roles)")]
    public GameObject[] slots;
    public float slotSpacing = 0.145f;

    [Header("Display")]
    public TextMeshPro screen;
    [Tooltip("Text visible from the top-down views (copy of the screen).")]
    public TextMeshPro zoomText;
    [Tooltip("Big panel hanging above the table (optional).")]
    public TextMeshPro board;
    public TextMeshPro resultBadge;
    public Renderer resultBadgeBack;
    public Material redMaterial, blackMaterial, greenMaterial;
    public Material highlightMaterial;

    [Header("Sounds")]
    public AudioSource sfx;
    public AudioSource rollSource;
    public AudioClip winClip;

    // ================================================================ rules

    public static readonly int[] Order = RouletteWheel.Order;
    public static bool IsRed(int n) => RouletteWheel.IsRed(n);
    private const float PocketStep = 360f / 37f;

    // winnings (on top of the bet) for 1 bet on "id" if number n comes up, -1 if lost
    private static int Payout(string id, int n)
    {
        if (int.TryParse(id, out int k)) return k == n ? 35 : -1;
        if (n == 0) return -1;
        switch (id)
        {
            case "RED": return IsRed(n) ? 1 : -1;
            case "BLACK": return !IsRed(n) ? 1 : -1;
            case "EVEN": return n % 2 == 0 ? 1 : -1;
            case "ODD": return n % 2 == 1 ? 1 : -1;
            case "LOW": return n <= 18 ? 1 : -1;
            case "HIGH": return n >= 19 ? 1 : -1;
            case "D1": return n <= 12 ? 2 : -1;
            case "D2": return n >= 13 && n <= 24 ? 2 : -1;
            case "D3": return n >= 25 ? 2 : -1;
        }
        return -1;
    }

    private static string PayText(string id) => int.TryParse(id, out _) ? "35:1" : (id.StartsWith("D") ? "2:1" : "1:1");

    private static string SpotName(string id)
    {
        if (int.TryParse(id, out int k)) return "number " + k;
        switch (id)
        {
            case "LOW": return "1-18";
            case "HIGH": return "19-36";
            case "D1": return "1st 12";
            case "D2": return "2nd 12";
            case "D3": return "3rd 12";
            default: return id;
        }
    }

    private static string ColorName(int n) => n == 0 ? "GREEN" : (IsRed(n) ? "RED" : "BLACK");
    private static string ColorTag(int n) => n == 0 ? "#3CFF6E" : (IsRed(n) ? "#FF4D4D" : "#FFFFFF");

    // ================================================================ state

    private enum Phase { Idle, Betting, Busy }
    private Phase phase = Phase.Idle;

    private readonly Dictionary<string, Transform> spots = new Dictionary<string, Transform>();
    private readonly Dictionary<string, int> bets = new Dictionary<string, int>();
    private readonly Dictionary<string, GameObject> stacks = new Dictionary<string, GameObject>();
    private Dictionary<string, int> lastBets = new Dictionary<string, int>();
    private readonly List<int> history = new List<int>();
    private int forcedNumber = -1;
    private string message = "";

    private int TotalBet => bets.Values.Sum();

    // wheel and ball
    private float rotorAngle, rotorSpeed;
    private enum BallState { InPocket, Free }
    private BallState ballState = BallState.InPocket;
    private float ballRel;               // angle of the ball relative to the rotor when it is in a pocket
    private Vector3 dollyRest;

    // player's view
    private Transform viewPivot, currentView;
    private Coroutine viewMove;

    private string[] slotAction;
    private TMP_Text[][] slotLabels;
    private Frame tutoFrame, cursorFrame;
    private Transform arrow;

    private AudioClip chipClip, clickClip;
    private static readonly int[] ChipValues = { 100, 25, 10, 5 };

    // ================================================================ physical chips of the player

    private const float ChipDiameter = 0.04f, ChipThick = 0.005f;
    private const int HomePerColumn = 12;            // chips per stack in front of the player, then a new stack behind
    private const float ChipReach = 0.42f;           // horizontal distance from the seated eyes to the player's stacks
    private const float SnapDistance = 0.06f;       // a chip dropped this close to a box goes onto it
    private const float MaxDropHeight = 0.35f;       // ...if it is dropped at most this high above the layout

    private class TableChip
    {
        public GameObject go;
        public Rigidbody rb;
        public Grabbable grab;
        public Collider[] cols;
        public int type;                 // CasinoBank chip type (0 = 1, 1 = 5, 2 = 10, 3 = 25, 4 = 100)
        public string pile;              // "H<type>" = player's stack, otherwise a box id ("RED", "17"...); null = in hand
        public bool held;
        public string aimSpot;           // VR: box under the controller ray while the chip is held
        public readonly List<TableChip> riders = new List<TableChip>();   // chips carried on top of this one
        public Coroutine move;
        public int Value => CasinoBank.ChipValues[type];
    }

    private readonly List<TableChip> chips = new List<TableChip>();
    private readonly Dictionary<string, List<TableChip>> piles = new Dictionary<string, List<TableChip>>();
    private readonly Dictionary<string, TextMeshPro> pileLabels = new Dictionary<string, TextMeshPro>();
    private Transform chipRoot;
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

    private static bool tutorialDone;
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
        GoView(seatEyes, true);
        steps = new List<Step>
        {
            new Step("<b>Welcome to Roulette!</b>\nThe dealer spins the wheel and throws a ball.\nGuess where it stops: <b>37 pockets, 0 to 36</b>.", "NEXT"),
            new Step("This is the <b>betting layout</b>. Each number is <b>red</b> or <b>black</b>,\nthe <b>0</b> is green. Your chips go on these boxes.", "NEXT", null, "layout"),
            new Step("These are <b>your chips</b>, on your right.\nWhite <b>1</b>, red <b>5</b>, blue <b>10</b>, green <b>25</b>, black <b>100</b>.", "NEXT", null, "chips"),
            new Step("<b>Grab a chip</b> (TRIGGER), <b>aim at RED</b> with the ray\nand release the trigger: the chip goes on the box.\nGrab a chip in the middle of a stack to take the chips above it too.", "PLACE_RED"),
            new Step("Your chip is on RED: that's your bet.\nYou can add more chips, on RED or any other box.\nPress <b>A</b> to <b>SPIN</b> and watch where the ball lands!", "SPIN", "resolved"),
            new Step("The ball stopped on <b><color=#FF4D4D>32 RED</color></b>: <b>you win!</b>\nRED pays <b>1:1</b>: you get your bet back plus the same amount.\nThe gold marker (the <i>dolly</i>) shows the winning number.", "NEXT"),
            new Step("<b>Payouts</b>\nRED / BLACK, EVEN / ODD, 1-18 / 19-36 pay <b>1:1</b>.\nA dozen (1st, 2nd, 3rd 12) pays <b>2:1</b>.\nOne number pays <b>35:1</b>! On <b>0</b>, all other bets lose.", "NEXT"),
            new Step("<b>Tutorial complete!</b>\nBet: grab a chip, aim at a box, release the trigger.\nA = SPIN, Y = take your chips back, B = LEAVE.", "NEXT"),
        };
        stepIndex = 0;
        waiting = false;
        phase = Phase.Betting;
        homeDirty = true;
        RefreshUI();
    }

    private void SkipTutorial()
    {
        stepIndex = -1;
        waiting = false;
        tutorialDone = true;
        forcedNumber = -1;
        phase = Phase.Betting;
        homeDirty = true;
        message = TotalBet > 0
            ? "Tutorial skipped. Total bet " + TotalBet + ". Press SPIN when ready."
            : "Tutorial skipped. Put chips on the boxes to bet, then press SPIN.";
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
            message = "Your turn! Put your chips on the boxes, then SPIN.";
        }
        RefreshUI();
    }

    private void Raise(string ev)
    {
        if (InTutorial && waiting && CurrentStep.waitFor == ev) NextStep();
    }

    // ================================================================ cycle de vie

    private void Start()
    {
        chipClip = MakeChipSound();
        clickClip = MakeBallClick();
        if (layout != null)
            foreach (Transform t in layout)
                if (t.name.StartsWith("Spot_")) spots[t.name.Substring(5)] = t;
        if (dolly != null) dollyRest = dolly.position;

        viewPivot = new GameObject("Camera_View").transform;
        viewPivot.SetParent(transform, false);
        currentView = seatEyes;

        tutoFrame = BuildFrame("Tutorial_Frame");
        cursorFrame = BuildFrame("Cell_Frame");
        arrow = Bar(transform, "Tutorial_Arrow").transform;
        arrow.localScale = Vector3.one * 0.03f;
        arrow.gameObject.SetActive(false);

        slotAction = new string[slots.Length];
        slotLabels = new TMP_Text[slots.Length][];
        for (int i = 0; i < slots.Length; i++)
            slotLabels[i] = slots[i] != null ? slots[i].GetComponentsInChildren<TMP_Text>(true) : new TMP_Text[0];

        ballRel = UnityEngine.Random.Range(0, 37) * PocketStep;
        rotorSpeed = 12f;   // the wheel turns slowly when idle
        SetBadge("");
        if (zoomText != null) zoomText.gameObject.SetActive(false);

        chipRoot = new GameObject("Player_Chips").transform;
        chipRoot.SetParent(transform, false);
        // The player's stacks go on the table right in front of the seat, within easy reach
        // (the old marker was about 77 cm away, to the right).
        if (playerChips != null && seatEyes != null)
        {
            Vector3 p = seatEyes.position + transform.forward * ChipReach;
            p -= transform.up * Vector3.Dot(p - playerChips.position, transform.up);   // keep the table height
            playerChips.position = p;
        }
        for (int t = 0; t < CasinoBank.ChipTypes; t++) piles[HomeKey(t)] = new List<TableChip>();
        foreach (var id in spots.Keys) piles[id] = new List<TableChip>();
        CasinoBank.Changed += OnBankChanged;
        RefreshUI();
    }

    private void OnDestroy() { CasinoBank.Changed -= OnBankChanged; }

    private void OnBankChanged() { homeDirty = true; }

    private void Update()
    {
        // the rotor always turns and slowly slows down to a small idle speed
        rotorSpeed = Mathf.Lerp(12f, rotorSpeed, Mathf.Exp(-Time.deltaTime / 10f));
        rotorAngle = Mathf.Repeat(rotorAngle + rotorSpeed * Time.deltaTime, 360f);
        if (rotor != null) rotor.localRotation = Quaternion.Euler(0f, rotorAngle, 0f);
        if (ballState == BallState.InPocket && ball != null)
            ball.localPosition = BallPos(rotorAngle + ballRel, pocketRadius, pocketHeight);

        if (tutoFrame.on)
        {
            float s = 1f + 0.06f * Mathf.Sin(Time.time * 7f);
            tutoFrame.root.localScale = new Vector3(s, 1f, s);
            arrow.localPosition = tutoFrame.bounds.center + Vector3.up * (tutoFrame.bounds.extents.y + 0.07f + 0.02f * Mathf.Sin(Time.time * 5f));
            arrow.localRotation = Quaternion.Euler(0f, Time.time * 90f, 0f) * Quaternion.Euler(45f, 0f, 45f);
        }

        UpdateChips();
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

        // the winning number always turns towards the player
        if (resultBadge == null) return;
        Camera cam = PlayerCamera();
        if (cam == null) return;
        Transform badge = resultBadge.transform.parent != null ? resultBadge.transform.parent : resultBadge.transform;
        Vector3 d = badge.position - cam.transform.position;
        if (d.sqrMagnitude > 1e-4f) badge.rotation = Quaternion.LookRotation(d);
    }

    private static Camera PlayerCamera()
    {
        Camera best = null;
        foreach (var c in Camera.allCameras) if (best == null || c.depth > best.depth) best = c;
        return best;
    }

    private static Vector3 BallPos(float angle, float r, float h) => Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, h, r);

    // ================================================================ views (player's camera)

    // Moves the (seated) player's view to a pose: smoothly, or right away.
    private void GoView(Transform to, bool instant = false)
    {
        if (to == null || !CasinoPlayer.Seated) { currentView = to != null ? to : currentView; return; }
        if (viewMove != null) StopCoroutine(viewMove);
        viewMove = null;
        if (instant || currentView == null) { currentView = to; CasinoPlayer.Sit(to); RefreshZoom(); return; }
        viewMove = StartCoroutine(MoveView(to));
    }

    private IEnumerator MoveView(Transform to)
    {
        Vector3 p0 = currentView.position;
        Quaternion r0 = currentView.rotation;
        currentView = to;
        RefreshZoom();
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.05f, viewMoveTime))
        {
            float e = Mathf.SmoothStep(0f, 1f, t);
            viewPivot.SetPositionAndRotation(Vector3.Lerp(p0, to.position, e), Quaternion.Slerp(r0, to.rotation, e));
            CasinoPlayer.Sit(viewPivot);
            yield return null;
        }
        CasinoPlayer.Sit(to);
        viewMove = null;
    }

    private void RefreshZoom()
    {
        if (zoomText != null) zoomText.gameObject.SetActive(CasinoPlayer.Seated && currentView != seatEyes && currentView != null);
    }

    // ================================================================ buttons and boxes

    public void Slot0() => Press(0);
    public void Slot1() => Press(1);
    public void Slot2() => Press(2);
    public void Slot3() => Press(3);
    public void Slot4() => Press(4);
    public void Slot5() => Press(5);

    // ---------------------------------------------------------------- controller betting (TableMenu)
    // Bets without grabbing: takes a chip of the given type (or the closest available) from the player's stacks
    // and puts it on the box, exactly as if it had been dropped there.
    public bool IsBetting => phase == Phase.Betting;
    public IEnumerable<string> SpotIds => spots.Keys;
    public string SpotLabel(string id) => SpotName(id) + " (" + PayText(id) + ")";
    public int BetOn(string id) => Get(id);
    public int Total => TotalBet;
    public Transform SpotTransform(string id) => spots.TryGetValue(id, out var t) ? t : null;
    public static string ShortName(string id) => int.TryParse(id, out _) ? id : SpotName(id);

    public bool BetChip(string id, int type)
    {
        if (!spots.ContainsKey(id) || phase != Phase.Betting) return false;
        if (InTutorial && CurrentStep.action.StartsWith("PLACE_") && CurrentStep.action != "PLACE_" + id)
        {
            message = "Put it on <b>" + SpotName(CurrentStep.action.Substring(6)) + "</b> for now.";
            RefreshUI();
            return false;
        }
        int t = type;
        if (t < 0 || t >= CasinoBank.ChipTypes || piles[HomeKey(t)].Count == 0)
        {
            t = -1;
            for (int k = 0; k < CasinoBank.ChipTypes; k++) if (piles[HomeKey(k)].Count > 0) { t = k; break; }
        }
        if (t < 0) { message = "No chips left in front of you."; RefreshUI(); return false; }
        var home = piles[HomeKey(t)];
        var c = home[home.Count - 1];
        home.RemoveAt(home.Count - 1);
        c.pile = id;
        piles[id].Add(c);
        LayoutPile(HomeKey(t));
        LayoutPile(id);
        RecountBets();
        Click();
        message = "<b>" + Get(id) + "</b> on " + SpotName(id) + " (pays " + PayText(id) + ").  Total bet <b>" + TotalBet + "</b>. Press SPIN when ready.";
        if (InTutorial && CurrentStep.action == "PLACE_" + id) NextStep();
        else RefreshUI();
        return true;
    }

    // Called by the ray (VR) or a mouse click (desktop mode) on a box: bets are made with chips now, so just a hint.
    public void PickSpot(string id)
    {
        if (!spots.ContainsKey(id) || InTutorial || phase != Phase.Betting) return;
        message = "<b>" + SpotName(id) + "</b> pays " + PayText(id) + ". Pick up a chip and put it on the box.";
        RefreshUI();
    }

    private void Press(int i)
    {
        if (slotAction == null || i >= slotAction.Length || string.IsNullOrEmpty(slotAction[i])) return;
        string a = slotAction[i];
        if (a == "SKIP") { if (InTutorial && !waiting) SkipTutorial(); return; }
        if (a == "SPIN" && TotalBet <= 0) { message = "Put at least one chip on a box first."; RefreshUI(); return; }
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
                currentView = seatEyes;
                if (CasinoBank.Credits < 5) CasinoBank.Win(500);
                if (!tutorialDone) { StartTutorial(); return; }
                EnterBetting("Welcome back! Put your chips on the boxes, then SPIN.");
                break;
            case "LEAVE":
                ClearAllBets();
                DespawnChips();
                if (viewMove != null) StopCoroutine(viewMove);
                currentView = seatEyes;
                if (standSpot != null) CasinoPlayer.Stand(standSpot);
                RefreshZoom();
                phase = Phase.Idle;
                message = "";
                RefreshUI();
                break;
            case "RULES": StartTutorial(); break;

            case "VIEW":
                bool top = currentView == viewLayout && viewLayout != null;
                GoView(top ? seatEyes : viewLayout);
                RefreshUI();
                break;
            case "REBET":
                EnterBetting(Rebet() ? "Same bets as last time. Move chips to change them, or SPIN."
                                     : "Not enough chips to repeat all your last bets.");
                break;
            case "CLEARALL":
                ClearAllBets();
                EnterBetting("Your chips are back in front of you.");
                break;
            case "SPIN":
                if (InTutorial) forcedNumber = 32;
                StartCoroutine(SpinRound());
                break;
            case "NEXT": break;
        }
    }

    // ================================================================ bets (physical chips)

    private int Get(string id) => id != null && bets.TryGetValue(id, out int v) ? v : 0;

    private Vector3 SpotPos(string id) => spots[id].position + spots[id].up * 0.0012f;

    private int FreeChipsValue() => Enumerable.Range(0, CasinoBank.ChipTypes).Sum(t => piles[HomeKey(t)].Count * CasinoBank.ChipValues[t]);

    // Where chip number "index" of a stack sits: player's stacks on the right (one per colour, a new stack behind
    // every HomePerColumn chips), or a box of the layout.
    private Vector3 PileSlot(string key, int index)
    {
        if (IsHome(key))
        {
            int t = key[1] - '0', col = index / HomePerColumn, row = index % HomePerColumn;
            Vector3 basePos = playerChips != null ? playerChips.position : transform.position;
            return basePos + transform.right * ((t - 2) * 0.055f) + transform.forward * (col * 0.05f)
                   + transform.up * (ChipThick * (row + 0.5f));
        }
        return SpotPos(key) + spots[key].up * (ChipThick * (index + 0.5f));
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
        RecountBets();
    }

    // The player's stacks always show their chips (CasinoBank) minus the chips on the layout.
    private void SyncHome()
    {
        homeDirty = false;
        if (phase == Phase.Idle || !CasinoPlayer.Seated) return;
        for (int t = 0; t < CasinoBank.ChipTypes; t++)
        {
            var home = piles[HomeKey(t)];
            int onLayout = chips.Count(x => x.type == t && x.pile != null && !IsHome(x.pile));
            int want = Mathf.Max(0, CasinoBank.ChipCount(t) - onLayout);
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
        if (SimpleGrab.IsHeld(c.rb)) return true;                             // controller grab (grip / trigger)
#if UNITY_EDITOR
        if (DesktopTestController.Held != null && DesktopTestController.Held == c.rb) return true;   // mouse (desktop mode)
#endif
        return false;
    }

    private void UpdateChips()
    {
        if (homeDirty && !chips.Any(x => x.held)) SyncHome();
        string aim = null;
        foreach (var c in chips.ToList())
        {
            if (c.go == null) { chips.Remove(c); continue; }
            bool h = IsHeld(c);
            if (h && !c.held) PickUp(c);
            else if (!h && c.held) Release(c);
            if (h) { c.aimSpot = AimSpot(c); if (c.aimSpot != null) aim = c.aimSpot; }
        }
        ShowAim(aim);
    }

    // VR: the boxes are too far to reach when seated, so a held chip also goes where the controller ray points.
    private string AimSpot(TableChip c)
    {
        if (phase != Phase.Betting || spots.Count == 0 || !SimpleGrab.TryGetAim(c.rb, out Ray ray)) return null;
        Transform any = spots.Values.First();
        var plane = new Plane(any.up, any.position);
        if (!plane.Raycast(ray, out float dist) || dist > 4f) return null;
        return NearestSpot(ray.GetPoint(dist) + any.up * 0.01f);
    }

    // yellow frame around the box you are aiming at
    private string aimShown;
    private void ShowAim(string id)
    {
        if (id == aimShown) return;
        aimShown = id;
        var r = id != null && spots.TryGetValue(id, out var t) ? t.GetComponentInChildren<Renderer>() : null;
        cursorFrame.on = r != null && ShowFrame(cursorFrame, new List<Renderer> { r }, 0.004f);
        cursorFrame.root.gameObject.SetActive(cursorFrame.on);
        if (id != null && !InTutorial)
        {
            message = "Release the trigger to bet on <b>" + SpotName(id) + "</b> (pays " + PayText(id) + ").";
            RefreshUI();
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
        RecountBets();
        Click();
        if (!InTutorial && phase == Phase.Betting)
        {
            int v = c.Value + c.riders.Sum(x => x.Value);
            message = "Holding <b>" + v + "</b>. Aim at a box with the ray (or put it on the box) and release the trigger.\nRelease anywhere else to put it back.";
            RefreshUI();
        }
    }

    // A chip is released: onto the nearest box if it is close enough (and betting is open), otherwise back home.
    private void Release(TableChip c)
    {
        c.held = false;
        var group = new List<TableChip> { c };
        group.AddRange(c.riders);
        c.riders.Clear();
        foreach (var r in group) SetCollidable(r, true);

        string id = NearestSpot(c.go.transform.position) ?? c.aimSpot;   // dropped on the box, or aimed at it with the ray
        c.aimSpot = null;
        // Any number of bets, on any boxes. Only the tutorial step "put a chip on X" insists on X.
        bool tutorialOk = !InTutorial || !CurrentStep.action.StartsWith("PLACE_") || CurrentStep.action == "PLACE_" + id;
        bool allowed = id != null && phase == Phase.Betting && tutorialOk;
        if (allowed)
        {
            foreach (var g in group) { g.pile = id; piles[id].Add(g); }
            LayoutPile(id);
            RecountBets();
            Click();
            message = "<b>" + Get(id) + "</b> on " + SpotName(id) + " (pays " + PayText(id) + ").  Total bet <b>" + TotalBet + "</b>. Press SPIN when ready.";
            if (InTutorial && CurrentStep.action == "PLACE_" + id) NextStep();
            else RefreshUI();
            return;
        }

        var touched = new HashSet<string>();
        foreach (var g in group) { g.pile = HomeKey(g.type); piles[g.pile].Add(g); touched.Add(g.pile); }
        foreach (var k in touched) LayoutPile(k);
        RecountBets();
        if (id != null && InTutorial && CurrentStep.action.StartsWith("PLACE_"))
            message = "Put it on <b>" + SpotName(CurrentStep.action.Substring(6)) + "</b> for now.";
        else if (id != null && phase != Phase.Betting)
            message = "No more bets for this spin.";
        RefreshUI();
    }

    // Box under (or very close to) a point above the layout, or null.
    private string NearestSpot(Vector3 p)
    {
        string best = null;
        float bestScore = float.MaxValue;
        foreach (var kv in spots)
        {
            Transform s = kv.Value;
            float height = Vector3.Dot(p - s.position, s.up);
            if (height < -0.05f || height > MaxDropHeight) continue;
            Vector3 l = s.InverseTransformPoint(p);
            Vector3 size = s.lossyScale;
            float dx = Mathf.Max(0f, Mathf.Abs(l.x * size.x) - size.x / 2f);
            float dz = Mathf.Max(0f, Mathf.Abs(l.z * size.z) - size.z / 2f);
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            if (d > SnapDistance) continue;
            float score = d + 0.01f * new Vector2(l.x * size.x, l.z * size.z).magnitude;   // inside a box: the closest centre wins
            if (score < bestScore) { bestScore = score; best = kv.Key; }
        }
        return best;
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
        if (!IsHome(key)) UpdateLabel(key);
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

    // Amount written above each box that has chips.
    private void UpdateLabel(string id)
    {
        var pile = piles[id];
        pileLabels.TryGetValue(id, out var label);
        if (pile.Count == 0)
        {
            if (label != null) Destroy(label.gameObject);
            pileLabels.Remove(id);
            return;
        }
        if (label == null)
        {
            var go = new GameObject("Bet_Amount_" + id, typeof(RectTransform));
            go.transform.SetParent(chipRoot, false);
            label = go.AddComponent<TextMeshPro>();
            label.fontSize = 0.32f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.color = new Color(1f, 0.85f, 0.3f);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(0.08f, 0.03f);
            pileLabels[id] = label;
        }
        label.text = pile.Sum(c => c.Value).ToString();
        label.transform.position = PileSlot(id, pile.Count) + Vector3.up * 0.018f;
        label.transform.rotation = transform.rotation * Quaternion.Euler(50f, 0f, 0f);
    }

    private void RecountBets()
    {
        if (phase == Phase.Busy) return;   // during the spin, "bets" holds the committed bets
        bets.Clear();
        foreach (var kv in piles)
        {
            if (IsHome(kv.Key) || kv.Value.Count == 0) continue;
            bets[kv.Key] = kv.Value.Sum(c => c.Value);
        }
        foreach (var id in pileLabels.Keys.ToList()) if (!bets.ContainsKey(id)) UpdateLabel(id);
    }

    // CLEAR: every chip on the layout goes back to the player's stacks.
    private void ClearAllBets()
    {
        var touched = new HashSet<string>();
        foreach (var id in spots.Keys)
        {
            var pile = piles[id];
            foreach (var c in pile) { c.pile = HomeKey(c.type); piles[c.pile].Add(c); touched.Add(c.pile); }
            pile.Clear();
            UpdateLabel(id);
        }
        foreach (var k in touched) LayoutPile(k);
        RecountBets();
        if (touched.Count > 0) Click();
    }

    // REBET: the same amounts on the same boxes, with the chips the player has (largest first).
    private bool Rebet()
    {
        bool all = true;
        foreach (var kv in lastBets)
        {
            if (!spots.ContainsKey(kv.Key)) continue;
            int left = kv.Value;
            var taken = new List<TableChip>();
            for (int t = CasinoBank.ChipTypes - 1; t >= 0 && left > 0; t--)
            {
                var home = piles[HomeKey(t)];
                while (left >= CasinoBank.ChipValues[t] && home.Count > taken.Count(x => x.type == t))
                {
                    taken.Add(home[home.Count - 1 - taken.Count(x => x.type == t)]);
                    left -= CasinoBank.ChipValues[t];
                }
            }
            if (left > 0) { all = false; continue; }
            foreach (var c in taken) { piles[c.pile].Remove(c); c.pile = kv.Key; piles[kv.Key].Add(c); }
            for (int t = 0; t < CasinoBank.ChipTypes; t++) LayoutPile(HomeKey(t));
            LayoutPile(kv.Key);
        }
        RecountBets();
        Click();
        return all;
    }

    // SPIN: the chips on the layout are paid to the house (CasinoBank) and can't be picked up any more.
    // Each box's chips are grouped under one object so the dealer can carry them (stacks[id]).
    private bool CommitBets()
    {
        var counts = new int[CasinoBank.ChipTypes];
        foreach (var id in spots.Keys) foreach (var c in piles[id]) counts[c.type]++;
        if (!CasinoBank.TakeChips(counts)) return false;
        stacks.Clear();
        foreach (var id in spots.Keys)
        {
            var pile = piles[id];
            if (pile.Count == 0) continue;
            var root = new GameObject("Bet_" + id).transform;
            root.SetParent(transform, false);
            root.position = SpotPos(id);
            for (int i = 0; i < pile.Count; i++)
            {
                var c = pile[i];
                if (c.move != null) { StopCoroutine(c.move); c.move = null; }
                c.go.transform.SetPositionAndRotation(PileSlot(id, i), transform.rotation);
                c.go.transform.SetParent(root, true);
                SetCollidable(c, false);
                if (c.grab != null) c.grab.enabled = false;
                foreach (var t in c.go.GetComponentsInChildren<Transform>(true))
                    if (t != c.go.transform && t.name.StartsWith("ISDK")) t.gameObject.SetActive(false);   // no more grabbing
                chips.Remove(c);
            }
            if (pileLabels.TryGetValue(id, out var label) && label != null) label.transform.SetParent(root, true);
            pileLabels.Remove(id);
            pile.Clear();
            stacks[id] = root.gameObject;
        }
        return true;
    }

    // ================================================================ one spin of the wheel

    private IEnumerator SpinRound()
    {
        phase = Phase.Busy;
        int total = TotalBet;
        lastBets = new Dictionary<string, int>(bets);
        if (total <= 0 || !CommitBets()) { ClearAllBets(); GoView(seatEyes); EnterBetting("Not enough chips for these bets."); yield break; }
        SetBadge("");
        message = "The dealer takes the ball...";
        RefreshUI();
        GoView(viewWheel != null ? viewWheel : seatEyes);   // fly over the wheel to follow the ball

        // 1. the dealer takes the ball back from its pocket and carries it to the edge of the bowl
        float launch = LaunchAngle();
        yield return CarryBall(BallPos(launch, trackRadius, trackHeight + 0.02f));

        // 2. he spins the rotor with a gesture on the turret
        message = "The dealer spins the wheel...";
        RefreshUI();
        yield return SpinRotorGesture();

        // 3. he throws the ball in the other direction
        int index = forcedNumber >= 0 ? Array.IndexOf(Order, forcedNumber) : UnityEngine.Random.Range(0, 37);
        forcedNumber = -1;
        message = "The ball is rolling... Good luck!";
        RefreshUI();
        yield return BallRun(launch, index);

        int n = Order[index];
        history.Insert(0, n);
        if (history.Count > 10) history.RemoveAt(history.Count - 1);
        SetBadge(n + " " + ColorName(n), n);
        if (board != null) board.text = "<color=" + ColorTag(n) + ">" + n + " " + ColorName(n) + "</color>";
        message = "<color=" + ColorTag(n) + ">" + n + " " + ColorName(n) + "</color>!";
        RefreshUI();
        yield return new WaitForSeconds(1.6f);   // time to clearly see the ball in its pocket

        // back to the player's seat for what follows
        GoView(seatEyes);
        yield return new WaitForSeconds(viewMoveTime * 0.6f);

        // 4. the dolly on the winning number
        if (dolly != null && spots.ContainsKey(n.ToString()))
            yield return CarryWithHand(dolly, SpotPos(n.ToString()) + Vector3.up * 0.001f, 0.5f);

        // 5. collect the losing bets, then pay the winning ones
        int back = 0;
        var winners = new List<(string id, int win)>();
        foreach (var kv in bets.ToList())
        {
            int m = Payout(kv.Key, n);
            if (m < 0)
            {
                if (stacks.TryGetValue(kv.Key, out var s) && s != null) yield return CarryWithHand(s.transform, chipTray.position, 0.45f, true);
                Click();
            }
            else { winners.Add((kv.Key, kv.Value * m)); back += kv.Value * (m + 1); }
        }
        var toPlayer = new List<Transform>();
        foreach (var (id, win) in winners)
        {
            var w = MakeStack(win, chipTray.position, false);
            Click();
            yield return CarryWithHand(w.transform, SpotPos(id) + spots[id].right * 0.042f, 0.5f);
            toPlayer.Add(w.transform);
            if (stacks.TryGetValue(id, out var s) && s != null) toPlayer.Add(s.transform);
        }
        stacks.Clear();
        bets.Clear();

        int net = back - total;
        if (back > 0)
        {
            if (winClip != null && sfx != null) sfx.PlayOneShot(winClip, 0.7f);
            message += net > 0 ? " You win <b>" + net + "</b>!" : " You get " + back + " back.";
            RefreshUI();
            yield return new WaitForSeconds(0.8f);
            foreach (var t in toPlayer) StartCoroutine(Slide(t, playerChips.position, 0.5f, 0.04f, true));
            yield return new WaitForSeconds(0.55f);
            Click();
            CasinoBank.Win(back);
        }
        else message += " You lose " + total + ".";
        RefreshUI();

        // 6. the dolly comes back
        yield return new WaitForSeconds(1.2f);
        if (dolly != null) yield return CarryWithHand(dolly, dollyRest, 0.45f);
        yield return dealer.Rest(true, 0.3f);

        string result = message;
        if (CasinoBank.Credits < 5) { CasinoBank.Win(500); result += " The house offers you 500 credits."; }
        EnterBetting(result + " <size=80%>Put chips on the boxes, or REBET for the same bets.</size>");
        Raise("resolved");
    }

    // angle (in the wheel's space) of the point of the rim closest to the dealer
    private float LaunchAngle()
    {
        Vector3 d = center.InverseTransformPoint(dealer.transform.position);
        return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
    }

    private IEnumerator CarryBall(Vector3 localTarget)
    {
        Vector3 from = ball.position;
        dealer.LookAt(from);
        yield return dealer.MoveHand(true, dealer.Reachable(from, true) + Vector3.up * 0.03f, 0.35f);
        ballState = BallState.Free;
        PlaySound(clickClip, from, 0.4f);
        Vector3 to = center.TransformPoint(localTarget);
        yield return Tween(0.45f, e =>
        {
            Vector3 p = Vector3.Lerp(from, to, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 0.06f);
            ball.position = p;
            dealer.SetRight(dealer.Reachable(p, true) + Vector3.up * 0.02f);
        });
    }

    private IEnumerator SpinRotorGesture()
    {
        Vector3 top = turret.position;
        dealer.LookAt(top);
        Vector3 reach = dealer.Reachable(top, true);
        yield return dealer.MoveHand(true, reach + Vector3.up * 0.02f, 0.3f);
        rotorSpeed = UnityEngine.Random.Range(110f, 150f);
        yield return Tween(0.45f, e =>
        {
            float a = e * 300f * Mathf.Deg2Rad;
            dealer.SetRight(reach + Vector3.up * 0.02f + center.rotation * new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 0.035f);
        });
        yield return dealer.MoveHand(true, dealer.Reachable(ball.position, true) + Vector3.up * 0.02f, 0.25f);
    }

    // The ball runs on the track in the opposite direction, slows down, drops, bounces on the pockets and stops in "index".
    private IEnumerator BallRun(float launchAngle, int index)
    {
        if (rollSource != null) { rollSource.pitch = 1.2f; rollSource.Play(); }
        float angle = launchAngle, w0 = -UnityEngine.Random.Range(560f, 680f), wDrop = -170f;
        float T = UnityEngine.Random.Range(3.6f, 4.6f);
        StartCoroutine(dealer.Rest(true, 0.4f));
        dealer.LookAt(center.position);

        Vector3 start = center.InverseTransformPoint(ball.position);
        bool said = false;
        for (float t = 0f; t < T; t += Time.deltaTime)
        {
            float k = t / T;
            float w = Mathf.Lerp(w0, wDrop, k);
            angle += w * Time.deltaTime;
            Vector3 p = BallPos(angle, trackRadius, trackHeight);
            if (t < 0.15f) p = Vector3.Lerp(start, p, t / 0.15f);
            ball.localPosition = p;
            if (rollSource != null) { rollSource.pitch = Mathf.Lerp(1.25f, 0.75f, k); rollSource.volume = Mathf.Lerp(0.6f, 0.35f, k); }
            if (!said && k > 0.55f) { said = true; message = "<b>No more bets!</b>"; RefreshUI(); }
            yield return null;
        }

        // descent: angle relative to the rotor, which slows down until the target pocket
        float rel0 = angle - rotorAngle;
        float relT = index * PocketStep;
        float vRel = Mathf.Abs(wDrop - rotorSpeed);
        float d = Mathf.Repeat(rel0 - relT, 360f);
        if (d < 200f) d += 360f;
        float D = Mathf.Clamp(2f * d / vRel, 1.8f, 4f);
        int lastHop = -1;
        for (float t = 0f; t < D; t += Time.deltaTime)
        {
            float u = t / D;
            float rel = rel0 - d * (1f - (1f - u) * (1f - u));
            float fall = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.3f));
            float hops = u > 0.25f ? Mathf.Abs(Mathf.Sin((u - 0.25f) * Mathf.PI * 7f)) * (1f - u) * (1f - u) : 0f;
            float r = Mathf.Lerp(trackRadius, pocketRadius, fall) + hops * 0.03f;
            float h = Mathf.Lerp(trackHeight, pocketHeight, fall) + hops * 0.035f;
            ball.localPosition = BallPos(rotorAngle + rel, r, h);
            int hop = u > 0.25f ? Mathf.FloorToInt((u - 0.25f) * 7f) : -1;
            if (hop != lastHop && hop >= 0) { lastHop = hop; PlaySound(clickClip, ball.position, 0.7f * (1f - u)); }
            if (rollSource != null) rollSource.volume = Mathf.Lerp(0.35f, 0f, u * 2f);
            yield return null;
        }
        if (rollSource != null) rollSource.Stop();
        ballRel = relT;
        ballState = BallState.InPocket;
        PlaySound(clickClip, ball.position, 0.35f);
        dealer.LookAt(null);
        yield return new WaitForSeconds(0.4f);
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

    private static IEnumerator Slide(Transform obj, Vector3 to, float duration, float arc, bool destroyAtEnd = false)
    {
        if (obj == null) yield break;
        Vector3 from = obj.position;
        yield return Tween(duration, e => { if (obj != null) obj.position = Vector3.Lerp(from, to, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * arc); });
        if (destroyAtEnd && obj != null) Destroy(obj.gameObject);
    }

    // Stack of chips; "label" adds the amount written above it (player's bets).
    private GameObject MakeStack(int amount, Vector3 pos, bool label)
    {
        var root = new GameObject("Chips_" + amount);
        root.transform.SetParent(transform, false);
        root.transform.position = pos;
        int total = amount, n = 0;
        for (int v = 0; v < ChipValues.Length && n < 30; v++)
        {
            while (amount >= ChipValues[v] && n < 30)
            {
                amount -= ChipValues[v];
                var chip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(chip.GetComponent<Collider>());
                chip.name = "Chip_" + ChipValues[v];
                chip.transform.SetParent(root.transform, false);
                chip.transform.localScale = new Vector3(0.036f, 0.0017f, 0.036f);
                chip.transform.localPosition = new Vector3(UnityEngine.Random.Range(-0.0012f, 0.0012f), 0.0017f + n * 0.0035f, UnityEngine.Random.Range(-0.0012f, 0.0012f));
                chip.transform.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                var mat = chipMaterials != null && chipMaterials.Length > 3 ? chipMaterials[3 - v] : null;   // 100 black, 25 green, 10 blue, 5 red
                if (mat != null) chip.GetComponent<MeshRenderer>().sharedMaterial = mat;
                n++;
            }
        }
        if (label)
        {
            var go = new GameObject("Amount", typeof(RectTransform));
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3(0f, n * 0.0035f + 0.018f, 0f);
            go.transform.rotation = transform.rotation * Quaternion.Euler(50f, 0f, 0f);
            var t = go.AddComponent<TextMeshPro>();
            t.text = total.ToString();
            t.fontSize = 0.32f;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.color = new Color(1f, 0.85f, 0.3f);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(0.08f, 0.03f);
        }
        return root;
    }

    // ================================================================ display and buttons

    private void SetBadge(string text, int n = -1)
    {
        if (resultBadge == null) return;
        resultBadge.text = text;
        Transform badge = resultBadge.transform.parent != null ? resultBadge.transform.parent : resultBadge.transform;
        badge.gameObject.SetActive(!string.IsNullOrEmpty(text));
        if (resultBadgeBack != null && n >= 0)
        {
            var m = n == 0 ? greenMaterial : (IsRed(n) ? redMaterial : blackMaterial);
            if (m != null) resultBadgeBack.sharedMaterial = m;
        }
    }

    private void EnterBetting(string msg)
    {
        phase = Phase.Betting;
        message = msg;
        homeDirty = true;   // make sure the player's chips are on the table
        RefreshUI();
    }

    private string Label(string action)
    {
        switch (action)
        {
            case "CLEARALL": return "CLEAR";
            case "VIEW": return currentView == viewLayout && viewLayout != null ? "SEAT" : "VIEW";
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
                if (!CurrentStep.action.StartsWith("PLACE_")) list.Add(CurrentStep.action);
                list.Add("SKIP");
            }
            return list;
        }
        switch (phase)
        {
            case Phase.Idle: list.Add("PLAY"); break;
            case Phase.Betting:
                if (TotalBet > 0) list.Add("SPIN");
                if (TotalBet > 0) list.Add("CLEARALL");
                else if (lastBets.Count > 0 && lastBets.Values.Sum() <= CasinoBank.Credits) list.Add("REBET");
                if (viewLayout != null) list.Add("VIEW");
                list.Add("RULES");
                list.Add("LEAVE");
                break;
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

        // yellow tutorial frame around the button (or the box) to press
        tutoFrame.on = false;
        if (InTutorial && !waiting)
        {
            var targets = new List<Renderer>();
            string act = CurrentStep.action;
            if (CurrentStep.highlight == "layout" && layout != null) targets.AddRange(layout.GetComponentsInChildren<Renderer>());
            if (CurrentStep.highlight == "chips")
                for (int t = 0; t < CasinoBank.ChipTypes; t++)
                    foreach (var c in piles[HomeKey(t)]) if (c.go != null) targets.Add(c.go.GetComponent<Renderer>());
            if (act.StartsWith("PLACE_") && spots.TryGetValue(act.Substring(6), out var cellT)) targets.Add(cellT.GetComponent<Renderer>());
            for (int i = 0; i < n; i++)
                if (slotAction[i] == act && act != "NEXT") targets.AddRange(slots[i].GetComponentsInChildren<Renderer>());
            if (targets.Count == 0)   // NEXT: frame the NEXT button (not SKIP)
                for (int i = 0; i < n; i++) if (slotAction[i] == "NEXT") targets.AddRange(slots[i].GetComponentsInChildren<Renderer>());
            tutoFrame.on = ShowFrame(tutoFrame, targets, 0.015f);
        }
        tutoFrame.root.gameObject.SetActive(tutoFrame.on);
        arrow.gameObject.SetActive(tutoFrame.on);

        RefreshScreen();   // (the aim frame cursorFrame is managed by ShowAim)
    }

    private void RefreshScreen()
    {
        string text;
        int credits = CasinoBank.Credits;
        if (InTutorial)
        {
            text = "<color=#FFD54A><size=70%>TUTORIAL  " + (stepIndex + 1) + " / " + steps.Count + "</size></color>\n" + CurrentStep.text;
            if (!waiting) text += "\n<size=70%><color=#FFD54A>>> " + (CurrentStep.action.StartsWith("PLACE_") ? "Put a chip on the highlighted box" : "Press the highlighted button") + "</color>   (SKIP to skip the tutorial)</size>";
            else text += "\n<size=70%>" + message + "</size>";
        }
        else if (phase == Phase.Idle)
            text = "<b>ROULETTE</b>\nPress <b>PLAY</b> to sit at the table.\n<size=70%>Credits " + credits + "</size>";
        else
        {
            text = "<b>" + message + "</b>";
            if (bets.Count > 0)
                text += "\n<size=70%>" + string.Join("   ", bets.Select(kv => SpotName(kv.Key) + " <color=#FFD54A>" + kv.Value + "</color>")) + "</size>";
            text += "\n<size=75%>Bet <color=#FFD54A>" + TotalBet + "</color>     Chips in front of you <color=#FFD54A>" + (phase == Phase.Busy ? credits : FreeChipsValue()) + "</color></size>";
        }
        if (history.Count > 0)
            text += "\n<size=60%>Last: " + string.Join(" ", history.Select(h => "<color=" + ColorTag(h) + ">" + h + "</color>")) + "</size>";
        if (screen != null) screen.text = text;
        if (zoomText != null) zoomText.text = text;
    }

    // ---------------------------------------------------------------- yellow frames

    private class Frame { public Transform root; public Bounds bounds; public bool on; }

    private Frame BuildFrame(string name)
    {
        var f = new Frame { root = new GameObject(name).transform };
        f.root.SetParent(transform, false);
        for (int i = 0; i < 4; i++) Bar(f.root, "Rim_" + i);
        f.root.gameObject.SetActive(false);
        return f;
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
    private bool ShowFrame(Frame f, List<Renderer> rends, float pad)
    {
        bool any = false;
        Bounds b = default;
        foreach (var r in rends)
        {
            if (r == null || r.transform.IsChildOf(tutoFrame.root) || r.transform.IsChildOf(cursorFrame.root) || r.transform == arrow) continue;
            Bounds w = r.bounds;
            for (int k = 0; k < 8; k++)
            {
                Vector3 c = w.center + Vector3.Scale(w.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                Vector3 l = transform.InverseTransformPoint(c);
                if (!any) { b = new Bounds(l, Vector3.zero); any = true; } else b.Encapsulate(l);
            }
        }
        if (!any) return false;
        f.bounds = b;
        const float th = 0.006f;
        float sx = b.size.x + 2f * pad, sz = b.size.z + 2f * pad, y = b.max.y - b.center.y + 0.003f;
        f.root.localPosition = b.center;
        f.root.localRotation = Quaternion.identity;
        f.root.localScale = Vector3.one;
        Place(f.root.GetChild(0), new Vector3(0f, y, sz / 2f), new Vector3(sx + th, th, th));
        Place(f.root.GetChild(1), new Vector3(0f, y, -sz / 2f), new Vector3(sx + th, th, th));
        Place(f.root.GetChild(2), new Vector3(sx / 2f, y, 0f), new Vector3(th, th, sz + th));
        Place(f.root.GetChild(3), new Vector3(-sx / 2f, y, 0f), new Vector3(th, th, sz + th));
        return true;
    }

    private static void Place(Transform t, Vector3 p, Vector3 s) { t.localPosition = p; t.localScale = s; }

    // ================================================================ sounds (generated)

    private void Click() { if (playerChips != null) PlaySound(chipClip, playerChips.position, 0.8f); }

    private void PlaySound(AudioClip clip, Vector3 at, float volume)
    {
        if (sfx == null || clip == null) return;
        sfx.transform.position = at;
        sfx.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
        sfx.PlayOneShot(clip, volume);
    }

    // "knock" of the ball against the separators of the pockets
    private static AudioClip MakeBallClick()
    {
        const int rate = 44100; int n = rate / 12;
        var data = new float[n];
        var rng = new System.Random(3);
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            float s = Mathf.Sin(2f * Mathf.PI * 4200f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 6900f * t) * 0.25f + (float)(rng.NextDouble() - 0.5) * Mathf.Exp(-t * 1500f);
            data[i] = s * Mathf.Exp(-t * 160f) * 0.6f;
        }
        var clip = AudioClip.Create("Ball", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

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
