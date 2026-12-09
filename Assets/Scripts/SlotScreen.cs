using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.XR;
using ithappy.Casino;

// "Full screen" of a slot machine (like the ATM screen).
// PLAY on a machine -> the player sits on the stool, and a big screen appears in front of them:
// in the center, the machine's REAL interface (filmed live by a small camera), on the sides
// the chips, the bet, the message and the luck meter, at the bottom EXIT. SPIN = pull the lever on the chip shelf.
// Real chips (SlotChips): a shelf under the screen holds the player's chips, a coin slot and a payout tray.
// The bet is the chips dropped into the slot; wins drop chips in the tray.
// Odds: 1 in 5, and a guaranteed win after 4 losses in a row (LUCKY METER).
// A single screen in the scene, moved to the machine being played. Built by the menu "Casino/12".
public class SlotScreen : MonoBehaviour
{
    public static SlotScreen Instance { get; private set; }

    [Range(0f, 1f)] public float winChance = 0.2f;
    public int guaranteedAfter = 4;   // losses in a row before a guaranteed win

    private static readonly int[] Multipliers = { 3, 4, 6, 10, 20 };
    private static readonly float[] MultWeight = { 0.35f, 0.27f, 0.2f, 0.12f, 0.06f };

    private GameObject visual;
    private Camera feedCam;
    private TextMeshPro message, chips, betText, meterLabel;
    private Renderer[] bulbs, meter;
    private MaterialPropertyBlock mpb;
    private AudioSource audioSrc;
    private AudioClip tick, coin, noMoney;

    private SlotMachinePlay current;
    private SlotChips realChips;
    private bool spinning;
    private float winFlash, msgPulse;
    private static int lossStreak;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() { lossStreak = 0; Instance = null; }

    private void Awake()
    {
        Instance = this;
        mpb = new MaterialPropertyBlock();
        visual = transform.Find("Visual").gameObject;
        message = Find<TextMeshPro>("Message");
        chips = Find<TextMeshPro>("Chips");
        betText = Find<TextMeshPro>("Bet");
        meterLabel = Find<TextMeshPro>("Text_Chance");
        bulbs = visual.transform.Find("Lights").GetComponentsInChildren<Renderer>();
        meter = visual.transform.Find("Chance").GetComponentsInChildren<Renderer>();
        var camT = transform.Find("Camera_Machine");
        if (camT != null) { feedCam = camT.GetComponent<Camera>(); feedCam.enabled = false; }

        audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.spatialBlend = 0.6f;
        tick = Tone("Tick", 900f, 0.06f, 0.3f, 0f);
        coin = Tone("Coin", 1320f, 0.25f, 0.25f, 600f);
        noMoney = Tone("NoMoney", 170f, 0.35f, 0.35f, 0f);
        var info = Find<TextMeshPro>("Pay_Info");
        if (info != null) info.text = "WIN x3 to x20\n<size=75%>1 chance in 5</size>";
        visual.SetActive(false);

        // no dark sphere around the head: the casino stays visible around the screen while playing
        var backdrop = visual.transform.Find("Backdrop");
        if (backdrop != null) backdrop.gameObject.SetActive(false);

        // no BET + / BET - buttons (older scenes still have them): the bet is the chips dropped into the coin slot
        // no SPIN button either: the lever on the chip shelf spins (Enter / A still work)
        foreach (var n in new[] { "Buttons/Minus_Bet_Button", "Buttons/Plus_Bet_Button", "Buttons/Spin_Button", "Buttons/Spin_Button_Label" })
        {
            var b = visual.transform.Find(n);
            if (b != null) Destroy(b.gameObject);
        }

        // EXIT on the left side of the screen (the scene may still have it on the right): button and its label
        var buttons = visual.transform.Find("Buttons");
        if (buttons != null)
            foreach (Transform b in buttons)
                if (b.name.StartsWith("Quit_Button"))
                {
                    var lp = b.localPosition;
                    b.localPosition = new Vector3(-Mathf.Abs(lp.x), lp.y, lp.z);
                }

        realChips = gameObject.AddComponent<SlotChips>();
        realChips.Changed = Refresh;
        realChips.CanInsert = () => !spinning && current != null;
        realChips.Pulled = Spin;
    }

    private void Start()
    {
        foreach (var t in FindObjectsByType<TextMeshPro>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == "Play_Label") t.text = "<color=#FFD24A>PLAY</color>";
    }

