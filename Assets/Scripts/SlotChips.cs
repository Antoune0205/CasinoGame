using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Oculus.Interaction;
using TMPro;
using UnityEngine;

// Real chips for the slot machines, used by the big slot screen (SlotScreen).
// While a machine is played, a small shelf floats under the big screen (inside the dark "full screen" sphere):
//  - on the left, the player's chips (CasinoBank) stacked by colour;
//  - on the right, the COIN SLOT: pick up a chip (VR hand/controller, or mouse in desktop mode) and drop it on the
//    slot: it goes in and its value is added to the bet. Grabbing a chip in a stack also takes the chips above it;
//  - at the right end, the LEVER: grab its red knob and pull it down towards you to spin (like a real one-armed
//    bandit). It springs back up when you let go;
//  - in the middle, the PAYOUT TRAY: a win rains real chips into it, scattered. The tray glows until you press it
//    (touch it with your hand / controller, or click it): then every chip flies back to its stack (EXIT too).
// SPIN pays the inserted chips to the house (CasinoBank.TakeChips); chips not spun are given back on EXIT.
public class SlotChips : MonoBehaviour
{
    [Tooltip("Grabbable chip (Assets/Casino/Prefabs/Chip.prefab). Empty: taken from a roulette/blackjack table.")]
    public GameObject chipPrefab;
    [Tooltip("Materials of the 1, 5, 10, 25 and 100 chips. Empty: taken from a roulette/blackjack table.")]
    public Material[] chipMaterials = new Material[5];

    public const int MaxBet = 500;

    private const float ChipDiameter = 0.055f, ChipThick = 0.007f;   // a bit bigger than the table chips: easier to grab
    private const int PerColumn = 15;              // chips per stack, then a new stack behind it (3 at most)
    private const float ColumnStep = 0.06f;
    private const float TypeStep = 0.065f;        // distance between the stacks of two colours
    private const float SlotReach = 0.08f;         // a chip dropped this close to the slot goes in
    private const float MaxDropHeight = 0.25f;

    // shelf layout, in the shelf's space (x to the player's right, z away from the player, y up; origin = shelf top)
    private static readonly Vector3 HomeAt = new Vector3(-0.215f, 0f, -0.04f);
    private static readonly Vector3 TrayAt = new Vector3(0.085f, 0f, -0.045f);
    private static readonly Vector2 TraySize = new Vector2(0.24f, 0.1f);   // x, z
    private static readonly Vector3 SlotAt = new Vector3(0.285f, 0.075f, 0f);   // the opening, on top of the slot box

    private class Chip
    {
        public GameObject go;
        public Rigidbody rb;
        public Grabbable grab;
        public Collider[] cols;
        public int type;                 // CasinoBank chip type (0 = 1, 1 = 5, 2 = 10, 3 = 25, 4 = 100)
        public string pile;              // "H<type>" = player's stack, "T<type>" = payout tray; null = in hand
        public bool held;
        public readonly List<Chip> riders = new List<Chip>();
        public Coroutine move;
        public int Value => CasinoBank.ChipValues[type];
    }

    private readonly List<Chip> chips = new List<Chip>();
    private readonly Dictionary<string, List<Chip>> piles = new Dictionary<string, List<Chip>>();
    private readonly List<int> inserted = new List<int>();   // types of the chips in the slot, in order
    private Transform shelf, screen;
    private TextMeshPro slotLabel;
    private Transform slotArrow;
    private MeshRenderer trayRend;
    private Color trayGold;
    private Transform trayFrame;
    private TextMeshPro trayLabel;
    private MaterialPropertyBlock trayMpb;

    // lever (shelf's space): pivot on a small base, the arm leans back a little at rest, pulled towards the player
    private static readonly Vector3 LeverPivot = new Vector3(0.425f, 0.035f, 0.03f);
    private const float LeverLength = 0.17f, LeverRest = -12f, LeverMax = 80f, LeverFire = 45f, LeverRearm = 15f;
    private Transform leverArm, knob;
    private Rigidbody knobRb;
    private Grabbable knobGrab;
    private float leverAngle = LeverRest;
    private bool leverHeld, leverFired;
    private float leverGrabTime;
    private Coroutine leverBack;
    private bool open, homeDirty;
    private AudioSource audioSrc;
    private AudioClip clickClip;

    // called when the bet changes (the screen refreshes its texts)
    public Action Changed;
    // the screen says when chips may go in (not during a spin)
    public Func<bool> CanInsert = () => true;
    // the lever was pulled all the way down (the screen spins)
    public Action Pulled;

    public int Bet => inserted.Sum(t => CasinoBank.ChipValues[t]);
    public int ChipsOnShelf => Enumerable.Range(0, CasinoBank.ChipTypes).Sum(t => Pile(HomeKey(t)).Count * CasinoBank.ChipValues[t]);

    private static string HomeKey(int t) => "H" + t;
    private static string TrayKey(int t) => "T" + t;
    private static bool IsHome(string k) => k != null && k[0] == 'H';

