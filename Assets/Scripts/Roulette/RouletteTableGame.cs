using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

// Table de roulette avec croupier, installee dans le casino (menu Casino/10). Meme principe que le blackjack :
//  - PLAY : le joueur s'assoit (CasinoPlayer.Sit). LEAVE : il se releve devant la table.
//  - BET (ou REBET) : la vue passe au-dessus du tapis ; on clique (rayon / clic souris) la case exacte,
//    puis on choisit le montant avec les boutons de jetons. Plusieurs mises possibles, jamais plus que ses credits.
//  - SPIN : la vue passe au-dessus de la roue pour suivre la bille, puis revient a la place du joueur.
//  - Le croupier lance la roue et la bille, pose la "dolly" sur le numero gagnant, ramasse et paye.
//  - Tutoriel guide au premier PLAY : un cadre jaune entoure le seul bouton (ou la seule case) a presser.
// Roulette europeenne (un seul 0) : chances simples 1:1, douzaine 2:1, numero plein 35:1.
public class RouletteTableGame : MonoBehaviour
{
    [Header("Croupier")]
    public BlackjackDealer dealer;

    [Header("Roue (tout est dans le repere de 'center', a la hauteur du tapis)")]
    public Transform center;
    public Transform rotor;
    public Transform ball;
    public Transform turret;
    public float trackRadius = 0.33f, trackHeight = 0.095f;
    public float pocketRadius = 0.198f, pocketHeight = 0.062f;

    [Header("Tapis")]
    [Tooltip("Parent des cases 'Spot_RED', 'Spot_17'... (chaque case a un collider + rayon qui appelle PickSpot).")]
    public Transform layout;
    public Transform dolly;
    public Transform playerChips;
    public Transform chipTray;
    [Tooltip("Materiaux des jetons de 5, 10, 25 et 100.")]
    public Material[] chipMaterials = new Material[4];

    [Header("Joueur et vues")]
    public Transform seatEyes;
    public Transform standSpot;
    [Tooltip("Vue plongeante sur le tapis pendant les mises.")]
    public Transform viewLayout;
    [Tooltip("Vue au-dessus de la roue pendant le lancer.")]
    public Transform viewWheel;
    public float viewMoveTime = 0.9f;

    [Header("Boutons (roles changeants)")]
    public GameObject[] slots;
    public float slotSpacing = 0.145f;

    [Header("Affichage")]
    public TextMeshPro screen;
    [Tooltip("Texte visible depuis les vues plongeantes (copie de l'ecran).")]
    public TextMeshPro zoomText;
    [Tooltip("Grand panneau suspendu au-dessus de la table (optionnel).")]
    public TextMeshPro board;
    public TextMeshPro resultBadge;
    public Renderer resultBadgeBack;
    public Material redMaterial, blackMaterial, greenMaterial;
    public Material highlightMaterial;

    [Header("Sons")]
    public AudioSource sfx;
    public AudioSource rollSource;
    public AudioClip winClip;

    // ================================================================ regles

    public static readonly int[] Order = RouletteWheel.Order;
    public static bool IsRed(int n) => RouletteWheel.IsRed(n);
    private const float PocketStep = 360f / 37f;

    // gain (en plus de la mise) pour 1 mise sur "id" si le numero n sort, -1 si perdu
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

    // ================================================================ etat

    private enum Phase { Idle, Betting, Pick, Chips, Busy }
    private Phase phase = Phase.Idle;
    private string sel;          // case qui recoit les jetons

    private readonly Dictionary<string, Transform> spots = new Dictionary<string, Transform>();
    private readonly Dictionary<string, int> bets = new Dictionary<string, int>();
    private readonly Dictionary<string, GameObject> stacks = new Dictionary<string, GameObject>();
    private Dictionary<string, int> lastBets = new Dictionary<string, int>();
    private readonly List<int> history = new List<int>();
    private int forcedNumber = -1;
    private string message = "";

    private int TotalBet => bets.Values.Sum();

