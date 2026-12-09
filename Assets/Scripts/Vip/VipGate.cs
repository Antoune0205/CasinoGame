using System.Collections;
using TMPro;
using UnityEngine;

// Entrance of the VIP lounge (set up by the menu "Casino/18").
//  - The lounge is closed by golden posts and red ropes (same as the casino entrance); a rope closes the gap
//    where the guard stands.
//  - Give the VIP chip to the guard (hold it out to him, or put it down right next to him): he takes it,
//    unhooks the rope and lets the player in for the rest of the session.
//  - Without access, a player who gets in anyway (teleport, walking around) is led back out by the guard.
// Works in VR and in the desktop test mode (the chip is held in front of the camera).
public class VipGate : MonoBehaviour
{
    public static bool Access { get; private set; }

    [Header("Guard")]
    public Transform guard;
    [Tooltip("Speech bubble above the guard.")]
    public TextMeshPro speech;
    [Tooltip("How close the VIP chip must come to the guard's chest (m).")]
    public float handOverDistance = 0.8f;

    [Header("Gate")]
    [Tooltip("Pivot of the rope across the entrance: it swings down along the post when the gate opens.")]
    public Transform gateRope;
    [Tooltip("Invisible wall across the entrance, removed when the gate opens.")]
    public Collider gateBlocker;
    [Tooltip("Lounge area (world space, X and Z used).")]
    public Vector3 areaMin, areaMax;
    [Tooltip("Where a player without access is put back (feet, facing the lounge).")]
    public Transform outsideSpot;

    private Transform head;
    private GameObject chip;
    private float searchTimer, sayTimer, refuseCooldown;
    private bool open;
    private AudioSource audioSrc;
    private AudioClip unhookClip;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() { Access = false; }

    // The hookah blackout: the guard carries the player out, the access is lost.
    public static void Revoke() { Access = false; }

    private void Start()
    {
        audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.spatialBlend = 1f;
        audioSrc.minDistance = 1f;
        audioSrc.maxDistance = 12f;
        unhookClip = MakeClick();
        SetOpen(Access, true);
        Say("VIP lounge.\nVIP chip, please.", 0f);
    }

    private void Update()
    {
        FindHead();
        if (Access != open) SetOpen(Access, false);   // revoked by the hookah blackout
        if (sayTimer > 0f && (sayTimer -= Time.deltaTime) <= 0f && speech != null) speech.text = open ? "" : "VIP lounge.\nVIP chip, please.";
        if (speech != null && guard != null)
        {
            speech.transform.position = guard.position + Vector3.up * 2.15f;
            if (head != null)
            {
                Vector3 d = speech.transform.position - head.position; d.y = 0f;
                if (d.sqrMagnitude > 1e-4f) speech.transform.rotation = Quaternion.LookRotation(d);
            }
        }
        if (!Access) { CheckChip(); KeepOut(); }
    }

    private void FindHead()
    {
        var cam = head != null ? head.GetComponent<Camera>() : null;
        if (head == null || !head.gameObject.activeInHierarchy || (cam != null && !cam.enabled))
            head = Camera.main != null ? Camera.main.transform : null;
    }

    // The VIP chip held out to the guard (or put down next to him) is taken.
    private void CheckChip()
    {
        if (guard == null) return;
        if (chip == null)
        {
            if ((searchTimer -= Time.deltaTime) > 0f) return;
            searchTimer = 0.4f;
            chip = GameObject.Find("Chip_VIP");
            if (chip == null) return;
        }
        Vector3 chest = guard.position + Vector3.up * 1.15f;
        Vector3 p = chip.transform.position;
        Vector3 flat = p - chest; flat.y = 0f;
        bool near = Vector3.Distance(p, chest) < handOverDistance
                    || (flat.magnitude < 0.6f && p.y > guard.position.y + 0.5f && p.y < guard.position.y + 1.9f);
        if (!near) return;

        Destroy(chip);
        chip = null;
        CasinoBank.UseVipChip();
        var display = GameObject.Find("VIP_Display");   // the stand, its label and light go away too
        if (display != null) display.SetActive(false);
        Access = true;
        Say("A VIP chip. Welcome to the lounge!\nEnjoy the hookah... with moderation.", 5f);
        SetOpen(true, false);
    }

    // No access: a player inside the lounge is led back out.
    private void KeepOut()
    {
        if (head == null || outsideSpot == null) return;
        refuseCooldown -= Time.deltaTime;
        Vector3 h = head.position;
        bool inside = h.x > areaMin.x && h.x < areaMax.x && h.z > areaMin.z && h.z < areaMax.z;
        if (!inside || refuseCooldown > 0f) return;
        refuseCooldown = 1.5f;
        Say("Hey! VIP members only.\nBring me a VIP chip from the ATM.", 4f);
        CasinoPlayer.Stand(outsideSpot);
    }

    private void SetOpen(bool on, bool instant)
    {
        open = on;
        if (gateBlocker != null) gateBlocker.enabled = !on;
        if (gateRope == null) return;
        StopAllCoroutines();
        Quaternion target = on ? Quaternion.Euler(0f, 0f, -80f) : Quaternion.identity;   // hangs down along its post
        if (instant) { gateRope.localRotation = target; return; }
        if (audioSrc != null && unhookClip != null) audioSrc.PlayOneShot(unhookClip, 0.8f);
        StartCoroutine(Swing(target));
    }

    private IEnumerator Swing(Quaternion target)
    {
        Quaternion from = gateRope.localRotation;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.8f)
        {
            float e = 1f - Mathf.Pow(1f - t, 3f);
            gateRope.localRotation = Quaternion.Slerp(from, target, e);
            yield return null;
        }
        gateRope.localRotation = target;
    }

    private void Say(string text, float duration)
    {
        if (speech == null) return;
        speech.text = text;
        sayTimer = duration;
    }

    // metal clasp being unhooked
    private static AudioClip MakeClick()
    {
        const int rate = 22050; int n = rate / 5;
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            d[i] = (Mathf.Sin(2f * Mathf.PI * 2400f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 3700f * t) * 0.3f) * Mathf.Exp(-t * 40f)
                   + (t > 0.06f ? Mathf.Sin(2f * Mathf.PI * 1900f * (t - 0.06f)) * 0.4f * Mathf.Exp(-(t - 0.06f) * 50f) : 0f);
        }
        var c = AudioClip.Create("Clasp", n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }
}