    private List<Chip> Pile(string key)
    {
        if (!piles.TryGetValue(key, out var p)) piles[key] = p = new List<Chip>();
        return p;
    }

    // ================================================================ set-up

    private void Awake()
    {
        audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.spatialBlend = 0.5f;
        clickClip = MakeChipSound();
        CasinoBank.Changed += OnBankChanged;
    }

    private void OnDestroy() { CasinoBank.Changed -= OnBankChanged; }
    private void OnBankChanged() { homeDirty = true; }

    // Prefab and materials: the ones given to the roulette or blackjack table, if not set here.
    private void FindAssets()
    {
        bool needMats = chipMaterials == null || chipMaterials.Length < 5 || chipMaterials.Any(m => m == null);
        if (chipPrefab != null && !needMats) return;
        var bj = FindAnyObjectByType<BlackjackTableGame>(FindObjectsInactive.Include);
        var rt = FindAnyObjectByType<RouletteTableGame>(FindObjectsInactive.Include);
        if (chipPrefab == null) chipPrefab = bj != null && bj.chipPrefab != null ? bj.chipPrefab : (rt != null ? rt.chipPrefab : null);
#if UNITY_EDITOR
        if (chipPrefab == null) chipPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Casino/Prefabs/Chip.prefab");
#endif
        if (needMats)
        {
            Material[] four = bj != null ? bj.chipMaterials : (rt != null ? rt.chipMaterials : null);   // 5, 10, 25, 100
            Material white = bj != null && bj.whiteChipMaterial != null ? bj.whiteChipMaterial : (rt != null ? rt.whiteChipMaterial : null);
            if (chipMaterials == null || chipMaterials.Length < 5) chipMaterials = new Material[5];
            if (chipMaterials[0] == null) chipMaterials[0] = white;
            for (int t = 1; t < 5; t++)
                if (chipMaterials[t] == null && four != null && four.Length >= t) chipMaterials[t] = four[t - 1];
        }
    }

    private void BuildShelf()
    {
        shelf = new GameObject("Slot_Chip_Shelf").transform;
        Material dark = chipMaterials[4];
        Material gold = Tinted(chipMaterials[1] != null ? chipMaterials[1] : dark, new Color(0.95f, 0.72f, 0.2f), "Slot_Gold");
        Material hole = Tinted(dark, new Color(0.01f, 0.01f, 0.01f), "Slot_Hole");

        Box(shelf, "Shelf", new Vector3(0.05f, -0.01f, 0f), new Vector3(0.92f, 0.02f, 0.26f), dark, true);   // from x -0.41 (left of the stacks) to 0.51 (right of the lever)
        var tray = Box(shelf, "Tray", new Vector3(TrayAt.x, 0.003f, TrayAt.z), new Vector3(TraySize.x, 0.006f, TraySize.y), gold, true);
        trayRend = tray.GetComponent<MeshRenderer>();
        trayGold = gold != null ? gold.color : Color.yellow;
        // pressing the tray: a click in desktop mode (CasinoButton, like the other buttons) or a hand touching it (Update)
        var button = tray.AddComponent<CasinoButton>();
        button.onPressed = new UnityEngine.Events.UnityEvent();
        button.onPressed.AddListener(CollectTray);
        // glowing frame around the tray while it holds winnings
        trayFrame = new GameObject("Tray_Glow").transform;
        trayFrame.SetParent(shelf, false);
        trayFrame.localPosition = new Vector3(TrayAt.x, 0.008f, TrayAt.z);
        var glow = Tinted(gold, new Color(1f, 0.9f, 0.3f), "Tray_Glow");
        if (glow != null && glow.HasProperty("_EmissionColor")) { glow.EnableKeyword("_EMISSION"); glow.SetColor("_EmissionColor", new Color(1f, 0.75f, 0.2f) * 2f); }
        float fw = TraySize.x + 0.012f, fd = TraySize.y + 0.012f;
        Box(trayFrame, "Back", new Vector3(0f, 0f, fd / 2f), new Vector3(fw + 0.006f, 0.006f, 0.006f), glow, false);
        Box(trayFrame, "Front", new Vector3(0f, 0f, -fd / 2f), new Vector3(fw + 0.006f, 0.006f, 0.006f), glow, false);
        Box(trayFrame, "Left", new Vector3(-fw / 2f, 0f, 0f), new Vector3(0.006f, 0.006f, fd), glow, false);
        Box(trayFrame, "Right", new Vector3(fw / 2f, 0f, 0f), new Vector3(0.006f, 0.006f, fd), glow, false);
        trayFrame.gameObject.SetActive(false);

        // coin slot: a box with a gold top; the opening runs left-right, so a chip goes in standing up, facing you
        float top = SlotAt.y;
        Box(shelf, "Coin_Slot", new Vector3(SlotAt.x, (top - 0.004f) / 2f, SlotAt.z), new Vector3(0.12f, top - 0.004f, 0.09f), dark, true);
        Box(shelf, "Coin_Slot_Top", new Vector3(SlotAt.x, top - 0.002f, SlotAt.z), new Vector3(0.12f, 0.004f, 0.09f), gold, false);
        Box(shelf, "Coin_Slot_Opening", new Vector3(SlotAt.x, top + 0.0005f, SlotAt.z), new Vector3(0.07f, 0.002f, 0.014f), hole, false);
        Box(shelf, "Opening_Rim_Back", new Vector3(SlotAt.x, top + 0.002f, SlotAt.z + 0.01f), new Vector3(0.08f, 0.004f, 0.004f), dark, false);
        Box(shelf, "Opening_Rim_Front", new Vector3(SlotAt.x, top + 0.002f, SlotAt.z - 0.01f), new Vector3(0.08f, 0.004f, 0.004f), dark, false);
        Box(shelf, "Opening_Rim_Left", new Vector3(SlotAt.x - 0.038f, top + 0.002f, SlotAt.z), new Vector3(0.004f, 0.004f, 0.024f), dark, false);
        Box(shelf, "Opening_Rim_Right", new Vector3(SlotAt.x + 0.038f, top + 0.002f, SlotAt.z), new Vector3(0.004f, 0.004f, 0.024f), dark, false);

        // gold arrow pointing down at the opening (it bobs)
        slotArrow = new GameObject("Slot_Arrow").transform;
        slotArrow.SetParent(shelf, false);
        slotArrow.localPosition = new Vector3(SlotAt.x, top + 0.06f, SlotAt.z);
        Box(slotArrow, "Left", new Vector3(-0.011f, 0.011f, 0f), new Vector3(0.006f, 0.032f, 0.006f), gold, false).transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        Box(slotArrow, "Right", new Vector3(0.011f, 0.011f, 0f), new Vector3(0.006f, 0.032f, 0.006f), gold, false).transform.localRotation = Quaternion.Euler(0f, 0f, -45f);

        slotLabel = Label("Slot_Label", "BET\n0", new Vector3(SlotAt.x, top + 0.14f, SlotAt.z), 0.36f);
        slotLabel.transform.localRotation = Quaternion.Euler(15f, 0f, 0f);
        var front = Label("Slot_Front_Label", "INSERT\nCHIP", new Vector3(SlotAt.x, (top - 0.004f) / 2f, SlotAt.z - 0.046f), 0.18f);
        front.transform.localRotation = Quaternion.identity;   // printed on the front of the box
        front.rectTransform.sizeDelta = new Vector2(0.115f, 0.065f);
        trayLabel = Label("Tray_Label", "WINNINGS", new Vector3(TrayAt.x, 0.025f, -0.115f), 0.26f);
        Label("Chips_Label", "YOUR CHIPS", new Vector3(HomeAt.x, 0.025f, -0.115f), 0.26f);
        BuildLever(dark, gold);
        shelf.gameObject.SetActive(false);
    }

