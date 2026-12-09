using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// VIP special drink: the vision blurs, the player collapses, everything goes black,
// and he wakes up outside the casino (where the game started), with a light hangover.
// Health message at the end: blackouts are a sign of dangerous drinking.
// Started by BarInteractive when the special glass is empty. Works in VR and in the desktop test mode.
public class BlackoutSequence : MonoBehaviour
{
    public static bool Running { get; private set; }
    public static bool loseHalfOfChips = true;   // "your pockets feel lighter..."

    private static Vector3 startPos;
    private static Quaternion startRot;
    private static bool hasStart;

    private Volume volume;
    private ColorAdjustments color;
    private LensDistortion lens;
    private ChromaticAberration chroma;
    private Vignette vignette;
    private AudioSource audioSrc;

    // Remember where the player starts (outside, in front of the casino): that's where he wakes up.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RememberStart()
    {
        Running = false;
        var rig = FindAnyObjectByType<OVRCameraRig>();
        if (rig == null) return;
        startPos = rig.transform.position;
        startRot = Quaternion.Euler(0f, rig.transform.eulerAngles.y, 0f);
        hasStart = true;
    }

    // Health message shown on waking up (default: the VIP special drink).
    private const string DrinkMessage = "Blackouts are a sign of dangerous drinking.\nKnow your limit.";
    private static string healthMessage = DrinkMessage;

    public static void Play() => Play(DrinkMessage);

    // Same blackout with another cause (e.g. the VIP hookah) and its own health message.
    public static void Play(string message)
    {
        if (Running) return;
        healthMessage = string.IsNullOrEmpty(message) ? DrinkMessage : message;
        new GameObject("[BlackoutSequence]").AddComponent<BlackoutSequence>();
    }

    private void Awake()
    {
        Running = true;
        volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 200f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        color = profile.Add<ColorAdjustments>(true);
        lens = profile.Add<LensDistortion>(true);
        chroma = profile.Add<ChromaticAberration>(true);
        vignette = profile.Add<Vignette>(true);
        vignette.color.Override(Color.black);
        volume.sharedProfile = profile;
        audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        StartCoroutine(Sequence());
    }

    private IEnumerator Sequence()
    {
        var cam = Camera.main != null ? Camera.main.transform : null;
        bool vr = UnityEngine.XR.XRSettings.isDeviceActive && GameObject.Find("[DesktopTestController]") == null;
        var heart = Heartbeat();
        audioSrc.clip = heart; audioSrc.loop = true; audioSrc.volume = 0.8f; audioSrc.Play();

        // 1. the vision blurs and the eyes start to close (6 s)
        for (float t = 0f; t < 6f; t += Time.deltaTime)
        {
            float k = t / 6f;
            Look(k, Blink(t, k), Time.time);
            audioSrc.pitch = 1f + k * 0.6f;
            yield return null;
        }

        // 2. collapse: desktop = the view drops to the floor and rolls; VR = only the fade (no motion sickness)
        Vector3 basePos = cam != null ? cam.position : Vector3.zero;
        Quaternion baseRot = cam != null ? cam.rotation : Quaternion.identity;
        for (float t = 0f; t < 1.2f; t += Time.deltaTime)
        {
            float k = t / 1.2f;
            if (!vr && cam != null)
            {
                float fall = k * k;
                cam.position = basePos + Vector3.down * (1.25f * fall);
                cam.rotation = baseRot * Quaternion.Euler(-20f * fall, 0f, 75f * fall);
            }
            Look(1f, -3f - 7f * k, Time.time);
            yield return null;
        }
        audioSrc.Stop();
        audioSrc.pitch = 1f;
        audioSrc.PlayOneShot(Thud(), 1f);
        SetExposure(-15f);

        // 3. black screen, time passes
        yield return new WaitForSeconds(2.5f);

        // 4. wakes up outside, hangover, maybe a lighter wallet
        WakeUpOutside();
        var bar = FindAnyObjectByType<BarInteractive>();
        if (bar != null) bar.Hangover();
        int lost = 0;
        if (loseHalfOfChips && CasinoBank.Credits > 1)
        {
            lost = CasinoBank.Credits / 2;
            CasinoBank.TryBet(lost);
        }
        yield return null;
        yield return null;

        cam = Camera.main != null ? Camera.main.transform : null;
        var text = cam != null ? Message(cam, lost) : null;
        for (float t = 0f; t < 4f; t += Time.deltaTime)
        {
            float k = t / 4f;
            Look(1f - k, Blink(t * 1.3f, 1f - k) - 6f * (1f - k), Time.time);
            yield return null;
        }
        Look(0f, 0f, 0f);
        Running = false;   // eyes open: the game goes on while the message stays readable
        // time to read: depends on the length of the message (about 0.45 s per word), then a soft fade
        if (text != null)
        {
            string plain = System.Text.RegularExpressions.Regex.Replace(text.text, "<[^>]+>", " ");
            int words = plain.Split(new[] { ' ', '\n' }, System.StringSplitOptions.RemoveEmptyEntries).Length;
            yield return new WaitForSeconds(Mathf.Clamp(words * 0.45f, 8f, 25f));
            for (float t = 0f; t < 1.5f && text != null; t += Time.deltaTime)
            {
                text.alpha = 1f - t / 1.5f;
                yield return null;
            }
            if (text != null) Destroy(text.gameObject);
        }
        Destroy(gameObject);
    }