    // roue et bille
    private float rotorAngle, rotorSpeed;
    private enum BallState { InPocket, Free }
    private BallState ballState = BallState.InPocket;
    private float ballRel;               // angle de la bille par rapport au rotor quand elle est dans une case
    private Vector3 dollyRest;

    // vue du joueur
    private Transform viewPivot, currentView;
    private Coroutine viewMove;

    private string[] slotAction;
    private TMP_Text[][] slotLabels;
    private Frame tutoFrame, cursorFrame;
    private Transform arrow;

    private AudioClip chipClip, clickClip;
    private static readonly int[] ChipValues = { 100, 25, 10, 5 };

    // ================================================================ tutoriel guide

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
        ClearAllBets(false);
        GoView(seatEyes, true);
        string chip = CasinoBank.Credits >= 25 ? "+25" : "+5";
        steps = new List<Step>
        {
            new Step("<b>Welcome to Roulette!</b>\nThe dealer spins the wheel and throws a ball.\nGuess where it stops: <b>37 pockets, 0 to 36</b>.", "NEXT"),
            new Step("This is the <b>betting layout</b>. Each number is <b>red</b> or <b>black</b>,\nthe <b>0</b> is green. Your chips go on these boxes.", "NEXT", null, "layout"),
            new Step((CasinoPlayer.InVR ? "Let's place a bet. Press <b>BET</b>,\nthen aim at the layout with your ray." : "Let's place a bet. Press <b>BET</b>:\nyou will see the whole layout from above."), "BET"),
            new Step("<b>Click the exact box</b> you want to bet on.\nThe easiest bet is the color: click <b>RED</b>.", "CELL_RED"),
            new Step("Now choose <b>how much</b>. Each chip button adds to this box\n(press it several times). Add a <b>" + chip.Substring(1) + "</b> chip.", chip),
            new Step("Your chips are on RED. Press <b>OK</b> to confirm.\nAfter that you can click other boxes to add more bets.", "OK"),
            new Step((CasinoPlayer.InVR ? "Press <b>SPIN</b>, then look at the wheel\nto watch where the ball lands!" : "Press <b>SPIN</b>: the view flies above the wheel\nso you can watch where the ball lands!"), "SPIN", "resolved"),
            new Step("The ball stopped on <b><color=#FF4D4D>32 RED</color></b>: <b>you win!</b>\nRED pays <b>1:1</b>: you get your bet back plus the same amount.\nThe gold marker (the <i>dolly</i>) shows the winning number.", "NEXT"),
            new Step("<b>Payouts</b>\nRED / BLACK, EVEN / ODD, 1-18 / 19-36 pay <b>1:1</b>.\nA dozen (1st, 2nd, 3rd 12) pays <b>2:1</b>.\nOne number pays <b>35:1</b>! On <b>0</b>, all other bets lose.", "NEXT"),
            new Step("<b>Tutorial complete!</b>\nBET to click your boxes, SPIN to play, REBET to repeat your bets,\nRULES to see this again, LEAVE to stand up.", "NEXT"),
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
            message = "Your turn! Press BET to place your chips.";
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

        viewPivot = new GameObject("Vue_Camera").transform;
        viewPivot.SetParent(transform, false);
        currentView = seatEyes;

        tutoFrame = BuildFrame("Cadre_Tutoriel");
        cursorFrame = BuildFrame("Cadre_Case");
        arrow = Bar(transform, "Fleche_Tutoriel").transform;
        arrow.localScale = Vector3.one * 0.03f;
        arrow.gameObject.SetActive(false);

        slotAction = new string[slots.Length];
        slotLabels = new TMP_Text[slots.Length][];
        for (int i = 0; i < slots.Length; i++)
            slotLabels[i] = slots[i] != null ? slots[i].GetComponentsInChildren<TMP_Text>(true) : new TMP_Text[0];

        ballRel = UnityEngine.Random.Range(0, 37) * PocketStep;
        rotorSpeed = 12f;   // la roue tourne doucement au repos
        SetBadge("");
        if (zoomText != null) zoomText.gameObject.SetActive(false);
        RefreshUI();
    }