    private void BuildLever(Material dark, Material gold)
    {
        Box(shelf, "Lever_Base", new Vector3(LeverPivot.x, LeverPivot.y / 2f, LeverPivot.z), new Vector3(0.05f, LeverPivot.y, 0.07f), dark, false);
        var hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        hub.name = "Lever_Hub";
        Destroy(hub.GetComponent<Collider>());
        hub.transform.SetParent(shelf, false);
        hub.transform.localPosition = LeverPivot;
        hub.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        hub.transform.localScale = new Vector3(0.03f, 0.03f, 0.03f);
        if (gold != null) hub.GetComponent<MeshRenderer>().sharedMaterial = gold;

        leverArm = new GameObject("Lever_Arm").transform;
        leverArm.SetParent(shelf, false);
        leverArm.localPosition = LeverPivot;
        var rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        rod.name = "Rod";
        Destroy(rod.GetComponent<Collider>());
        rod.transform.SetParent(leverArm, false);
        rod.transform.localPosition = new Vector3(0f, LeverLength / 2f, 0f);
        rod.transform.localScale = new Vector3(0.012f, LeverLength / 2f, 0.012f);
        var chrome = Tinted(gold, new Color(0.8f, 0.8f, 0.85f), "Lever_Chrome");
        if (chrome != null) rod.GetComponent<MeshRenderer>().sharedMaterial = chrome;

        // the knob: grabbable like the chips (VR hand / controller, or mouse in desktop mode)
        GameObject k;
        if (chipPrefab != null)
        {
            k = Instantiate(chipPrefab, shelf);
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var mf = k.GetComponent<MeshFilter>();
            if (mf != null) mf.sharedMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            foreach (var col in k.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var label in k.GetComponentsInChildren<TMP_Text>(true)) label.gameObject.SetActive(false);
        }
        else
        {
            k = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(k.GetComponent<Collider>());
            k.transform.SetParent(shelf, false);
            k.AddComponent<Rigidbody>();
        }
        k.name = "Lever_Knob";
        k.AddComponent<SphereCollider>();
        k.transform.localScale = Vector3.one * 0.04f;
        var red = Tinted(chipMaterials[1] != null ? chipMaterials[1] : dark, new Color(0.85f, 0.05f, 0.05f), "Lever_Red");
        if (red != null) k.GetComponent<MeshRenderer>().sharedMaterial = red;
        knob = k.transform;
        knobRb = k.GetComponent<Rigidbody>();
        knobRb.isKinematic = true;
        knobRb.useGravity = false;
        knobRb.interpolation = RigidbodyInterpolation.None;
        knobGrab = k.GetComponent<Grabbable>();
        SetLever(LeverRest);
    }

