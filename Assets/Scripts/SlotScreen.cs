using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.XR;
using ithappy.Casino;

// "Plein ecran" d'une machine a sous (comme l'ecran de l'ATM).
// PLAY sur une machine -> le joueur s'assoit sur le tabouret, et un grand ecran apparait devant lui :
// au centre, la VRAIE interface de la machine (filmee en direct par une petite camera), sur les cotes
// les jetons, la mise, le message et la jauge de chance, en bas BET - / BET + / SPIN / EXIT.
// Chances : 1 sur 5, et gain garanti apres 4 pertes d'affilee (jauge LUCKY METER).
// Un seul ecran dans la scene, deplace sur la machine jouee. Construit par le menu "Casino/12".
public class SlotScreen : MonoBehaviour
{
    public static SlotScreen Instance { get; private set; }

    [Range(0f, 1f)] public float winChance = 0.2f;
    public int guaranteedAfter = 4;   // pertes d'affilee avant un gain garanti

    private static readonly int[] Multipliers = { 3, 4, 6, 10, 20 };
    private static readonly float[] MultWeight = { 0.35f, 0.27f, 0.2f, 0.12f, 0.06f };
    private static readonly int[] Bets = { 1, 5, 10, 25, 50, 100 };

    private GameObject visual;
    private Camera feedCam;
    private TextMeshPro message, chips, betText, meterLabel, spinLabel;
    private Renderer[] bulbs, meter;
    private MaterialPropertyBlock mpb;
    private AudioSource audioSrc;
    private AudioClip tick, coin, noMoney;

    private SlotMachinePlay current;
    private int betIndex = 2;
    private bool spinning;
    private float winFlash, msgPulse;
    private static int lossStreak;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() { lossStreak = 0; Instance = null; }

    private void Awake()
    {
        Instance = this;
        mpb = new MaterialPropertyBlock();
        visual = transform.Find("Visuel").gameObject;
        message = Find<TextMeshPro>("Message");
        chips = Find<TextMeshPro>("Jetons");
        betText = Find<TextMeshPro>("Mise");
        meterLabel = Find<TextMeshPro>("Chance_Texte");
        spinLabel = Find<TextMeshPro>("Boutons/Etiquette_Bouton_Spin");
        bulbs = visual.transform.Find("Lumieres").GetComponentsInChildren<Renderer>();
        meter = visual.transform.Find("Chance").GetComponentsInChildren<Renderer>();
        var camT = transform.Find("Camera_Machine");
        if (camT != null) { feedCam = camT.GetComponent<Camera>(); feedCam.enabled = false; }

        audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.spatialBlend = 0.6f;
        tick = Tone("Tick", 900f, 0.06f, 0.3f, 0f);
        coin = Tone("Coin", 1320f, 0.25f, 0.25f, 600f);
        noMoney = Tone("NoMoney", 170f, 0.35f, 0.35f, 0f);
        visual.SetActive(false);
    }

    private T Find<T>(string path) where T : Component
    {
        var t = visual.transform.Find(path);
        return t != null ? t.GetComponent<T>() : null;
    }

    private void OnEnable() { CasinoBank.Changed += Refresh; }
    private void OnDisable() { CasinoBank.Changed -= Refresh; }

    public bool IsOpenOn(SlotMachinePlay g) => visual.activeSelf && current == g;

    // ------------------------------------------------------------------ ouvrir / fermer
    public void Open(SlotMachinePlay game)
    {
        if (spinning || game == null) return;
        if (IsOpenOn(game)) { Spin(); return; }   // PLAY de la machine appuye a nouveau = SPIN
        current = game;
        Transform a = game.ScreenAnchor != null ? game.ScreenAnchor : game.transform;
        transform.SetPositionAndRotation(a.position, a.rotation);
        visual.SetActive(true);
        AimFeedCamera(game);
        if (game.SeatEyes != null) CasinoPlayer.Sit(game.SeatEyes);
        bool desktopTest = GameObject.Find("[DesktopTestController]") != null;
        if (XRSettings.isDeviceActive && !desktopTest) StartCoroutine(FitToHead());

        while (betIndex > 0 && Bets[betIndex] > CasinoBank.Credits) betIndex--;
        if (CasinoBank.Credits <= 0) Say(NoChips);
        else Say("PRESS <color=#FFD24A>SPIN</color>");
        Refresh();
    }

    private const string NoChips = "<color=#FF5050>NO CHIPS!</color> <size=70%>Buy chips at the ATM</size>";

    // Camera qui filme l'ecran de la machine (rouleaux + panneau du haut), placee juste devant.
    private void AimFeedCamera(SlotMachinePlay game)
    {
        if (feedCam == null) return;
        Transform m = game.GetComponentInParent<PresetUVSlotMachine>() != null
            ? game.GetComponentInParent<PresetUVSlotMachine>().transform
            : (game.transform.parent != null ? game.transform.parent : game.transform);

        Vector3 f = game.SeatEyes != null ? game.SeatEyes.position - m.position : m.forward;
        f.y = 0f; f.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, f);   // gauche/droite vue depuis la camera (qui regarde -f)