    private T Find<T>(string path) where T : Component
    {
        var t = visual.transform.Find(path);
        return t != null ? t.GetComponent<T>() : null;
    }

    private void OnEnable() { CasinoBank.Changed += Refresh; }
    private void OnDisable() { CasinoBank.Changed -= Refresh; }

    public bool IsOpenOn(SlotMachinePlay g) => visual.activeSelf && current == g;

    // ------------------------------------------------------------------ open / close
    public void Open(SlotMachinePlay game)
    {
        if (spinning || game == null) return;
        if (IsOpenOn(game)) { Spin(); return; }   // the machine's PLAY pressed again = SPIN
        current = game;
        Transform a = game.ScreenAnchor != null ? game.ScreenAnchor : game.transform;
        transform.SetPositionAndRotation(a.position, a.rotation);
        visual.SetActive(true);
        AimFeedCamera(game);
        if (game.SeatEyes != null) CasinoPlayer.Sit(game.SeatEyes);
        FullScreen(game);
        bool desktopTest = GameObject.Find("[DesktopTestController]") != null;
        if (!desktopTest) StartCoroutine(FitToHead());   // VR (the desktop test mode is off when a headset runs)

        realChips.Open(transform);
        if (CasinoBank.Credits <= 0) Say(NoChips);
        else Say(InsertChip);
        Refresh();
    }

    private const string NoChips = "<color=#FF5050>NO CHIPS!</color> <size=70%>Buy chips at the ATM</size>";
    private const string InsertChip = "<color=#FFD24A>INSERT A CHIP</color>\n<size=70%>Drop a chip in the slot below, then pull the lever</size>";

    // Camera that films the machine's screen (reels + top panel), placed just in front.
    private void AimFeedCamera(SlotMachinePlay game)
    {
        if (feedCam == null) return;
        Transform m = game.GetComponentInParent<PresetUVSlotMachine>() != null
            ? game.GetComponentInParent<PresetUVSlotMachine>().transform
            : (game.transform.parent != null ? game.transform.parent : game.transform);

        Vector3 f = game.SeatEyes != null ? game.SeatEyes.position - m.position : m.forward;
        f.y = 0f; f.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, f);   // left/right as seen from the camera (which looks at -f)

        bool any = false;
        Bounds b = new Bounds(m.position, Vector3.zero);
        foreach (var r in m.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r.transform.IsChildOf(game.transform) || r is SkinnedMeshRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (!any) return;

        var btn = game.transform.Find("Play_Button");
        float edge = btn != null ? Vector3.Dot(btn.position - m.position, f) + 0.05f : 0.5f;
        float aspect = feedCam.targetTexture != null ? (float)feedCam.targetTexture.width / feedCam.targetTexture.height : 1.4f;

        // filmed area: only the reels screen (not the rest of the machine)
        Bounds zone;
        if (!ReelsBounds(m, out zone))
        {
            // machine without the pack's reels: the whole front above the console
            float bottom = btn != null ? btn.position.y + 0.06f : b.min.y + b.size.y * 0.45f;
            zone = new Bounds(new Vector3(b.center.x, (b.max.y + bottom) / 2f, b.center.z), new Vector3(b.size.x, b.max.y - bottom, b.size.z));
        }
        Vector3 c = zone.center;
        float lateral = Vector3.Dot(c - m.position, right);
        float halfW = 0f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = c + Vector3.Scale(zone.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            halfW = Mathf.Max(halfW, Mathf.Abs(Vector3.Dot(corner - m.position, right) - lateral));
        }
        float halfH = zone.extents.y;
        halfW *= 1.06f; halfH *= 1.06f;                        // petite marge
        float centerY = c.y;
        if (halfW / halfH > aspect) { float newH = halfW / aspect; centerY += newH - halfH; halfH = newH; }   // show a bit of the top banner
        else halfW = halfH * aspect;

        Vector3 basePos = new Vector3(m.position.x, centerY, m.position.z) + right * lateral;
        feedCam.transform.SetPositionAndRotation(basePos + f * edge, Quaternion.LookRotation(-f));
        feedCam.orthographic = true;
        feedCam.orthographicSize = halfH;
        feedCam.nearClipPlane = 0.01f;
        feedCam.farClipPlane = edge + 1.5f;
        feedCam.cullingMask &= ~(1 << 1);   // don't film the dark sphere (TransparentFX layer)
        feedCam.enabled = true;
    }