    // arm at "angle" degrees from vertical towards the player; the knob sits at its tip
    private void SetLever(float angle)
    {
        leverAngle = angle;
        leverArm.localRotation = Quaternion.Euler(-angle, 0f, 0f);
        knob.SetPositionAndRotation(leverArm.TransformPoint(Vector3.up * LeverLength), shelf.rotation);
    }

    private bool KnobHeld()
    {
        return knobGrab != null && knobGrab.SelectingPointsCount > 0;   // VR hand or controller
    }

    // Called every frame after the hand / mouse moved the knob: the arm follows it (around its pivot, within its
    // range) and the knob is put back at the tip of the arm. Pulled far enough = SPIN, once per pull.
    private void UpdateLever()
    {
        if (knob == null) return;
        bool mouse = MouseHoldsKnob();
        bool held = mouse || KnobHeld();
        if (held)
        {
            if (!leverHeld)
            {
                leverHeld = true; leverFired = false; leverGrabTime = Time.time;
                if (leverBack != null) { StopCoroutine(leverBack); leverBack = null; }
                Click();
            }
            // VR: where the hand put the knob. Mouse: where the cursor ray meets the lever's plane (precise, unlike
            // the desktop carry which floats objects over the surface under the cursor).
            Vector3 p = knob.position;
            if (mouse && MouseOnLeverPlane(out Vector3 m)) p = m;
            Vector3 d = shelf.InverseTransformPoint(p) - LeverPivot;
            float a = Mathf.Atan2(-d.z, Mathf.Max(d.y, -0.05f)) * Mathf.Rad2Deg;
            SetLever(Mathf.Clamp(a, LeverRest, LeverMax));
            if (!leverFired && leverAngle >= LeverFire) { leverFired = true; Click(); Pulled?.Invoke(); }
            else if (leverFired && leverAngle <= LeverRearm) leverFired = false;   // pushed back up: can pull again
        }
        else
        {
            if (!knobRb.isKinematic) { knobRb.linearVelocity = Vector3.zero; knobRb.isKinematic = true; }   // the mouse drop "throws" it
            if (leverHeld)
            {
                leverHeld = false;
                // a quick click on the knob (desktop) without pulling it: the lever pulls itself
                bool click = !leverFired && Time.time - leverGrabTime < 0.35f;
                leverBack = StartCoroutine(click ? AutoPull() : LeverSpringBack());
            }
            else if (leverBack == null) SetLever(leverAngle);   // keep the knob on the arm (the shelf may move)
        }
    }

    private static bool MouseHoldsKnob(Rigidbody rb)
    {
#if UNITY_EDITOR
        return DesktopTestController.Held != null && DesktopTestController.Held == rb;
#else
        return false;
#endif
    }

    private bool MouseHoldsKnob() => MouseHoldsKnob(knobRb);

    private bool MouseOnLeverPlane(out Vector3 point)
    {
        point = default;
        var cam = Camera.main;
        var ms = UnityEngine.InputSystem.Mouse.current;
        if (cam == null) return false;
        Vector2 aim = Cursor.lockState == CursorLockMode.Locked || ms == null
            ? new Vector2(Screen.width / 2f, Screen.height / 2f) : ms.position.ReadValue();
        Ray ray = cam.ScreenPointToRay(aim);
        var plane = new Plane(shelf.right, shelf.TransformPoint(LeverPivot));
        if (!plane.Raycast(ray, out float dist)) return false;
        point = ray.GetPoint(dist);
        return true;
    }

    // the lever goes all the way down by itself, spins, and comes back up
    private IEnumerator AutoPull()
    {
        float from = leverAngle;
        yield return Tween(0.18f, e => SetLever(Mathf.Lerp(from, LeverMax, e)));
        Click();
        Pulled?.Invoke();
        yield return Tween(0.4f, e => SetLever(Mathf.Lerp(LeverMax, LeverRest, e)));
        leverBack = null;
    }

    private IEnumerator LeverSpringBack()
    {
        float from = leverAngle;
        yield return Tween(0.35f, e => SetLever(Mathf.Lerp(from, LeverRest, e)));
        leverBack = null;
    }

    // copy of a material in another colour (same shader, so it also works in a build)
    private static Material Tinted(Material src, Color c, string name)
    {
        if (src == null) return null;
        var m = new Material(src) { name = name };
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
        return m;
    }