    private void Update()
    {
        // le rotor tourne toujours et ralentit lentement vers une petite vitesse de repos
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
    }

    private void LateUpdate()
    {
        // le numero gagnant se tourne doucement vers le joueur (en restant droit)
        if (resultBadge == null) return;
        CasinoPlayer.FaceHead(resultBadge.transform.parent != null ? resultBadge.transform.parent : resultBadge.transform);
    }

    private static Vector3 BallPos(float angle, float r, float h) => Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, h, r);

    // ================================================================ vues (camera du joueur)

    // Deplace la vue du joueur (assis) vers une pose : en douceur, ou tout de suite.
    private void GoView(Transform to, bool instant = false)
    {
        if (to == null || !CasinoPlayer.Seated) { currentView = to != null ? to : currentView; return; }
        // VR : jamais de camera qui vole (le decor bougerait autour du joueur) : on reste sur le siege,
        // le tapis se vise au rayon et la roue se regarde depuis la place.
        if (CasinoPlayer.InVR) { currentView = to; RefreshZoom(); return; }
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
        if (zoomText != null) zoomText.gameObject.SetActive(!CasinoPlayer.InVR && CasinoPlayer.Seated && currentView != seatEyes && currentView != null);
    }

    // ================================================================ boutons et cases

    public void Slot0() => Press(0);
    public void Slot1() => Press(1);
    public void Slot2() => Press(2);
    public void Slot3() => Press(3);
    public void Slot4() => Press(4);
    public void Slot5() => Press(5);

    // Appele par le rayon (VR) ou le clic souris (mode desktop) sur une case du tapis.
    public void PickSpot(string id)
    {
        if (!spots.ContainsKey(id)) return;
        if (InTutorial)
        {
            if (waiting || CurrentStep.action != "CELL_" + id) return;
            Choose(id);
            NextStep();
            return;
        }
        if (phase != Phase.Pick && phase != Phase.Chips) return;
        Choose(id);
    }

    private void Press(int i)
    {
        if (slotAction == null || i >= slotAction.Length || string.IsNullOrEmpty(slotAction[i])) return;
        string a = slotAction[i];
        if (InTutorial && (waiting || a != CurrentStep.action)) return;   // seul le bouton encadre repond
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
                EnterBetting("Welcome back! Press BET to place your chips.");
                break;
            case "LEAVE":
                ClearAllBets(true);
                if (viewMove != null) StopCoroutine(viewMove);
                currentView = seatEyes;
                if (standSpot != null) CasinoPlayer.Stand(standSpot);
                RefreshZoom();
                phase = Phase.Idle;
                message = "";
                RefreshUI();
                break;
            case "RULES": StartTutorial(); break;

            case "BET":
                EnterPick("<b>Click the box</b> you want to bet on.");
                break;
            case "REBET":
                foreach (var kv in lastBets) SetSpotBet(kv.Key, kv.Value);
                EnterPick("Same bets as last time. Click a box to change it, or SPIN.");
                break;
            case "DONE":
                GoView(seatEyes);
                EnterBetting(TotalBet > 0 ? "Total bet " + TotalBet + ". Press SPIN when ready." : "Press BET to place your chips.");
                break;

            // --- montant sur la case choisie
            case "+5": AddChips(5); break;
            case "+25": AddChips(25); break;
            case "+100": AddChips(100); break;
            case "ALLIN": SetSpotBet(sel, Get(sel) + (CasinoBank.Credits - TotalBet) / 5 * 5); break;
            case "CLEAR": SetSpotBet(sel, 0); break;
            case "OK":
                EnterPick(TotalBet > 0 ? "Total bet <b>" + TotalBet + "</b>. Click another box, or SPIN." : "Click the box you want to bet on.");
                break;

            case "CLEARALL":
                ClearAllBets(true);
                if (phase == Phase.Pick) EnterPick("Bets removed. Click a box to bet.");
                else EnterBetting("Bets removed. Press BET.");
                break;
            case "SPIN":
                if (InTutorial) forcedNumber = 32;
                StartCoroutine(SpinRound());
                break;
            case "NEXT": break;
        }
    }

    private void Choose(string id)
    {
        sel = id;
        phase = Phase.Chips;
        message = "<b>" + SpotName(id) + "</b> (pays " + PayText(id) + "). Choose the amount: "
                + (Get(id) > 0 ? Get(id) + " on it now." : "add chips.")
                + "  <size=80%>Free credits " + (CasinoBank.Credits - TotalBet) + "</size>";
        Click();
        RefreshUI();
    }

    // ================================================================ mises

    private int Get(string id) => id != null && bets.TryGetValue(id, out int v) ? v : 0;

    private void AddChips(int v)
    {
        if (TotalBet + v > CasinoBank.Credits) return;
        SetSpotBet(sel, Get(sel) + v);
    }

    private void SetSpotBet(string id, int amount)
    {
        if (id == null || !spots.ContainsKey(id)) return;
        amount = Mathf.Max(0, amount);
        if (stacks.TryGetValue(id, out var old) && old != null) Destroy(old);
        stacks.Remove(id);
        bets.Remove(id);
        if (amount > 0)
        {
            bets[id] = amount;
            var s = MakeStack(amount, SpotPos(id), true);
            stacks[id] = s;
            StartCoroutine(Drop(s.transform));
        }
        Click();
        message = Get(id) > 0
            ? "<b>" + Get(id) + "</b> on " + SpotName(id) + " (pays " + PayText(id) + ").  Total bet " + TotalBet + "  <size=80%>Free " + (CasinoBank.Credits - TotalBet) + "</size>"
            : "No chips on " + SpotName(id) + ".";
        RefreshUI();
    }

    private Vector3 SpotPos(string id) => spots[id].position + spots[id].up * 0.0012f;

    private void ClearAllBets(bool slideBack)
    {
        foreach (var s in stacks.Values)
        {
            if (s == null) continue;
            if (slideBack && playerChips != null) StartCoroutine(Slide(s.transform, playerChips.position, 0.35f, 0.03f, true));
            else Destroy(s);
        }
        stacks.Clear();
        bets.Clear();
    }

    private IEnumerator Drop(Transform t)
    {
        Vector3 end = t.position;
        yield return Tween(0.15f, e => { if (t != null) t.position = end + Vector3.up * (0.04f * (1f - e)); });
    }

    // ================================================================ un tour de roue

    private IEnumerator SpinRound()
    {
        phase = Phase.Busy;
        int total = TotalBet;
        if (total <= 0 || !CasinoBank.TryBet(total)) { ClearAllBets(true); GoView(seatEyes); EnterBetting("Not enough credits for these bets."); yield break; }
        lastBets = new Dictionary<string, int>(bets);
        SetBadge("");
        message = "The dealer takes the ball...";
        RefreshUI();
        GoView(viewWheel != null ? viewWheel : seatEyes);   // on survole la roue pour suivre la bille

        // 1. le croupier reprend la bille dans sa case et la porte au bord de la cuvette
        float launch = LaunchAngle();
        yield return CarryBall(BallPos(launch, trackRadius, trackHeight + 0.02f));

        // 2. il lance le rotor d'un geste sur la tourelle
        message = "The dealer spins the wheel...";
        RefreshUI();
        yield return SpinRotorGesture();

        // 3. il lance la bille dans l'autre sens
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
        yield return new WaitForSeconds(1.6f);   // le temps de bien voir la bille dans sa case

        // retour a la place du joueur pour la suite
        GoView(seatEyes);
        yield return new WaitForSeconds(viewMoveTime * 0.6f);

        // 4. la dolly sur le numero gagnant
        if (dolly != null && spots.ContainsKey(n.ToString()))
            yield return CarryWithHand(dolly, SpotPos(n.ToString()) + Vector3.up * 0.001f, 0.5f);

        // 5. on ramasse les mises perdantes, puis on paye les gagnantes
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

        // 6. la dolly revient
        yield return new WaitForSeconds(1.2f);
        if (dolly != null) yield return CarryWithHand(dolly, dollyRest, 0.45f);
        yield return dealer.Rest(true, 0.3f);

        string result = message;
        if (CasinoBank.Credits < 5) { CasinoBank.Win(500); result += " The house offers you 500 credits."; }
        EnterBetting(result + " <size=80%>BET to play, REBET for the same bets.</size>");
        Raise("resolved");
    }

    // angle (repere de la roue) du point du bord le plus proche du croupier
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

    // La bille tourne sur la piste en sens inverse, ralentit, descend, rebondit sur les cases et s'arrete dans "index".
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

        // descente : angle relatif au rotor qui ralentit jusqu'a la case visee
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

    // Le croupier prend un objet (aussi loin que possible), le rapproche et le pose a "to".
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

    // ================================================================ petits outils d'animation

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

    // Pile de jetons ; "label" ajoute le montant ecrit au-dessus (mises du joueur).
    private GameObject MakeStack(int amount, Vector3 pos, bool label)
    {
        var root = new GameObject("Jetons_" + amount);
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
                chip.name = "Jeton_" + ChipValues[v];
                chip.transform.SetParent(root.transform, false);
                chip.transform.localScale = new Vector3(0.036f, 0.0017f, 0.036f);
                chip.transform.localPosition = new Vector3(UnityEngine.Random.Range(-0.0012f, 0.0012f), 0.0017f + n * 0.0035f, UnityEngine.Random.Range(-0.0012f, 0.0012f));
                chip.transform.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                var mat = chipMaterials != null && chipMaterials.Length > 3 ? chipMaterials[3 - v] : null;   // 100 noir, 25 vert, 10 bleu, 5 rouge
                if (mat != null) chip.GetComponent<MeshRenderer>().sharedMaterial = mat;
                n++;
            }
        }
        if (label)
        {
            var go = new GameObject("Montant", typeof(RectTransform));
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

    // ================================================================ affichage et boutons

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
        RefreshUI();
    }

    private void EnterPick(string msg)
    {
        phase = Phase.Pick;
        message = msg;
        GoView(viewLayout != null ? viewLayout : seatEyes);
        RefreshUI();
    }

    private static string Label(string action)
    {
        switch (action)
        {
            case "ALLIN": return "ALL IN";
            case "CLEARALL": return "CLEAR";
            default: return action;
        }
    }

    private List<string> VisibleActions()
    {
        var list = new List<string>();
        if (InTutorial)
        {
            if (!waiting && !CurrentStep.action.StartsWith("CELL_")) list.Add(CurrentStep.action);
            return list;
        }
        int free = CasinoBank.Credits - TotalBet;
        bool canSpin = TotalBet > 0 && TotalBet <= CasinoBank.Credits;
        switch (phase)
        {
            case Phase.Idle: list.Add("PLAY"); break;
            case Phase.Betting:
                list.Add("BET");
                if (canSpin) list.Add("SPIN");
                if (TotalBet > 0) list.Add("CLEARALL");
                else if (lastBets.Count > 0 && lastBets.Values.Sum() <= CasinoBank.Credits) list.Add("REBET");
                list.Add("RULES");
                list.Add("LEAVE");
                break;
            case Phase.Pick:
                if (canSpin) list.Add("SPIN");
                if (TotalBet > 0) list.Add("CLEARALL");
                list.Add("DONE");
                break;
            case Phase.Chips:
                foreach (var (a, v) in new[] { ("+5", 5), ("+25", 25), ("+100", 100) }) if (v <= free) list.Add(a);
                if (free >= 5) list.Add("ALLIN");
                if (Get(sel) > 0) list.Add("CLEAR");
                list.Add("OK");
                break;
        }
        return list;
    }

    private void RefreshUI()
    {
        if (slotAction == null) return;   // pas encore demarre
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

        // cadre jaune du tutoriel autour du bouton (ou de la case) a presser
        tutoFrame.on = false;
        if (InTutorial && !waiting)
        {
            var targets = new List<Renderer>();
            string act = CurrentStep.action;
            if (CurrentStep.highlight == "layout" && layout != null) targets.AddRange(layout.GetComponentsInChildren<Renderer>());
            if (act.StartsWith("CELL_") && spots.TryGetValue(act.Substring(5), out var cellT)) targets.Add(cellT.GetComponent<Renderer>());
            for (int i = 0; i < n; i++)
                if (slotAction[i] == act && act != "NEXT") targets.AddRange(slots[i].GetComponentsInChildren<Renderer>());
            if (targets.Count == 0) for (int i = 0; i < n; i++) targets.AddRange(slots[i].GetComponentsInChildren<Renderer>());   // NEXT
            tutoFrame.on = ShowFrame(tutoFrame, targets, 0.015f);
        }
        tutoFrame.root.gameObject.SetActive(tutoFrame.on);
        arrow.gameObject.SetActive(tutoFrame.on);

        // cadre fixe sur la case qui recoit les jetons
        string cell = phase == Phase.Chips ? sel : null;
        cursorFrame.on = cell != null && spots.ContainsKey(cell) && ShowFrame(cursorFrame, new List<Renderer> { spots[cell].GetComponent<Renderer>() }, 0.004f);
        cursorFrame.root.gameObject.SetActive(cursorFrame.on);
        RefreshScreen();
    }

    private void RefreshScreen()
    {
        string text;
        int credits = CasinoBank.Credits;
        if (InTutorial)
        {
            text = "<color=#FFD54A><size=70%>TUTORIAL  " + (stepIndex + 1) + " / " + steps.Count + "</size></color>\n" + CurrentStep.text;
            if (!waiting) text += "\n<size=70%><color=#FFD54A>>> " + (CurrentStep.action.StartsWith("CELL_") ? "Click the highlighted box" : "Press the highlighted button") + "</color></size>";
            else text += "\n<size=70%>" + message + "</size>";
        }
        else if (phase == Phase.Idle)
            text = "<b>ROULETTE</b>\nPress <b>PLAY</b> to sit at the table.\n<size=70%>Credits " + credits + "</size>";
        else
        {
            text = "<b>" + message + "</b>";
            if (bets.Count > 0)
                text += "\n<size=70%>" + string.Join("   ", bets.Select(kv => SpotName(kv.Key) + " <color=#FFD54A>" + kv.Value + "</color>")) + "</size>";
            text += "\n<size=75%>Bet <color=#FFD54A>" + TotalBet + "</color>     Credits <color=#FFD54A>" + credits + "</color></size>";
        }
        if (history.Count > 0)
            text += "\n<size=60%>Last: " + string.Join(" ", history.Select(h => "<color=" + ColorTag(h) + ">" + h + "</color>")) + "</size>";
        if (CasinoPlayer.InVR) text = text.Replace("Click", "Select").Replace("click", "select");   // rayon + gachette ou pincement
        if (screen != null) screen.text = text;
        if (zoomText != null) zoomText.text = text;
    }

    // ---------------------------------------------------------------- cadres jaunes

    private class Frame { public Transform root; public Bounds bounds; public bool on; }

    private Frame BuildFrame(string name)
    {
        var f = new Frame { root = new GameObject(name).transform };
        f.root.SetParent(transform, false);
        for (int i = 0; i < 4; i++) Bar(f.root, "Bord_" + i);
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

    // Cadre a plat (dans le repere de la table) autour des objets donnes.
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

    // ================================================================ sons (generes)

    private void Click() { if (playerChips != null) PlaySound(chipClip, playerChips.position, 0.8f); }

    private void PlaySound(AudioClip clip, Vector3 at, float volume)
    {
        if (sfx == null || clip == null) return;
        sfx.transform.position = at;
        sfx.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
        sfx.PlayOneShot(clip, volume);
    }

    // "toc" de la bille contre les separateurs des cases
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
        var clip = AudioClip.Create("Bille", n, 1, rate, false);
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
        var clip = AudioClip.Create("Jetons", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