    // The pack's reels (PresetUVSlotMachine.reels[].renderer): they are the machine's "screen".
    private static bool ReelsBounds(Transform m, out Bounds bounds)
    {
        bounds = default;
        var machine = m.GetComponent<PresetUVSlotMachine>();
        if (machine == null) return false;
        var field = typeof(PresetUVSlotMachine).GetField("reels", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var reels = field != null ? field.GetValue(machine) as PresetUVSlotMachine.ReelSettings[] : null;
        if (reels == null) return false;
        bool any = false;
        foreach (var r in reels)
        {
            if (r == null || r.renderer == null) continue;
            if (!any) { bounds = r.renderer.bounds; any = true; } else bounds.Encapsulate(r.renderer.bounds);
        }
        return any;
    }

    // Full screen: the dark sphere closes around the eyes; without a headset the camera zoom
    // is set so that the screen touches the top and bottom of the window.
    private void FullScreen(SlotMachinePlay game)
    {
        var backdrop = visual.transform.Find("Backdrop");
        Vector3 eyes = game.SeatEyes != null ? game.SeatEyes.position : (Camera.main != null ? Camera.main.transform.position : transform.position);
        transform.rotation = Quaternion.LookRotation(transform.position - eyes, Vector3.up);   // face the eyes: a perfect rectangle
        if (backdrop != null) backdrop.position = eyes;
        var cam = Camera.main;
        if (cam != null && GameObject.Find("[DesktopTestController]") != null)
        {
            float d = Vector3.Distance(eyes, transform.position);
            d = Mathf.Max(d, 0.2f);
            // fit the whole frame: its height (0.74 m) or its width (1.28 m), whichever limits for this window shape
            float halfV = Mathf.Max(Mathf.Atan(0.37f / d), Mathf.Atan(0.64f / (d * Mathf.Max(cam.aspect, 0.5f))));
            // ...and the chip shelf under the screen (SlotChips), so the chips can be grabbed with the mouse
            Vector3 flat = Vector3.ProjectOnPlane(transform.position - eyes, Vector3.up).normalized;
            Vector3 shelfFront = transform.position + Vector3.up * -0.42f - flat * 0.30f;
            halfV = Mathf.Max(halfV, Vector3.Angle(transform.position - eyes, shelfFront - eyes) * Mathf.Deg2Rad);
            cam.fieldOfView = 2f * halfV * 1.06f * Mathf.Rad2Deg;   // small margin
        }
    }

    // VR: the screen goes to the real height of the head.
    private IEnumerator FitToHead()
    {
        yield return null;
        var head = VrComfort.Head();
        if (head == null) yield break;
        Vector3 p = transform.position;
        p.y = Mathf.Clamp(head.position.y - 0.18f, 0.95f, 2.2f);
        transform.position = p;
        transform.rotation = Quaternion.LookRotation(transform.position - head.position, Vector3.up);
        var backdrop = visual.transform.Find("Backdrop");
        if (backdrop != null) backdrop.position = head.position;   // the dark sphere around the real head
    }

    public void Exit()
    {
        if (spinning) return;
        visual.SetActive(false);
        realChips.Close();   // chips not spun come back
        if (feedCam != null) feedCam.enabled = false;
        if (current != null && current.StandSpot != null) CasinoPlayer.Stand(current.StandSpot);
        current = null;
    }

    // ------------------------------------------------------------------ draw
    public void Spin()
    {
        if (spinning || current == null) return;
        if (!realChips.Commit(out int bet))   // the chips in the slot are the bet
        {
            audioSrc.PlayOneShot(noMoney);
            msgPulse = 1.5f;
            Say(CasinoBank.Credits <= 0 ? NoChips : InsertChip);
            return;
        }

        bool win = lossStreak >= guaranteedAfter || Random.value < winChance;
        lossStreak = win ? 0 : lossStreak + 1;
        StartCoroutine(SpinRoutine(win, bet));
    }

    private IEnumerator SpinRoutine(bool win, int bet)
    {
        spinning = true;
        Say("GOOD LUCK!");
        Refresh();
        current.SpinMachine(win);
        var machine = current.GetComponentInParent<PresetUVSlotMachine>();
        yield return null;
        if (machine != null)
        {
            float t = 0f;
            while (machine.IsSpinning && t < 10f) { t += Time.deltaTime; yield return null; }
        }
        else yield return new WaitForSeconds(2.2f);
        yield return new WaitForSeconds(0.3f);

        spinning = false;
        if (win)
        {
            int mult = Multipliers[WeightedIndex()];
            int gain = bet * mult;
            CasinoBank.Win(gain);
            realChips.DropWinnings(gain);   // real chips fall into the tray
            winFlash = 3f;
            msgPulse = 3f;
            Say("<color=#FFD24A>" + (mult >= 10 ? "JACKPOT!" : "BIG WIN!") + "</color>\n<size=75%>x" + mult + "  +" + gain + " $  - take your chips from the tray</size>");
            current.ShowResult(true, gain);
            for (int i = 0; i < 4; i++) { audioSrc.PlayOneShot(coin); yield return new WaitForSeconds(0.12f); }
        }
        else
        {
            Say(lossStreak >= guaranteedAfter ? "NO LUCK...\n<size=70%><color=#FFD24A>Next spin WINS!</color> Insert a chip</size>" : "NO LUCK...\n<size=70%>Insert a chip to try again!</size>");
            current.ShowResult(false, 0);
        }
        Refresh();
    }

    private static int WeightedIndex()
    {
        float v = Random.value, acc = 0f;
        for (int i = 0; i < MultWeight.Length; i++) { acc += MultWeight[i]; if (v <= acc) return i; }
        return 0;
    }

    // ------------------------------------------------------------------ animation
    private void Update()
    {
#if UNITY_EDITOR
        // test in the editor: key J (or F9) = +100 chips and opens the closest machine
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && (kb.f9Key.wasPressedThisFrame || kb.jKey.wasPressedThisFrame) && !spinning) TestNearest();
#endif
        HandleShortcuts();
        if (!visual.activeSelf) return;
        float dt = Time.deltaTime;

        winFlash = Mathf.Max(0f, winFlash - dt);
        for (int i = 0; i < bulbs.Length; i++)
        {
            Color c;
            if (winFlash > 0f) c = ((int)(Time.time * 8f) + i) % 2 == 0 ? new Color(1f, 0.85f, 0.2f) : Color.white;
            else if (spinning) c = ((int)(Time.time * 14f) + i) % 4 == 0 ? new Color(1f, 0.3f, 0.9f) : new Color(0.25f, 0.05f, 0.2f);
            else c = ((int)(Time.time * 1.5f) + i) % 2 == 0 ? new Color(1f, 0.75f, 0.2f) : new Color(0.35f, 0.2f, 0.05f);
            SetColor(bulbs[i], c);
        }
        bool full = lossStreak >= guaranteedAfter;
        for (int i = 0; i < meter.Length; i++)
        {
            bool on = i < lossStreak;
            Color c = on ? (full ? (((int)(Time.time * 6f)) % 2 == 0 ? new Color(1f, 0.85f, 0.2f) : Color.white) : new Color(0.2f, 0.9f, 0.3f)) : new Color(0.15f, 0.15f, 0.18f);
            SetColor(meter[i], c);
        }

        msgPulse = Mathf.Max(0f, msgPulse - dt);
        message.transform.localScale = Vector3.one * (1f + (msgPulse > 0f ? 0.12f * Mathf.Abs(Mathf.Sin(Time.time * 8f)) : 0f));
    }

