using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Controller menu for the table games and the bar: nothing to aim at, nothing to grab.
//  - Walk up to the blackjack, roulette or poker chair: you sit down by yourself (same as PLAY).
//  - Walk up to the bar counter: the bar menu opens.
//  - A floating menu in front of you lists what you can do (the table's own buttons: BET, DEAL, HIT, SPIN...).
//    Right stick up/down (or arrows): choose.  A (or Enter): do it.  B (or Backspace): leave the table.
//    Roulette: on the "BET ON" line, stick left/right chooses the box; on the "CHIP" line, the chip value.
// The real buttons still work too. Works with a headset and in the desktop test mode.
public class TableMenu : MonoBehaviour
{
    public static bool Active { get; private set; }

    private const float SitDistance = 1.1f;    // head <-> chair: close enough to sit down with A
    private const float BarDistance = 1.7f;    // head <-> counter, to open the bar menu

    private class Entry
    {
        public string label;
        public System.Action action;
        public System.Action<int> left_right;   // optional: value changed with stick left/right
    }

    private ReadablePanel menuPanel, messagePanel;
    private int selected;
    private float stickCooldown;
    private bool lastA, lastB;
    private MonoBehaviour table;            // BlackjackTableGame, RouletteTableGame or PokerTableGame we sat at
    private Transform leftSeat;             // chair we just left: no auto-sit until we walk away
    private int spotIndex, chipType = 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        Spawn();
    }

    private static void OnLoaded(Scene s, LoadSceneMode m) => Spawn();

    private static void Spawn()
    {
        Active = false;
        chairCache.Clear();
        if (FindAnyObjectByType<BarInteractive>() == null && FindAnyObjectByType<BlackjackTableGame>() == null
            && FindAnyObjectByType<RouletteTableGame>() == null && FindAnyObjectByType<PokerTableGame>() == null) return;
        new GameObject("[TableMenu]").AddComponent<TableMenu>();
    }

    private void Awake()
    {
        // menu: right, a bit low; table messages: straight ahead, at eye height (letters ~3 cm at ~0.9 m)
        menuPanel = ReadablePanel.Create("TableMenu_Panel", 420f, 30f, new Vector3(0.3f, -0.18f, 0.75f), TextAlignmentOptions.Left);
        messagePanel = ReadablePanel.Create("TableMessage_Panel", 620f, 30f, new Vector3(-0.08f, 0.02f, 0.95f), TextAlignmentOptions.Center);
    }

    private void OnDestroy()
    {
        Active = false;
        if (menuPanel != null) Destroy(menuPanel.gameObject);
        if (messagePanel != null) Destroy(messagePanel.gameObject);
    }

    // ------------------------------------------------------------------ which menu?
    private void Update()
    {
        var head = VrComfort.Head();
        if (head == null) { Show(null, null); return; }

        // seated at a table: A = main action, stick down = STAND / SKIP, B = LEAVE. Bets: grab your chips.
        if (table != null)
        {
            if (!CasinoPlayer.Seated) table = null;
            else { SeatedControls(table); return; }
        }

        // near a table: "Press A to sit down"
        // (the nearest table wins: the blackjack and poker tables are close to each other)
        if (!CasinoPlayer.Seated)
        {
            MonoBehaviour best = null;
            Transform bestSeat = null;
            float bestD = SitDistance;
            foreach (var t in Tables())
            {
                var seat = SeatOf(t);
                if (seat == null) continue;
                float d = Flat(seat.position - head.position);
                foreach (var chair in ChairsOf(t)) d = Mathf.Min(d, Flat(chair - head.position));
                if (d < bestD) { bestD = d; best = t; bestSeat = seat; }
            }
            if (best != null) { NearTable(best, bestSeat, head); return; }
        }

        // bar
        var bar = FindAnyObjectByType<BarInteractive>();
        if (!CasinoPlayer.Seated && bar != null && bar.deliverySpot != null
            && Flat(bar.deliverySpot.position - head.position) < BarDistance)
        {
            Show("BAR", BarEntries(bar));
            return;
        }
        Show(null, null);
    }

    // ------------------------------------------------------------------ tables: buttons only, no menu
    private static readonly string[] MainPriority = { "DEAL", "SPIN", "NEXT", "PLAY", "OK" };
    private static readonly HashSet<string> NotMain = new HashSet<string> { "LEAVE", "RULES", "SKIP", "STAND", "HIT", "VIEW", "CLEAR", "CLEAR ALL", "CLEARALL", "FOLD" };

    private void NearTable(MonoBehaviour t, Transform seat, Transform head)
    {
        Active = true;
        menuPanel.Hide();
        HideTableScreen(null);
        ReadPad(out bool ok, out _, out _, out _);
        Vector3 fwd = Vector3.ProjectOnPlane(seat.forward, Vector3.up).normalized;
        if (fwd == Vector3.zero) fwd = Vector3.forward;
        Vector3 pos = seat.position + fwd * 0.9f + Vector3.up * 0.15f;   // fixed, above the table, in front of the seat
        messagePanel.ShowAt("<size=130%><color=#FFD24A>" + TableTitle(t) + "</color></size>\nPress <b>A</b> to sit down",
                            pos, Quaternion.LookRotation(pos - head.position, Vector3.up));
        if (ok)
        {
            bool pressed = PressSlot(t, "PLAY");
            if (pressed) table = t;
        }
    }

    private void SeatedControls(MonoBehaviour t)
    {
        Active = true;
        menuPanel.Hide();
        HideTableScreen(t);
        ReadPad(out bool ok, out bool back, out int dy, out _);

        var labels = new List<string>();
        foreach (var slot in SlotsOf(t) ?? new GameObject[0])
            if (slot != null && slot.activeInHierarchy) { string l = LabelOf(slot); if (!string.IsNullOrEmpty(l)) labels.Add(l); }
        string main = labels.Contains("SKIP")
            ? labels.FirstOrDefault(l => l != "SKIP")   // tutorial: A = the framed button, whatever it is (NEXT, BET, +25, OK, DEAL...)
            : MainPriority.FirstOrDefault(labels.Contains) ?? labels.FirstOrDefault(l => !NotMain.Contains(l) && !HiddenLabels.Contains(l));
        string alt = labels.Contains("STAND") ? "STAND" : labels.Contains("FOLD") ? "FOLD" : labels.Contains("SKIP") ? "SKIP" : null;
        // Y: HIT during a blackjack hand, otherwise CLEAR = take back all the chips you bet (both tables)
        string yAction = labels.Contains("HIT") ? "HIT" : labels.Contains("CLEAR") ? "CLEAR" : null;

        if (back) { if (!PressSlot(t, "LEAVE")) CasinoPlayer.Stand(SeatOf(t)); return; }
        if (ok && main != null) PressSlot(t, main);
        else if (padX && alt != null) PressSlot(t, alt);
        else if (padY && yAction != null) PressSlot(t, yAction);

        string hint = "<size=80%><color=#C8C8D8>" + (main != null ? "<b>A</b>: " + main + "    " : "")
                      + (yAction != null ? "<b>Y</b>: " + (yAction == "CLEAR" ? "TAKE BACK CHIPS" : yAction) + "    " : "") + (alt != null ? "<b>X</b>: " + alt + "    " : "") + "<b>B</b>: LEAVE"
                      + (t is BlackjackTableGame || t is RouletteTableGame ? "\nBet: <b>grab a chip</b> (TRIGGER), <b>aim</b> at the box with the ray, <b>release</b>" : "")
                      + (t is PokerTableGame pk && pk.IsBetting ? "\nAnte: <b>grab a chip</b> (TRIGGER), <b>aim</b> at the ANTE circle with the ray, <b>release</b>" : "")
                      + "</color></size>";
        ComputeAnchors(TableTitle(t));
        messagePanel.ShowAt("<size=130%><color=#FFD24A>" + TableTitle(t) + "</color></size>\n" + TableMessage(t) + "\n" + hint, msgPos, msgRot);
    }

    private bool padA, padB, padX, lastX, padY, lastY;
    private float padCooldown;
    private void ReadPad(out bool ok, out bool back, out int dy, out int dx)
    {
        ok = back = false; dy = dx = 0;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            ok = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
            back = kb.backspaceKey.wasPressedThisFrame;
            if (kb.downArrowKey.wasPressedThisFrame) dy = 1;
            if (kb.upArrowKey.wasPressedThisFrame) dy = -1;
        }
        padX = false; padY = false;
        var left = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand);
        if (left.isValid)
        {
            left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool x);   // X on the left controller
            left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool y);   // Y on the left controller
            padX = x && !lastX;
            padY = y && !lastY;
            lastX = x; lastY = y;
        }
        if (kb != null && kb.tabKey.wasPressedThisFrame) padX = true;   // keyboard: Tab = X
        if (kb != null && kb.hKey.wasPressedThisFrame) padY = true;     // keyboard: H = Y (HIT)
        var right = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (!right.isValid) return;
        right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool a);
        right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool b);
        if (a && !padA) ok = true;
        if (b && !padB) back = true;
        padA = a; padB = b;
        padCooldown -= Time.deltaTime;
        if (padCooldown <= 0f && right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 st) && Mathf.Abs(st.y) > 0.7f)
        { dy = st.y > 0f ? -1 : 1; padCooldown = 0.35f; }
    }

    private static readonly HashSet<string> HiddenLabels = new HashSet<string> { "BET", "+5", "+25", "+100", "ALL IN" };

    private static IEnumerable<MonoBehaviour> Tables()
    {
        foreach (var b in FindObjectsByType<BlackjackTableGame>(FindObjectsSortMode.None)) yield return b;
        foreach (var r in FindObjectsByType<RouletteTableGame>(FindObjectsSortMode.None)) yield return r;
        foreach (var p in FindObjectsByType<PokerTableGame>(FindObjectsSortMode.None)) yield return p;
    }

    // the chairs next to the player's seat (within 1.5 m of it): sitting on any of them starts the game.
    // Measured from the seat, not from the table object (the poker table object sits at the scene origin).
    private static readonly Dictionary<MonoBehaviour, List<Vector3>> chairCache = new Dictionary<MonoBehaviour, List<Vector3>>();
    private static readonly string[] ChairWords = { "chair", "chaise", "stool", "tabouret", "seat", "siege", "armchair" };

    private static List<Vector3> ChairsOf(MonoBehaviour t)
    {
        if (chairCache.TryGetValue(t, out var list) && list != null) return list;
        list = new List<Vector3>();
        var seatT = SeatOf(t);
        Vector3 c = seatT != null ? seatT.position : t.transform.position;
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            string n = r.name.ToLower();
            string p = r.transform.parent != null ? r.transform.parent.name.ToLower() : "";
            if (!ChairWords.Any(w => n.Contains(w) || p.Contains(w))) continue;
            if (r.GetComponentInParent<Animator>() != null) continue;   // not the characters
            Vector3 pos = r.bounds.center;
            if (Flat(pos - c) > 1.5f) continue;
            list.Add(pos);
        }
        chairCache[t] = list;
        return list;
    }

    private static Transform SeatOf(MonoBehaviour t) =>
        t is BlackjackTableGame b ? b.seatEyes : t is RouletteTableGame r ? r.seatEyes : t is PokerTableGame p ? p.seatEyes : null;

    private static GameObject[] SlotsOf(MonoBehaviour t) =>
        t is BlackjackTableGame b ? b.slots : t is RouletteTableGame r ? r.slots : t is PokerTableGame p ? p.slots : null;

    private static string TableTitle(MonoBehaviour t) => t is BlackjackTableGame ? "BLACKJACK" : t is PokerTableGame ? "POKER" : "ROULETTE";

    // ------------------------------------------------------------------ entries
    private List<Entry> TableEntries(MonoBehaviour t)
    {
        var list = new List<Entry>();
        // bets are made by grabbing real chips (roulette and blackjack): no bet-amount lines here
        var slots = SlotsOf(t);
        if (slots != null)
            foreach (var slot in slots)
            {
                if (slot == null || !slot.activeInHierarchy) continue;
                string label = LabelOf(slot);
                if (string.IsNullOrEmpty(label) || HiddenLabels.Contains(label)) continue;
                var go = slot;
                list.Add(new Entry { label = label, action = () => Press(go) });
            }
        return list;
    }

    private static List<Entry> BarEntries(BarInteractive bar)
    {
        var list = new List<Entry>
        {
            new Entry { label = "BEER", action = bar.OrderBeer },
            new Entry { label = "COCKTAIL", action = bar.OrderCocktail },
            new Entry { label = "DRINK (the glass on the counter)", action = bar.DrinkLastGlass },
        };
        if (CasinoBank.HasVipChip) list.Add(new Entry { label = "<color=#FFD24A>VIP SPECIAL (give your VIP chip)</color>", action = () => bar.GiveVipChip() });
        return list;
    }

    private static string LabelOf(GameObject slot)
    {
        var t = slot.GetComponentsInChildren<TMP_Text>(false).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.text));
        return t == null ? null : Regex.Replace(t.text, "<.*?>", "").Replace('\n', ' ').Trim();
    }

    // presses a table button by its label (same as a finger poke)
    private static bool PressSlot(MonoBehaviour t, string label)
    {
        var slots = SlotsOf(t);
        if (slots == null) return false;
        foreach (var s in slots)
            if (s != null && s.activeInHierarchy && LabelOf(s) == label) { Press(s); return true; }
        return false;
    }

    private static void Press(GameObject button)
    {
        var wrappers = button.GetComponentsInChildren<InteractableUnityEventWrapper>(true);
        var w = wrappers.FirstOrDefault(x => x.GetComponentInChildren<PokeInteractable>(true) != null || x.GetComponentInParent<PokeInteractable>(true) != null)
                ?? wrappers.FirstOrDefault();
        if (w == null) return;
        w.WhenSelect.Invoke();
        w.WhenUnselect.Invoke();
    }

    // ------------------------------------------------------------------ display + input
    private void Show(string title, List<Entry> entries)
    {
        Active = entries != null && entries.Count > 0;
        if (!Active) { menuPanel.Hide(); messagePanel.Hide(); HideTableScreen(null); return; }
        ComputeAnchors(title);
        if (table != null) { messagePanel.ShowAt("<size=130%><color=#FFD24A>" + title + "</color></size>\n" + TableMessage(table), msgPos, msgRot); HideTableScreen(table); }
        else { messagePanel.Hide(); HideTableScreen(null); }

        // input
        int dy = 0, dx = 0;
        bool ok = false, back = false;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            if (kb.upArrowKey.wasPressedThisFrame) dy = -1;
            if (kb.downArrowKey.wasPressedThisFrame) dy = 1;
            if (kb.leftArrowKey.wasPressedThisFrame) dx = -1;
            if (kb.rightArrowKey.wasPressedThisFrame) dx = 1;
            ok = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
            back = kb.backspaceKey.wasPressedThisFrame;
        }
        var right = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (right.isValid)
        {
            right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool a);
            right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool b);
            if (a && !lastA) ok = true;
            if (b && !lastB) back = true;
            lastA = a; lastB = b;
            stickCooldown -= Time.deltaTime;
            if (right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 st) && stickCooldown <= 0f)
            {
                if (Mathf.Abs(st.y) > 0.7f) { dy = st.y > 0f ? -1 : 1; stickCooldown = 0.28f; }
                else if (Mathf.Abs(st.x) > 0.7f) { dx = st.x > 0f ? 1 : -1; stickCooldown = 0.22f; }
            }
        }

        selected = Mathf.Clamp(selected + dy, 0, entries.Count - 1);
        if (dx != 0 && entries[selected].left_right != null) entries[selected].left_right(dx);
        if (ok) entries[selected].action?.Invoke();
        if (back && table != null)
        {
            if (!PressSlot(table, "LEAVE")) CasinoPlayer.Stand(SeatOf(table));
        }

        // text
        var sb = new StringBuilder();
        if (table == null) sb.Append("<size=120%><b><color=#FFD24A>").Append(title).Append("</color></b></size>\n");   // at a table the title is on the fixed panel
        for (int i = 0; i < entries.Count; i++)
        {
            bool sel = i == selected;
            sb.Append(sel ? "<color=#FFD24A>> " : "<color=#D8D8E0>   ")
              .Append(entries[i].label)
              .Append("</color>\n");
        }
        sb.Append("<size=65%><color=#C0C0D0>Stick: choose" + (entries.Any(e => e.left_right != null) ? " (left/right: change)" : "")
                  + "   A: OK" + (table != null ? "   B: leave" : "") + "</color></size>");
        if (table != null)
        {
            // the actions (RULES, LEAVE, DEAL...) follow the head, but never go under the table top
            menuPanel.MinY = TableTop(table) + 0.12f;
            menuPanel.Show(sb.ToString());
        }
        else menuPanel.ShowAt(sb.ToString(), menuPos, menuRot);
    }

    // ------------------------------------------------------------------ fixed places for the panels
    // Computed once when the menu opens (and again if the seat moves, e.g. roulette VIEW): the panels don't move with the head.
    private Vector3 msgPos, menuPos, anchorFrom;
    private Quaternion msgRot, menuRot;
    private string anchorFor;

    private void ComputeAnchors(string title)
    {
        Transform eyes = table != null && CasinoPlayer.SeatPose != null ? CasinoPlayer.SeatPose : VrComfort.Head();
        if (eyes == null) return;
        if (anchorFor == title && (eyes.position - anchorFrom).sqrMagnitude < 0.25f * 0.25f) return;
        anchorFor = title;
        anchorFrom = eyes.position;
        Vector3 fwd = Vector3.ProjectOnPlane(eyes.forward, Vector3.up).normalized;
        if (fwd == Vector3.zero) fwd = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        msgPos = eyes.position + fwd * 1.15f + Vector3.up * 0.1f;             // above the table, beyond the cards
        menuPos = eyes.position + fwd * 0.7f + right * 0.42f - Vector3.up * 0.2f;
        msgRot = Quaternion.LookRotation(msgPos - eyes.position, Vector3.up);
        menuRot = Quaternion.LookRotation(menuPos - eyes.position, Vector3.up);
    }

    // the table's own screen is replaced by the panel: hidden while seated (no double text)
    private MonoBehaviour hiddenTable;
    private void HideTableScreen(MonoBehaviour t)
    {
        if (t == hiddenTable) return;
        SetScreens(hiddenTable, true);
        SetScreens(t, false);
        hiddenTable = t;
    }

    private static void SetScreens(MonoBehaviour t, bool on)
    {
        if (t is BlackjackTableGame b) { if (b.screen) b.screen.enabled = on; if (b.screenMirror) b.screenMirror.enabled = on; }
        else if (t is RouletteTableGame r) { if (r.screen) r.screen.enabled = on; }
        else if (t is PokerTableGame p) { if (p.screen) p.screen.enabled = on; }
    }

    // the table's own screen text (and the totals for the blackjack), shown on a readable panel
    private static string TableMessage(MonoBehaviour t)
    {
        TextMeshPro screen = t is BlackjackTableGame b ? b.screen : t is RouletteTableGame r ? r.screen : t is PokerTableGame p ? p.screen : null;
        string msg = screen != null ? screen.text : "";
        return msg;
    }

    private static string Visible(TextMeshPro t) =>
        t != null && t.gameObject.activeInHierarchy && !string.IsNullOrWhiteSpace(t.text) ? t.text : null;

    private static float TableTop(MonoBehaviour t)
    {
        if (t is BlackjackTableGame b && b.betCircle != null) return b.betCircle.position.y;
        if (t is RouletteTableGame r && r.layout != null) return r.layout.position.y;
        if (t is PokerTableGame p && p.anteCircle != null) return p.anteCircle.position.y;
        return t.transform.position.y + 0.8f;
    }

    private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
}