    private GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m, bool collider)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        if (m != null) go.GetComponent<MeshRenderer>().sharedMaterial = m;
        if (!collider) Destroy(go.GetComponent<Collider>());
        return go;
    }

    private TextMeshPro Label(string name, string text, Vector3 pos, float size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(shelf, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(40f, 0f, 0f);   // tilted towards the player's eyes
        var t = go.AddComponent<TextMeshPro>();
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = new Color(1f, 0.85f, 0.3f);
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.rectTransform.sizeDelta = new Vector2(0.3f, 0.09f);
        return t;
    }

    // ================================================================ open / close (called by SlotScreen)

    public void Open(Transform screenRoot)
    {
        FindAssets();
        if (shelf == null) BuildShelf();
        screen = screenRoot;
        open = true;
        inserted.Clear();
        PlaceShelf();
        shelf.gameObject.SetActive(true);
        homeDirty = true;
        RefreshSlotLabel();
        Debug.Log("[Casino] Slot chips: shelf at " + shelf.position.ToString("F2") + ", " + CasinoBank.Credits + " $ of chips ("
                  + string.Join(" ", Enumerable.Range(0, CasinoBank.ChipTypes).Select(t => CasinoBank.ChipCount(t) + "x" + CasinoBank.ChipValues[t]))
                  + "), chip prefab " + (chipPrefab != null ? chipPrefab.name : "MISSING"));
    }

    // EXIT: the chips not spun come back (they were never taken from the bank), every chip object goes away.
    public void Close()
    {
        open = false;
        inserted.Clear();
        foreach (var c in chips.ToList()) DestroyChip(c);
        SetTrayHighlight(false);
        foreach (var p in piles.Values) p.Clear();
        if (shelf != null) shelf.gameObject.SetActive(false);
        Changed?.Invoke();
    }

    // Shelf under the big screen, level (the screen itself is tilted towards the eyes), between the screen and the player.
    private void PlaceShelf()
    {
        if (screen == null || shelf == null) return;
        Vector3 fwd = Vector3.ProjectOnPlane(screen.forward, Vector3.up);
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 pos = screen.position + Vector3.up * -0.40f - fwd * 0.16f;
        Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);
        if ((shelf.position - pos).sqrMagnitude > 1e-6f || Quaternion.Angle(shelf.rotation, rot) > 0.1f)
        {
            shelf.SetPositionAndRotation(pos, rot);
            foreach (var key in piles.Keys.ToList()) LayoutPile(key);
        }
    }

    // ================================================================ bet (called by SlotScreen)

    // SPIN: the inserted chips are paid to the house. False if there is no bet (or the chips are gone).
    public bool Commit(out int bet)
    {
        bet = Bet;
        if (bet <= 0) return false;
        var counts = new int[CasinoBank.ChipTypes];
        foreach (int t in inserted) counts[t]++;
        if (!CasinoBank.TakeChips(counts)) { inserted.Clear(); homeDirty = true; Changed?.Invoke(); return false; }
        inserted.Clear();
        RefreshSlotLabel();
        Changed?.Invoke();
        return true;
    }

    // A win: CasinoBank has already paid "amount" (largest chips first); the same chips rain into the tray, a bit
    // messy (scattered, tilted, small heaps), one after the other.
    public void DropWinnings(int amount)
    {
        if (!open) return;
        int left = amount, n = 0;
        var landed = new List<Vector3>();   // where the chips already dropped land (tray's space)
        for (int t = CasinoBank.ChipTypes - 1; t >= 0 && left > 0; t--)
        {
            while (left >= CasinoBank.ChipValues[t])
            {
                left -= CasinoBank.ChipValues[t];
                // landing spot: anywhere in the tray, on top of the chips already there
                Vector3 spot = new Vector3(UnityEngine.Random.Range(-TraySize.x / 2f + ChipDiameter * 0.55f, TraySize.x / 2f - ChipDiameter * 0.55f), 0f,
                                           UnityEngine.Random.Range(-TraySize.y / 2f + ChipDiameter * 0.55f, TraySize.y / 2f - ChipDiameter * 0.55f));
                int below = landed.Count(q => new Vector2(q.x - spot.x, q.z - spot.z).magnitude < ChipDiameter * 0.8f);
                spot.y = 0.006f + ChipThick * (below + 0.5f) + below * 0.0015f;   // heaps are not neat
                landed.Add(spot);
                Vector3 local = TrayAt + spot;
                Quaternion rot = shelf.rotation * Quaternion.Euler(UnityEngine.Random.Range(-14f, 14f) * Mathf.Min(1, below),
                                                                  UnityEngine.Random.Range(0f, 360f),
                                                                  UnityEngine.Random.Range(-14f, 14f) * Mathf.Min(1, below));

                var tray = Pile(TrayKey(t));
                Vector3 start = shelf.TransformPoint(local + new Vector3(UnityEngine.Random.Range(-0.03f, 0.03f), 0.22f + UnityEngine.Random.Range(0f, 0.06f), 0.04f));
                var c = SpawnChip(t, start);
                c.go.transform.rotation = UnityEngine.Random.rotation;
                c.pile = TrayKey(t);
                SetCollidable(c, false);                     // tray chips are not grabbed one by one: press the tray
                if (c.grab != null) c.grab.enabled = false;
                tray.Add(c);
                c.move = StartCoroutine(Fall(c, local, rot, n * UnityEngine.Random.Range(0.05f, 0.09f)));
                n++;
            }
        }
        SetTrayHighlight(true);
    }

    // falls (accelerating, tumbling), bounces once, settles
    private IEnumerator Fall(Chip c, Vector3 local, Quaternion rot, float delay)
    {
        Transform t = c.go.transform;
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (t == null) yield break;
        Vector3 from = shelf.InverseTransformPoint(t.position);
        Quaternion r0 = t.rotation;
        Vector3 spin = UnityEngine.Random.onUnitSphere * 720f;
        float dur = 0.32f;
        for (float e = 0f; e < 1f; e += Time.deltaTime / dur)
        {
            if (t == null) yield break;
            float k = e * e;   // gravity
            t.SetPositionAndRotation(shelf.TransformPoint(Vector3.Lerp(from, local, k)), Quaternion.Euler(spin * e) * r0);
            yield return null;
        }
        if (t == null) yield break;
        Click();
        float hop = UnityEngine.Random.Range(0.008f, 0.02f);
        Quaternion tilt = rot * Quaternion.Euler(UnityEngine.Random.Range(-25f, 25f), 0f, UnityEngine.Random.Range(-25f, 25f));
        yield return Tween(0.16f, e =>
        {
            if (t == null) return;
            t.SetPositionAndRotation(shelf.TransformPoint(local + Vector3.up * (Mathf.Sin(e * Mathf.PI) * hop)), Quaternion.Slerp(tilt, rot, e));
        });
        c.move = null;
    }

    // Tray pressed: every chip in it flies back to its stack.
    public void CollectTray()
    {
        if (!open) return;
        var touched = new HashSet<string>();
        for (int t = 0; t < CasinoBank.ChipTypes; t++)
        {
            var tray = Pile(TrayKey(t));
            foreach (var c in tray)
            {
                if (c.move != null) { StopCoroutine(c.move); c.move = null; }
                c.pile = HomeKey(t);
                SetCollidable(c, true);
                if (c.grab != null) c.grab.enabled = true;
                Pile(c.pile).Add(c);
                touched.Add(c.pile);
            }
            tray.Clear();
        }
        SetTrayHighlight(false);
        if (touched.Count == 0) return;
        foreach (var k in touched) LayoutPile(k, 0.45f);
        Click();
        Changed?.Invoke();
    }

    private bool TrayHasChips() => Enumerable.Range(0, CasinoBank.ChipTypes).Any(t => Pile(TrayKey(t)).Count > 0);

    private void SetTrayHighlight(bool on)
    {
        if (trayFrame != null) trayFrame.gameObject.SetActive(on);
        if (trayLabel != null) trayLabel.text = on ? "<color=#FFFFFF>TAP TO\nCOLLECT</color>" : "WINNINGS";
        if (!on && trayRend != null) trayRend.SetPropertyBlock(null);
        if (trayFrame != null) trayFrame.localScale = Vector3.one;
    }

    // glow + pulse of the tray while it holds winnings; a hand or controller touching it presses it
    private void UpdateTray()
    {
        if (trayFrame == null || !trayFrame.gameObject.activeSelf) return;
        float p = 0.5f + 0.5f * Mathf.Sin(Time.time * 7f);
        trayFrame.localScale = new Vector3(1f + 0.04f * p, 1f, 1f + 0.08f * p);
        if (trayRend != null)
        {
            if (trayMpb == null) trayMpb = new MaterialPropertyBlock();
            Color c = Color.Lerp(trayGold, new Color(1f, 1f, 0.75f), p);
            trayMpb.SetColor("_BaseColor", c);
            trayMpb.SetColor("_Color", c);
            trayRend.SetPropertyBlock(trayMpb);
        }
        if (trayLabel != null) trayLabel.transform.localScale = Vector3.one * (1f + 0.08f * p);
        if (HandTouchesTray()) CollectTray();
    }

    private static OVRCameraRig rig;

    private bool HandTouchesTray()
    {
        if (rig == null) rig = FindAnyObjectByType<OVRCameraRig>();
        if (rig == null) return false;
        foreach (var hand in new[] { rig.leftHandAnchor, rig.rightHandAnchor })
        {
            if (hand == null || !hand.gameObject.activeInHierarchy) continue;
            Vector3 l = shelf.InverseTransformPoint(hand.position) - TrayAt;
            if (Mathf.Abs(l.x) < TraySize.x / 2f + 0.03f && Mathf.Abs(l.z) < TraySize.y / 2f + 0.03f && l.y > -0.03f && l.y < 0.07f)
                return true;
        }
        return false;
    }

    // ================================================================ chips

    private Vector3 Slot(string key, int index)
    {
        int t = key[1] - '0';
        if (IsHome(key))
        {
            int col = Mathf.Min(index / PerColumn, 2), row = index - col * PerColumn;
            return shelf.TransformPoint(HomeAt + new Vector3((t - 2) * TypeStep, ChipThick * (row + 0.5f), col * ColumnStep));
        }
        return shelf.TransformPoint(TrayAt + new Vector3((t - 2) * 0.045f, ChipThick * (index + 0.5f), 0f));
    }

    private Chip SpawnChip(int type, Vector3 pos)
    {
        GameObject go;
        if (chipPrefab != null) go = Instantiate(chipPrefab, pos, shelf.rotation, shelf);
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);   // no prefab: works with the mouse, not with VR hands
            go.transform.SetParent(shelf, false);
            go.transform.SetPositionAndRotation(pos, shelf.rotation);
            go.AddComponent<Rigidbody>();
        }
        go.name = "Chip_" + CasinoBank.ChipValues[type];
        go.transform.localScale = new Vector3(ChipDiameter, ChipThick / 2f, ChipDiameter);   // Unity cylinder is 2 units high
        var rend = go.GetComponent<MeshRenderer>();
        if (rend != null && chipMaterials[type] != null) rend.sharedMaterial = chipMaterials[type];
        foreach (var label in go.GetComponentsInChildren<TMP_Text>(true))
        {
            label.text = CasinoBank.ChipValues[type].ToString();
            label.color = type == 0 ? new Color(0.1f, 0.1f, 0.1f) : Color.white;
        }
        var c = new Chip
        {
            go = go,
            rb = go.GetComponent<Rigidbody>(),
            grab = go.GetComponent<Grabbable>(),
            cols = go.GetComponentsInChildren<Collider>(true),
            type = type,
        };
        c.rb.isKinematic = true;
        c.rb.interpolation = RigidbodyInterpolation.None;
        chips.Add(c);
        return c;
    }

    private void DestroyChip(Chip c)
    {
        chips.Remove(c);
        if (c.pile != null && piles.TryGetValue(c.pile, out var p)) p.Remove(c);
        if (c.go != null) Destroy(c.go);
    }

    // The stacks always show the player's chips minus the ones in the slot and in the tray.
    private void SyncHome()
    {
        homeDirty = false;
        if (!open) return;
        for (int t = 0; t < CasinoBank.ChipTypes; t++)
        {
            var home = Pile(HomeKey(t));
            int elsewhere = inserted.Count(x => x == t) + Pile(TrayKey(t)).Count + chips.Count(x => x.type == t && x.pile == null);
            int want = Mathf.Max(0, CasinoBank.ChipCount(t) - elsewhere);
            while (home.Count > want) DestroyChip(home[home.Count - 1]);
            while (home.Count < want)
            {
                var c = SpawnChip(t, Slot(HomeKey(t), home.Count) + Vector3.up * 0.05f);
                c.pile = HomeKey(t);
                home.Add(c);
            }
            LayoutPile(HomeKey(t));
        }
        Changed?.Invoke();
    }

    private bool IsHeld(Chip c)
    {
        if (c.grab != null && c.grab.SelectingPointsCount > 0) return true;   // VR hand or controller
#if UNITY_EDITOR
        if (DesktopTestController.Held != null && DesktopTestController.Held == c.rb) return true;   // mouse (desktop mode)
#endif
        return false;
    }

    private void Update()
    {
        if (!open) return;
        PlaceShelf();   // the screen moves to the real head height in VR
        if (slotArrow != null) slotArrow.localPosition = new Vector3(SlotAt.x, SlotAt.y + 0.055f + 0.01f * Mathf.Sin(Time.time * 5f), SlotAt.z);
        if (homeDirty && !chips.Any(x => x.held)) SyncHome();
        foreach (var c in chips.ToList())
        {
            if (c.go == null) { chips.Remove(c); continue; }
            bool h = IsHeld(c);
            if (h && !c.held) PickUp(c);
            else if (!h && c.held) Release(c);
        }
    }

    private void LateUpdate()
    {
        if (open) { UpdateLever(); UpdateTray(); }

        // chips carried on top of a held chip follow it
        foreach (var c in chips)
        {
            if (!c.held || c.go == null) continue;
            Transform h = c.go.transform;
            for (int k = 0; k < c.riders.Count; k++)
                if (c.riders[k].go != null)
                    c.riders[k].go.transform.SetPositionAndRotation(h.position + h.up * (ChipThick * (k + 1)), h.rotation);
        }
    }

    // A chip is picked up: it leaves its stack, the chips above it (same stack) come along.
    private void PickUp(Chip c)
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
                int end = IsHome(from) && i < 2 * PerColumn ? Mathf.Min(pile.Count, (i / PerColumn + 1) * PerColumn) : pile.Count;
                for (int k = i + 1; k < end; k++) c.riders.Add(pile[k]);
                pile.RemoveRange(i, end - i);
            }
            LayoutPile(from);
        }
        c.pile = null;
        foreach (var r in c.riders)
        {
            if (r.move != null) { StopCoroutine(r.move); r.move = null; }
            r.pile = null;
            SetCollidable(r, false);
        }
        Click();
    }

    // A chip is released: into the slot if it is dropped on it, otherwise back on the player's stacks.
    private void Release(Chip c)
    {
        c.held = false;
        var group = new List<Chip> { c };
        group.AddRange(c.riders);
        c.riders.Clear();
        foreach (var g in group) SetCollidable(g, true);

        if (OnSlot(c.go.transform.position) && CanInsert() && Bet + group.Sum(g => g.Value) <= MaxBet)
        {
            Insert(group);
            return;
        }
        var touched = new HashSet<string>();
        foreach (var g in group) { g.pile = HomeKey(g.type); Pile(g.pile).Add(g); touched.Add(g.pile); }
        foreach (var k in touched) LayoutPile(k);
        if (OnSlot(c.go.transform.position)) Flash(Bet + group.Sum(g => g.Value) > MaxBet ? "MAX BET\n" + MaxBet : "WAIT...");
    }

    private bool OnSlot(Vector3 p)
    {
        if (shelf == null) return false;
        Vector3 top = shelf.TransformPoint(SlotAt);
        float h = Vector3.Dot(p - top, Vector3.up);
        return h > -0.06f && h < MaxDropHeight && Vector3.ProjectOnPlane(p - top, Vector3.up).magnitude < SlotReach;
    }

    // The chips slide into the slot and disappear; their value is added to the bet.
    private void Insert(List<Chip> group)
    {
        Vector3 top = shelf.TransformPoint(SlotAt);
        for (int i = 0; i < group.Count; i++)
        {
            var g = group[i];
            g.pile = null;
            inserted.Add(g.type);
            chips.Remove(g);
            SetCollidable(g, false);
            if (g.grab != null) g.grab.enabled = false;
            StartCoroutine(IntoSlot(g.go, top, i * 0.06f));
        }
        Click();
        RefreshSlotLabel();
        Changed?.Invoke();
    }

    private IEnumerator IntoSlot(GameObject go, Vector3 top, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (go == null) yield break;
        Transform t = go.transform;
        Vector3 from = t.position;
        // standing up, its face towards the player: its width lies along the opening (which runs left-right)
        Quaternion r0 = t.rotation, r1 = shelf.rotation * Quaternion.Euler(90f, 0f, 0f);
        Vector3 above = top + Vector3.up * (ChipDiameter / 2f + 0.015f);
        yield return Tween(0.2f, e => { if (t != null) t.SetPositionAndRotation(Vector3.Lerp(from, above, e), Quaternion.Slerp(r0, r1, e)); });
        yield return Tween(0.15f, e => { if (t != null) t.position = Vector3.Lerp(above, top - Vector3.up * (ChipDiameter / 2f + 0.01f), e); });
        if (go != null) Destroy(go);
    }

    private void RefreshSlotLabel()
    {
        if (slotLabel == null) return;
        slotLabel.text = "BET\n<size=140%>" + Bet + "</size>";   // always shown; the value is the chips in the slot
    }

    private void Flash(string text)
    {
        if (slotLabel == null) return;
        slotLabel.text = "<color=#FF5050>" + text + "</color>";
        CancelInvoke(nameof(RefreshSlotLabel));
        Invoke(nameof(RefreshSlotLabel), 1.2f);
    }

    private static void SetCollidable(Chip c, bool on)
    {
        if (c.cols == null) return;
        foreach (var col in c.cols) if (col != null) col.enabled = on;
    }

    private void LayoutPile(string key, float duration = 0.2f)
    {
        if (!piles.TryGetValue(key, out var pile) || shelf == null || !IsHome(key)) return;   // tray chips stay where they fell
        for (int i = 0; i < pile.Count; i++)
        {
            var c = pile[i];
            if (c.held || c.go == null) continue;
            if (c.move != null) StopCoroutine(c.move);
            c.move = StartCoroutine(MoveChip(c, Slot(key, i), duration));
        }
    }

    private IEnumerator MoveChip(Chip c, Vector3 to, float duration)
    {
        Transform t = c.go.transform;
        c.rb.isKinematic = true;
        Vector3 from = t.position;
        Quaternion r0 = t.rotation, r1 = shelf.rotation;
        float arc = Mathf.Min(0.04f, Vector3.Distance(from, to) * 0.3f);
        yield return Tween(duration, e =>
        {
            if (t == null) return;
            t.SetPositionAndRotation(Vector3.Lerp(from, to, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * arc), Quaternion.Slerp(r0, r1, e));
        });
        c.move = null;
    }

    private static IEnumerator Tween(float duration, Action<float> step)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, duration))
        {
            step(Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        step(1f);
    }

    private void Click()
    {
        if (audioSrc == null || clickClip == null) return;
        audioSrc.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
        audioSrc.PlayOneShot(clickClip, 0.8f);
    }

    // "click" of ceramic chips
    private static AudioClip MakeChipSound()
    {
        const int rate = 44100; int n = rate / 4;
        var data = new float[n];
        var rng = new System.Random(2);
        float[] hits = { 0f, 0.035f, 0.06f };
        foreach (float h in hits)
        {
            int start = (int)(h * rate);
            float f = 2900f + (float)rng.NextDouble() * 900f;
            for (int i = 0; i < rate / 20 && start + i < n; i++)
            {
                float t = (float)i / rate;
                float s = Mathf.Sin(2f * Mathf.PI * f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * f * 1.7f * t) * 0.3f;
                data[start + i] += s * Mathf.Exp(-t * 90f) * 0.5f;
            }
        }
        var clip = AudioClip.Create("Slot_Chips", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