    // ------------------------------------------------------------------ keyboard + controller shortcuts
    // Keyboard: Enter / Space = PLAY (nearest machine in front of you) then SPIN, Backspace = EXIT.
    // Controllers: A = PLAY / SPIN, B = EXIT. Much easier than aiming in VR. (The bet: chips dropped into the slot.)

    private void HandleShortcuts()
    {
        if (spinning || TableMenu.Active) return;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        ReadXrButtons(out bool xrA, out bool xrB);
        bool play = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                    || OVRInput.GetDown(OVRInput.Button.One) || xrA;
        bool exit = (kb != null && kb.backspaceKey.wasPressedThisFrame) || OVRInput.GetDown(OVRInput.Button.Two) || xrB;
        if (visual.activeSelf)
        {
            if (play) Spin();
            else if (exit) Exit();
        }
        else if (play)
        {
            // with a VIP chip next to the barman, A is for the barman (BarInteractive), not for the machines
            if (CasinoBank.HasVipChip)
            {
                var bar = FindAnyObjectByType<BarInteractive>();
                var h = VrComfort.Head();
                if (bar != null && bar.barman != null && h != null && Flat(bar.barman.position - h.position) < 3f) return;
            }
            // the closest of: a slot machine, an ATM
            var near = MachineInFront();
            var atm = AtmInFront();
            var head = VrComfort.Head();
            float dm = near != null && head != null ? Flat(near.transform.position - head.position) : float.MaxValue;
            float da = atm != null && head != null ? Flat(atm.transform.position - head.position) : float.MaxValue;
            if (atm != null && da <= dm) atm.Enter();
            else if (near != null) near.Play();   // same as pressing its PLAY button
            else Debug.Log("[Slots] PLAY pressed but no slot machine or ATM within 3 m in front of you.");
        }
    }

