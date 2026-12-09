using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Hookah of the VIP lounge (set up by the menu "Casino/18").
//  - Desktop: next to the hookah, HOLD E to inhale (bubbling, the coal glows), RELEASE E to blow the smoke out.
//  - VR: bring your head to the mouthpiece to inhale, move away to blow the smoke out.
// Consequence (like the barman's VIP special drink): every puff adds up. Light-headed, then dizzy and coughing,
// and if the player keeps going he passes out and wakes up outside the casino, without VIP access,
// with a health message about hookah smoke.
public class Hookah : MonoBehaviour
{
    [Header("Model")]
    public Transform bowl;
    public Transform mouthpiece;
    public Renderer[] coals;
    public Light coalLight;
    public Material smokeMaterial;

    [Header("Use")]
    [Tooltip("Desktop: max horizontal distance between the head and the hookah to use E (m).")]
    public float reach = 1.6f;
    [Tooltip("VR: head <-> mouthpiece distance to inhale (m).")]
    public float mouthDistance = 0.3f;
    [Tooltip("Seconds of inhaling for a full puff.")]
    public float fullPuffTime = 3f;

    [Header("Consequence")]
    [Tooltip("Level added by a full puff (1 = blackout).")]
    public float levelPerPuff = 0.14f;
    [Tooltip("Seconds for the level to go down by 1 when not smoking.")]
    public float recoveryTime = 240f;

    public static float Level { get; private set; }   // 0 = fine, 1 = blackout

    private const string HealthMessage =
        "A hookah session is not \"just flavoured water\":\nan hour of hookah = the smoke of dozens of cigarettes,\n" +
        "with nicotine, tar and carbon monoxide.\nDizziness and fainting are signs of carbon monoxide poisoning.";

    private Transform head;
    private bool inhaling;
    private float puff;          // 0..1, how much is in the lungs
    private float glow;          // coal glow 0..1
    private ParticleSystem exhale, wisps;
    private AudioSource bubbles, voice;
    private AudioClip bubbleClip, coughClip, exhaleClip;
    private Volume volume;
    private Vignette vignette;
    private ColorAdjustments colorAdj;
    private LensDistortion lens;
    private ChromaticAberration chroma;
    private int warned;          // last warning shown
    private TextMeshPro toast;
    private float toastTimer;
    private Color[] coalBase;
    private bool hasGate;
    private Transform sign;      // "HOOKAH" card on the coffee table: always turned towards the player

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() { Level = 0f; }

    private void Start()
    {
        hasGate = FindAnyObjectByType<VipGate>() != null;
        var vip = transform.parent != null ? transform.parent : transform;
        sign = vip.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Hookah_Sign");
        bubbleClip = MakeBubbles();
        coughClip = MakeCough();
        exhaleClip = MakeExhale();
        bubbles = MakeSource(bowl != null ? bowl : transform, true);
        bubbles.clip = bubbleClip;
        voice = MakeSource(transform, false);

        exhale = MakeSmoke("Exhaled_Smoke", null, 0);
        wisps = MakeSmoke("Bowl_Smoke", bowl != null ? bowl : transform, 1.5f);

        coalBase = new Color[coals != null ? coals.Length : 0];
        for (int i = 0; i < coalBase.Length; i++)
            if (coals[i] != null) coalBase[i] = coals[i].material.GetColor("_EmissionColor");   // instance per coal

        volume = new GameObject("Hookah_Effects").AddComponent<Volume>();
        volume.transform.SetParent(transform, false);
        volume.isGlobal = true;
        volume.priority = 120f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        vignette = profile.Add<Vignette>(true);
        colorAdj = profile.Add<ColorAdjustments>(true);
        lens = profile.Add<LensDistortion>(true);
        chroma = profile.Add<ChromaticAberration>(true);
        volume.sharedProfile = profile;
        volume.weight = 0f;
    }