    // eyes closing: exposure dips more and more often
    private static float Blink(float t, float k)
    {
        float blink = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * (1.5f + 2.5f * k))), 8f);
        return -k * 2f - blink * (2f + 6f * k);
    }

    private void Look(float k, float exposure, float time)
    {
        SetExposure(exposure);
        color.saturation.Override(-70f * k);
        lens.intensity.Override(0.45f * k * Mathf.Sin(time * 1.3f));
        lens.scale.Override(1f);
        chroma.intensity.Override(k);
        vignette.intensity.Override(0.25f + 0.4f * k);
    }

    private void SetExposure(float e) { color.postExposure.Override(e); }

    private static void WakeUpOutside()
    {
        if (!hasStart) return;
        var feet = new GameObject("WakeUpPoint").transform;
        feet.SetPositionAndRotation(startPos, startRot);
        if (Physics.Raycast(startPos + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
            feet.position = hit.point;
        CasinoPlayer.Stand(feet);
        Destroy(feet.gameObject, 1f);
    }

    private static TextMeshPro Message(Transform cam, int lost)
    {
        var go = new GameObject("Blackout_Message");
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.text = "<size=130%><b>You wake up outside the casino...</b></size>\n" +
                   "You can't remember anything." +
                   (lost > 0 ? "\nYour pockets feel lighter: <color=#FF6060>-" + lost + " $</color>" : "") +
                   "\n\n<color=#FFD24A>" + healthMessage + "</color>";
        tmp.fontSize = 0.6f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.outlineWidth = 0.2f;
        tmp.outlineColor = new Color32(0, 0, 0, 255);
        tmp.rectTransform.sizeDelta = new Vector2(2.2f, 1f);
        Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
        if (fwd == Vector3.zero) fwd = Vector3.forward;
        go.transform.position = cam.position + fwd * 2f - Vector3.up * 0.1f;
        go.transform.rotation = Quaternion.LookRotation(fwd);
        return tmp;
    }

    private static AudioClip Heartbeat()
    {
        const int rate = 22050;
        int n = rate;   // 1 s loop: lub-dub
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            d[i] = Beat(t, 0f) + 0.7f * Beat(t, 0.22f);
        }
        var c = AudioClip.Create("Heartbeat", n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }

    private static float Beat(float t, float start)
    {
        float x = t - start;
        if (x < 0f || x > 0.15f) return 0f;
        return Mathf.Sin(2f * Mathf.PI * 55f * x) * Mathf.Exp(-x * 30f) * 0.9f;
    }

    private static AudioClip Thud()
    {
        const int rate = 22050;
        int n = rate / 2;
        var d = new float[n];
        var rnd = new System.Random(3);
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            d[i] = (Mathf.Sin(2f * Mathf.PI * 70f * t) * 0.8f + (float)(rnd.NextDouble() * 2 - 1) * 0.25f) * Mathf.Exp(-t * 12f);
        }
        var c = AudioClip.Create("Thud", n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }
}