    // Same buttons read through Unity's generic XR input (works with any OpenXR setup, even without OVRManager).
    private bool lastA, lastB;
    private void ReadXrButtons(out bool aDown, out bool bDown)
    {
        aDown = bDown = false;
        var right = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (!right.isValid) { lastA = lastB = false; return; }
        right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool a);
        right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool b);
        aDown = a && !lastA; bDown = b && !lastB;
        lastA = a; lastB = b;
    }

    private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    // an ATM of the casino within 2.5 m in front of the player (A / Enter = go to the ATM room)
    private static AtmEntrance AtmInFront()
    {
        var head = VrComfort.Head();
        if (head == null) return null;
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        foreach (var atm in FindObjectsByType<AtmEntrance>(FindObjectsSortMode.None))
        {
            Vector3 to = atm.transform.position - head.position; to.y = 0f;
            if (to.magnitude < 2.5f && Vector3.Dot(to.normalized, fwd) > 0f) return atm;
        }
        return null;
    }

    // the closest playable machine within 2.5 m, roughly in front of the player
    private static SlotMachinePlay MachineInFront()
    {
        var head = VrComfort.Head();
        if (head == null) return null;
        Vector3 eye = head.position;
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        SlotMachinePlay best = null;
        float bestD = 3f;
        foreach (var g in FindObjectsByType<SlotMachinePlay>(FindObjectsSortMode.None))
        {
            Vector3 to = g.transform.position - eye; to.y = 0f;
            float d = to.magnitude;
            if (d > bestD || (d > 0.3f && Vector3.Dot(to / d, fwd) < 0f)) continue;
            bestD = d; best = g;
        }
        return best;
    }

#if UNITY_EDITOR
    private void TestNearest()
    {
        var cam = Camera.main;
        if (cam == null) return;
        SlotMachinePlay best = null;
        float bd = float.MaxValue;
        foreach (var g in FindObjectsByType<SlotMachinePlay>(FindObjectsSortMode.None))
        {
            float d = (g.transform.position - cam.transform.position).sqrMagnitude;
            if (d < bd) { bd = d; best = g; }
        }
        CasinoBank.Win(100);
        if (best != null) { if (visual.activeSelf) Exit(); Open(best); }
    }
#endif

    private void SetColor(Renderer rend, Color c)
    {
        rend.GetPropertyBlock(mpb);
        mpb.SetColor("_BaseColor", c);
        rend.SetPropertyBlock(mpb);
    }

    private void Say(string text) { if (message != null) message.text = text; }

    private void Refresh()
    {
        if (chips == null) return;
        int bet = realChips != null ? realChips.Bet : 0;
        int credits = CasinoBank.Credits - bet;   // the chips in the slot are not yours any more
        chips.text = "CHIPS\n<size=140%><color=#7CFC7C>" + credits + " $</color></size>";
        betText.text = "BET\n<size=140%><color=#FFD24A>" + bet + " $</color></size>";
        meterLabel.text = lossStreak >= guaranteedAfter ? "<color=#FFD24A>LUCKY METER\nFULL!</color>" : "LUCKY METER";
    }

    private void Beep() { audioSrc.PlayOneShot(tick); }

    private static AudioClip Tone(string name, float freq, float seconds, float volume, float slide)
    {
        const int rate = 44100;
        int n = Mathf.CeilToInt(rate * seconds);
        var data = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            phase += 2f * Mathf.PI * (freq + slide * t) / rate;
            float env = Mathf.Min(1f, i / 200f) * Mathf.Min(1f, (n - i) / 400f);
            data[i] = Mathf.Sin(phase) * volume * env;
        }
        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