    private void Update()
    {
        FindHead();
        bool want = WantsToInhale();
        if (want && !inhaling) StartInhale();
        else if (!want && inhaling) Exhale(false);

        if (inhaling)
        {
            puff = Mathf.Min(1.2f, puff + Time.deltaTime / fullPuffTime);
            if (puff >= 1.2f) Exhale(true);   // held too long: coughing fit
        }
        else if (!BlackoutSequence.Running) Level = Mathf.Max(0f, Level - Time.deltaTime / recoveryTime);

        glow = Mathf.MoveTowards(glow, inhaling ? 1f : 0.15f, Time.deltaTime * (inhaling ? 1.5f : 0.6f));
        for (int i = 0; i < coalBase.Length; i++)
            if (coals[i] != null) coals[i].material.SetColor("_EmissionColor", coalBase[i] * (0.4f + 3f * glow));
        if (coalLight != null) coalLight.intensity = 0.2f + 1.6f * glow;
        var em = wisps.emission;
        em.rateOverTime = inhaling ? 10f : 1.5f;
        bubbles.volume = Mathf.MoveTowards(bubbles.volume, inhaling ? 0.7f : 0f, Time.deltaTime * 3f);
        if (bubbles.volume <= 0f && bubbles.isPlaying) bubbles.Stop();

        UpdateEffects();
        FaceSign();
        if (toast != null)
        {
            toastTimer -= Time.deltaTime;
            if (head != null)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                if (fwd != Vector3.zero)
                {
                    toast.transform.position = head.position + fwd * 1.1f - Vector3.up * 0.25f;
                    toast.transform.rotation = Quaternion.LookRotation(fwd);
                }
            }
            if (toastTimer <= 0f) { Destroy(toast.gameObject); toast = null; }
        }
    }

    // The card turns (around the vertical only) so the player reads it the right way from the gate, the couch or the table;
    // it keeps leaning back a little, like a table card.
    private void FaceSign()
    {
        if (sign == null || head == null) return;
        Vector3 toSign = sign.position - head.position; toSign.y = 0f;
        if (toSign.sqrMagnitude < 0.0001f) return;
        Quaternion target = Quaternion.LookRotation(toSign) * Quaternion.Euler(20f, 0f, 0f);
        sign.rotation = Quaternion.Slerp(sign.rotation, target, Time.deltaTime * 6f);
    }

    private void FindHead()
    {
        var cam = head != null ? head.GetComponent<Camera>() : null;
        if (head == null || !head.gameObject.activeInHierarchy || (cam != null && !cam.enabled))
            head = Camera.main != null ? Camera.main.transform : null;
    }

    private bool WantsToInhale()
    {
        if (head == null || BlackoutSequence.Running) return false;
        if (hasGate && !VipGate.Access) return false;
        // VR: the head close to the mouthpiece
        if (mouthpiece != null && Vector3.Distance(head.position, mouthpiece.position) < mouthDistance) return true;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null || !kb.eKey.isPressed) return false;
#if UNITY_EDITOR
        if (DesktopTestController.Held != null) return false;   // E is for the glass in hand
#endif
        Vector3 d = head.position - (bowl != null ? bowl.position : transform.position); d.y = 0f;
        return d.magnitude < reach;
#else
        return false;
