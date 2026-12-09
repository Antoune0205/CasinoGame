using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Controller menu for the table games and the bar: nothing to aim at, nothing to grab.
//  - Walk up to the blackjack or roulette chair: you sit down by yourself (same as PLAY).
//  - Walk up to the bar counter: the bar menu opens.
//  - A floating menu in front of you lists what you can do (the table's own buttons: BET, DEAL, HIT, SPIN...).
//    Right stick up/down (or arrows): choose.  A (or Enter): do it.  B (or Backspace): leave the table.
//    Roulette: on the "BET ON" line, stick left/right chooses the box; on the "CHIP" line, the chip value.
// The real buttons still work too. Works with a headset and in the desktop test mode.
public class TableMenu : MonoBehaviour
{
    public static bool Active { get; private set; }

    private const float SitDistance = 0.8f;    // head <-> chair, to sit down
    private const float BarDistance = 1.7f;    // head <-> counter, to open the bar menu

    private class Entry
    {
        public string label;
        public System.Action action;
        public System.Action<int> left_right;   // optional: value changed with stick left/right
    }

    private TextMeshPro text;
    private int selected;
    private float stickCooldown;
    private bool lastA, lastB;
    private MonoBehaviour table;            // BlackjackTableGame or RouletteTableGame we sat at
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
            && FindAnyObjectByType<RouletteTableGame>() == null) return;
        new GameObject("[TableMenu]").AddComponent<TableMenu>();
    }

    private void Awake()
    {
        text = new GameObject("TableMenu_Text").AddComponent<TextMeshPro>();
        text.transform.SetParent(transform, false);
        text.fontSize = 0.45f;
        text.alignment = TextAlignmentOptions.Left;
        text.color = Color.white;
        text.richText = true;
        text.outlineWidth = 0.2f;
        text.outlineColor = new Color32(0, 0, 0, 255);
        text.rectTransform.sizeDelta = new Vector2(0.75f, 0.6f);
        text.gameObject.SetActive(false);
    }

    private void OnDestroy() { Active = false; }

    // ------------------------------------------------------------------ which menu?
    private void Update()
    {
        var head = VrComfort.Head();
        if (head == null) { Show(null, null); return; }

        if (leftSeat != null && Flat(leftSeat.position - head.position) > 1.5f) leftSeat = null;

        // seated at a table we sat at: its menu, until we leave
        if (table != null)
        {
            if (!CasinoPlayer.Seated) { leftSeat = SeatOf(table); table = null; }
            else { Show(TableTitle(table), TableEntries(table)); return; }
        }

        // auto-sit when walking up to a free chair
        if (!CasinoPlayer.Seated)
        {
            foreach (var t in Tables())
            {
                var seat = SeatOf(t);
                if (seat == null || seat == leftSeat) continue;
                bool near = Flat(seat.position - head.position) < SitDistance;
                if (!near)
                    foreach (var chair in ChairsOf(t))
                        if (Flat(chair - head.position) < SitDistance) { near = true; break; }
                if (near && PressSlot(t, "PLAY")) { table = t; selected = 0; return; }
            }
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

    private static IEnumerable<MonoBehaviour> Tables()
    {
        foreach (var b in FindObjectsByType<BlackjackTableGame>(FindObjectsSortMode.None)) yield return b;
        foreach (var r in FindObjectsByType<RouletteTableGame>(FindObjectsSortMode.None)) yield return r;
    }

    // the chairs around a table (any chair within 2.3 m of it): sitting on any of them starts the game
    private static readonly Dictionary<MonoBehaviour, List<Vector3>> chairCache = new Dictionary<MonoBehaviour, List<Vector3>>();
    private static readonly string[] ChairWords = { "chair", "chaise", "stool", "tabouret", "seat", "siege", "armchair" };

    private static List<Vector3> ChairsOf(MonoBehaviour t)
    {
        if (chairCache.TryGetValue(t, out var list) && list != null) return list;
        list = new List<Vector3>();
        Vector3 c = t.transform.position;
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            string n = r.name.ToLower();
            string p = r.transform.parent != null ? r.transform.parent.name.ToLower() : "";
            if (!ChairWords.Any(w => n.Contains(w) || p.Contains(w))) continue;
            if (r.GetComponentInParent<Animator>() != null) continue;   // not the characters
            Vector3 pos = r.bounds.center;
            if (Flat(pos - c) > 2.3f) continue;
            list.Add(pos);
        }
        chairCache[t] = list;
        return list;
    }

    private static Transform SeatOf(MonoBehaviour t) =>
        t is BlackjackTableGame b ? b.seatEyes : t is RouletteTableGame r ? r.seatEyes : null;

    private static GameObject[] SlotsOf(MonoBehaviour t) =>
        t is BlackjackTableGame b ? b.slots : t is RouletteTableGame r ? r.slots : null;

    private static string TableTitle(MonoBehaviour t) => t is BlackjackTableGame ? "BLACKJACK" : "ROULETTE";

    // ------------------------------------------------------------------ entries
    private List<Entry> TableEntries(MonoBehaviour t)
    {
        var list = new List<Entry>();
        if (t is RouletteTableGame rou && rou.IsBetting)
        {
            var ids = rou.SpotIds.ToList();
            if (ids.Count > 0)
            {
                spotIndex = Mathf.Clamp(spotIndex, 0, ids.Count - 1);
                string id = ids[spotIndex];
                list.Add(new Entry
                {
                    label = "BET ON  < " + rou.SpotLabel(id) + " >" + (rou.BetOn(id) > 0 ? "  [" + rou.BetOn(id) + "]" : ""),
                    action = () => rou.BetChip(ids[spotIndex], chipType),
                    left_right = d => spotIndex = (spotIndex + d + ids.Count) % ids.Count,
                });
                list.Add(new Entry
                {
                    label = "CHIP  < " + CasinoBank.ChipValues[chipType] + " >",
                    action = () => rou.BetChip(ids[spotIndex], chipType),
                    left_right = d => chipType = Mathf.Clamp(chipType + d, 0, CasinoBank.ChipTypes - 1),
                });
            }
        }
        var slots = SlotsOf(t);
        if (slots != null)
            foreach (var slot in slots)
            {
                if (slot == null || !slot.activeInHierarchy) continue;
                string label = LabelOf(slot);
                if (string.IsNullOrEmpty(label)) continue;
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
        text.gameObject.SetActive(Active);
        if (!Active) return;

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
        sb.Append("<size=120%><b><color=#FFD24A>").Append(title).Append("</color></b></size>\n");
        for (int i = 0; i < entries.Count; i++)
        {
            bool sel = i == selected;
            sb.Append(sel ? "<mark=#FFD24A55><color=#FFFFFF><b>> " : "<mark=#00000088>   ")
              .Append(entries[i].label)
              .Append(sel ? " </b></color></mark>\n" : " </mark>\n");
        }
        sb.Append("<size=65%><color=#C0C0D0>Stick: choose" + (entries.Any(e => e.left_right != null) ? " (left/right: change)" : "")
                  + "   A: OK" + (table != null ? "   B: leave" : "") + "</color></size>");
        text.text = sb.ToString();

        // floating in front of the eyes, a bit low, turned towards them
        var head = VrComfort.Head();
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        if (fwd == Vector3.zero) fwd = Vector3.forward;
        Vector3 target = head.position + fwd * 0.75f - Vector3.up * 0.28f + Vector3.Cross(Vector3.up, fwd) * 0.18f;
        transform.position = Vector3.Lerp(transform.position, target, transform.position == Vector3.zero ? 1f : Time.deltaTime * 4f);
        transform.rotation = Quaternion.LookRotation(transform.position - head.position, Vector3.up);
    }

    private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
}