        bool any = false;
        Bounds b = new Bounds(m.position, Vector3.zero);
        foreach (var r in m.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r.transform.IsChildOf(game.transform) || r is SkinnedMeshRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (!any) return;

        var btn = game.transform.Find("Bouton_Play");
        float edge = btn != null ? Vector3.Dot(btn.position - m.position, f) + 0.05f : 0.5f;
        float aspect = feedCam.targetTexture != null ? (float)feedCam.targetTexture.width / feedCam.targetTexture.height : 1.4f;

        // zone filmee : l'ecran des rouleaux seulement (pas le reste de la machine)
        Bounds zone;
        if (!ReelsBounds(m, out zone))
        {
            // machine sans rouleaux du pack : toute la facade au-dessus de la console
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
        if (halfW / halfH > aspect) { float newH = halfW / aspect; centerY += newH - halfH; halfH = newH; }   // on montre un peu du bandeau du haut
        else halfW = halfH * aspect;

        Vector3 basePos = new Vector3(m.position.x, centerY, m.position.z) + right * lateral;
        feedCam.transform.SetPositionAndRotation(basePos + f * edge, Quaternion.LookRotation(-f));
        feedCam.orthographic = true;
        feedCam.orthographicSize = halfH;
        feedCam.nearClipPlane = 0.01f;
        feedCam.farClipPlane = edge + 1.5f;
        feedCam.enabled = true;
    }

    // Rouleaux du pack (PresetUVSlotMachine.reels[].renderer) : c'est "l'ecran" de la machine.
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

    // VR : l'ecran se met a la hauteur reelle de la tete.
    private IEnumerator FitToHead()
    {
        yield return null;
        var cam = Camera.main;
        if (cam == null) yield break;
        Vector3 p = transform.position;
        p.y = Mathf.Clamp(cam.transform.position.y - 0.18f, 0.95f, 1.6f);
        transform.position = p;
    }

    public void Exit()
    {
        if (spinning) return;
        visual.SetActive(false);
        if (feedCam != null) feedCam.enabled = false;
        if (current != null && current.StandSpot != null) CasinoPlayer.Stand(current.StandSpot);
        current = null;
    }

    public void BetUp() { if (spinning) return; betIndex = Mathf.Min(betIndex + 1, Bets.Length - 1); Beep(); Refresh(); }
    public void BetDown() { if (spinning) return; betIndex = Mathf.Max(betIndex - 1, 0); Beep(); Refresh(); }

    // ------------------------------------------------------------------ tirage
    public void Spin()
    {
        if (spinning || current == null) return;
        int bet = Bets[betIndex];
        if (!CasinoBank.TryBet(bet))
        {
            Debug.Log("[Casino] SPIN refuse : mise " + bet + " $, jetons " + CasinoBank.Credits + " $ (acheter des jetons a l'ATM)");
            audioSrc.PlayOneShot(noMoney);
            msgPulse = 1.5f;
            Say(CasinoBank.Credits <= 0 ? NoChips : "<color=#FF5050>NOT ENOUGH CHIPS</color>\n<size=70%>Lower your bet</size>");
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
            winFlash = 3f;
            msgPulse = 3f;
            Say("<color=#FFD24A>" + (mult >= 10 ? "JACKPOT!" : "BIG WIN!") + "</color>\n<size=75%>x" + mult + "  +" + gain + " $</size>");
            current.ShowResult(true, gain);
            for (int i = 0; i < 4; i++) { audioSrc.PlayOneShot(coin); yield return new WaitForSeconds(0.12f); }
        }
        else
        {
            Say(lossStreak >= guaranteedAfter ? "NO LUCK...\n<size=70%><color=#FFD24A>Next spin WINS!</color></size>" : "NO LUCK...\n<size=70%>Try again!</size>");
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
        // test dans l'editeur : touche J (ou F9) = +100 jetons et ouvre la machine la plus proche
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && (kb.f9Key.wasPressedThisFrame || kb.jKey.wasPressedThisFrame) && !spinning) TestNearest();
#endif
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
        int bet = Bets[betIndex];
        chips.text = "CHIPS <color=#7CFC7C>" + CasinoBank.Credits + " $</color>";
        betText.text = "BET <color=#FFD24A>" + bet + " $</color>";
        meterLabel.text = lossStreak >= guaranteedAfter ? "<color=#FFD24A>LUCKY METER FULL!</color>" : "LUCKY METER";
        if (spinLabel != null)
            spinLabel.text = CasinoBank.Credits >= bet ? "<color=#FFD24A>SPIN</color>" : "<color=#FF5050>NO CHIPS</color>";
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