#endif
    }

    private void StartInhale()
    {
        inhaling = true;
        puff = 0f;
        bubbles.volume = 0f;
        if (!bubbles.isPlaying) bubbles.Play();
    }

    // Blow the smoke out of the mouth; the puff adds to the level.
    private void Exhale(bool cough)
    {
        inhaling = false;
        float amount = Mathf.Clamp01(puff);
        if (amount < 0.08f) return;   // just a tap of E
        if (head != null)
        {
            Vector3 mouth = head.position + head.forward * 0.12f - head.up * 0.07f;
            int n = Mathf.RoundToInt(12 + 70 * amount);
            for (int i = 0; i < n; i++)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = mouth + Random.insideUnitSphere * 0.02f,
                    velocity = (head.forward * Random.Range(0.35f, 0.9f) + Random.insideUnitSphere * 0.15f + Vector3.up * 0.05f) * (cough ? 1.6f : 1f),
                    startSize = Random.Range(0.05f, 0.1f),
                    startLifetime = Random.Range(3f, 5.5f),
                };
                exhale.Emit(p, 1);
            }
            voice.transform.position = mouth;
        }
        voice.PlayOneShot(cough ? coughClip : exhaleClip, cough ? 1f : 0.6f);

        Level += amount * levelPerPuff;
        if (Level >= 0.35f && warned < 1) { warned = 1; Toast("Your head feels light..."); }
        if (Level >= 0.65f && warned < 2) { warned = 2; Toast("Your head is spinning.\nMaybe take a break."); voice.PlayOneShot(coughClip, 0.9f); }
        if (Level >= 0.85f && warned < 3) { warned = 3; Toast("You feel sick and your heart races..."); }
        if (Level >= 1f) Faint();
        else if (cough) Toast("Too much at once!");
    }

    private void Faint()
    {
        warned = 0;
        Level = 0.3f;   // wakes up still a bit dizzy
        VipGate.Revoke();
        if (toast != null) { Destroy(toast.gameObject); toast = null; }
        BlackoutSequence.Play(HealthMessage);
    }

    private void UpdateEffects()
    {
        float k = Mathf.Clamp01(Level);
        volume.weight = k > 0.01f ? 1f : 0f;
        vignette.intensity.Override(0.1f + 0.35f * k);
        colorAdj.saturation.Override(-40f * k);
        colorAdj.colorFilter.Override(Color.Lerp(Color.white, new Color(0.85f, 1f, 0.85f), k));
        lens.intensity.Override(0.3f * k * Mathf.Sin(Time.time * 0.9f));
        chroma.intensity.Override(0.6f * k);
    }

    private void Toast(string text)
    {
        if (toast == null)
        {
            toast = new GameObject("Hookah_Message").AddComponent<TextMeshPro>();
            toast.fontSize = 0.45f;
            toast.alignment = TextAlignmentOptions.Center;
            toast.color = new Color(1f, 0.85f, 0.4f);
            toast.outlineWidth = 0.2f;
            toast.outlineColor = new Color32(0, 0, 0, 255);
            toast.rectTransform.sizeDelta = new Vector2(1.6f, 0.5f);
        }
        toast.text = text;
        toastTimer = 3.5f;
    }

    // ---------------------------------------------------------------- smoke and sounds (generated)

    private ParticleSystem MakeSmoke(string name, Transform at, float rate)
    {
        var go = new GameObject(name);
        go.transform.SetParent(at != null ? at : transform, false);
        if (at != null) go.transform.localPosition = Vector3.up * 0.03f;
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.duration = 1f;
        main.startLifetime = at != null ? new ParticleSystem.MinMaxCurve(1.5f, 2.5f) : new ParticleSystem.MinMaxCurve(3f, 5.5f);
        main.startSpeed = at != null ? new ParticleSystem.MinMaxCurve(0.05f, 0.15f) : 0f;
        main.startSize = at != null ? new ParticleSystem.MinMaxCurve(0.02f, 0.05f) : new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
        main.startColor = new Color(0.88f, 0.88f, 0.92f, 0.35f);
        main.gravityModifier = -0.015f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 800;
        var em = ps.emission;
        em.rateOverTime = rate;
        var shape = ps.shape;
        shape.enabled = at != null;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 12f;
        shape.radius = 0.02f;
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, at != null ? 4f : 7f));
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 0.05f;
        limit.dampen = 0.06f;
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.12f;
        noise.frequency = 0.6f;
        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        var r = go.GetComponent<ParticleSystemRenderer>();
        if (smokeMaterial != null) r.sharedMaterial = smokeMaterial;
        r.shadowCastingMode = ShadowCastingMode.Off;
        ps.Play();
        return ps;
    }

    private static AudioSource MakeSource(Transform at, bool loop)
    {
        var go = new GameObject("Hookah_Sound");
        go.transform.SetParent(at, false);
        var a = go.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.loop = loop;
        a.spatialBlend = 1f;
        a.minDistance = 0.5f;
        a.maxDistance = 8f;
        return a;
    }

    // water bubbling in the vase: short random "bloops"
    private static AudioClip MakeBubbles()
    {
        const int rate = 22050; int n = rate * 2;
        var d = new float[n];
        var rnd = new System.Random(7);
        for (int b = 0; b < 60; b++)
        {
            int start = rnd.Next(n);
            float f0 = 300f + (float)rnd.NextDouble() * 500f, amp = 0.15f + (float)rnd.NextDouble() * 0.25f;
            for (int i = 0; i < rate / 25; i++)
            {
                int k = (start + i) % n;
                float t = (float)i / rate;
                d[k] += Mathf.Sin(2f * Mathf.PI * f0 * (1f + t * 18f) * t) * amp * Mathf.Exp(-t * 90f);
            }
        }
        var c = AudioClip.Create("Hookah_Bubbles", n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }

    // breath out: soft filtered noise
    private static AudioClip MakeExhale()
    {
        const int rate = 22050; int n = (int)(rate * 1.4f);
        var d = new float[n];
        var rnd = new System.Random(8);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / n;
            lp += 0.12f * ((float)(rnd.NextDouble() * 2 - 1) - lp);
            d[i] = lp * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.3f)) * 1.4f;
        }
        var c = AudioClip.Create("Hookah_Exhale", n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }

    // three coughs: noisy bursts with a low tone
    private static AudioClip MakeCough()
    {
        const int rate = 22050; int n = (int)(rate * 1.3f);
        var d = new float[n];
        var rnd = new System.Random(9);
        foreach (float s in new[] { 0f, 0.38f, 0.8f })
        {
            int start = (int)(s * rate);
            float lp = 0f;
            for (int i = 0; i < rate / 4 && start + i < n; i++)
            {
                float t = (float)i / rate;
                lp += 0.3f * ((float)(rnd.NextDouble() * 2 - 1) - lp);
                d[start + i] += (lp * 1.2f + Mathf.Sin(2f * Mathf.PI * 140f * t) * 0.3f) * Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * 14f);
            }
        }
        var c = AudioClip.Create("Cough", n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }
}
