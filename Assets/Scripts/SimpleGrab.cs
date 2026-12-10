using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;
using UnityEngine.SceneManagement;

// Grabbing with the controllers that always works: put the controller on an object (chip, glass, VIP chip...)
// (or aim at it with the ray) and hold the TRIGGER (top button). Release to put it down: it is laid down gently,
// not thrown. Works on every object that has a Meta Grabbable, in addition to Meta's own grab.
// The games ask SimpleGrab.IsHeld(rigidbody) to know if a chip is in the player's hand.
public class SimpleGrab : MonoBehaviour
{
    private const float Reach = 0.09f;   // distance controller <-> object to catch it by touching it
    private const float RayLength = 3f;  // or point at it with the ray (yellow line) from up to 3 m

    private class Hand
    {
        public UnityEngine.XR.XRNode node;
        public bool was;
        public Rigidbody held;
        public bool heldWasKinematic;
        public Vector3 localPos;
        public Quaternion localRot;
        public LineRenderer line;
        public Rigidbody target;   // what the ray points at
        public AtmKey key;         // ATM key the ray points at
        public bool gripWas;
    }

    private static readonly HashSet<Rigidbody> heldBodies = new HashSet<Rigidbody>();
    public static bool IsHeld(Rigidbody rb) => rb != null && heldBodies.Contains(rb);

    // While a chip is held, the ray of that controller aims where it will be dropped
    // (the roulette boxes are too far to reach seated: aim at the box and release the trigger).
    private static readonly Dictionary<Rigidbody, Transform> aimOf = new Dictionary<Rigidbody, Transform>();
    public static bool TryGetAim(Rigidbody rb, out Ray ray)
    {
        ray = default;
        if (rb == null || !aimOf.TryGetValue(rb, out var a) || a == null) return false;
        ray = new Ray(a.position, a.forward);
        return true;
    }

    private readonly Hand left = new Hand { node = UnityEngine.XR.XRNode.LeftHand };
    private readonly Hand right = new Hand { node = UnityEngine.XR.XRNode.RightHand };
    private OVRCameraRig rig;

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
        heldBodies.Clear();
        aimOf.Clear();
        if (FindAnyObjectByType<OVRCameraRig>() == null) return;
        new GameObject("[SimpleGrab]").AddComponent<SimpleGrab>();
    }

    private void Update()
    {
        if (!VrComfort.HeadTracked()) return;
        if (rig == null) rig = FindAnyObjectByType<OVRCameraRig>();
        if (rig == null) return;
        Step(left, rig.leftControllerAnchor != null ? rig.leftControllerAnchor : rig.leftHandAnchor);
        Step(right, rig.rightControllerAnchor != null ? rig.rightControllerAnchor : rig.rightHandAnchor);
    }

    private void Step(Hand h, Transform anchor)
    {
        if (anchor == null) return;
        var dev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(h.node);
        bool grip = false, trig = false;
        if (dev.isValid)
        {
            dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out grip);
            dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out trig);
        }
        bool down = trig;   // grab = TRIGGER (top button) on both controllers

        if (h.held == null) Aim(h, anchor); else HeldAim(h, anchor);
        if (down && !h.was && h.held == null) TryCatch(h, anchor);

        // ATM: aim at a key with the ray and press the GRIP (inner button)
        if (grip && !h.gripWas && h.key != null) h.key.Press();
        h.gripWas = grip;
        if (h.held != null)
        {
            if (!down) Release(h);
            else
            {
                Vector3 p = anchor.TransformPoint(h.localPos);
                Quaternion r = anchor.rotation * h.localRot;
                h.held.position = p; h.held.rotation = r;
                h.held.transform.SetPositionAndRotation(p, r);
            }
        }
        h.was = down;
    }

    private void TryCatch(Hand h, Transform anchor)
    {
        Rigidbody best = null;
        float bestD = Reach;
        foreach (var c in Physics.OverlapSphere(anchor.position, Reach, ~0, QueryTriggerInteraction.Collide))
        {
            var rb = c.attachedRigidbody;
            if (rb == null || heldBodies.Contains(rb) || rb.GetComponentInParent<Grabbable>() == null && rb.GetComponentInChildren<Grabbable>() == null) continue;
            float d = Vector3.Distance(c.ClosestPoint(anchor.position), anchor.position);
            if (d < bestD) { bestD = d; best = rb; }
        }
        bool fromRay = false;
        if (best == null && h.target != null) { best = h.target; fromRay = true; }
        if (best == null) return;
        h.held = best;
        h.heldWasKinematic = best.isKinematic;
        best.isKinematic = true;
        if (fromRay)
        {
            // pulled into the hand, flat, 6 cm in front of the controller
            h.localPos = new Vector3(0f, 0f, 0.06f);
            h.localRot = Quaternion.Inverse(anchor.rotation) * Quaternion.Euler(0f, anchor.eulerAngles.y, 0f);
        }
        else
        {
            h.localPos = anchor.InverseTransformPoint(best.position);
            h.localRot = Quaternion.Inverse(anchor.rotation) * best.rotation;
        }
        heldBodies.Add(best);
        aimOf[best] = anchor;
    }

    // holding something: a light blue ray shows where it will land if you release over a table zone
    private void HeldAim(Hand h, Transform anchor)
    {
        if (h.line == null) h.line = MakeLine(h.node == UnityEngine.XR.XRNode.LeftHand ? "Grab_Ray_Left" : "Grab_Ray_Right");
        h.target = null;
        h.key = null;
        Vector3 o = anchor.position, d = anchor.forward;
        float end = RayLength;
        foreach (var hit in Physics.RaycastAll(o, d, RayLength, ~0, QueryTriggerInteraction.Ignore))
            if (hit.rigidbody != h.held && hit.distance < end) end = hit.distance;
        h.line.enabled = true;
        h.line.SetPosition(0, o);
        h.line.SetPosition(1, o + d * end);
        var c = new Color(0.3f, 0.85f, 1f, 1f);
        h.line.startColor = c; h.line.endColor = c;
        h.line.widthMultiplier = 0.004f;
    }

    // the ray: thin white line, yellow when it points at something that can be grabbed
    private void Aim(Hand h, Transform anchor)
    {
        if (h.line == null) h.line = MakeLine(h.node == UnityEngine.XR.XRNode.LeftHand ? "Grab_Ray_Left" : "Grab_Ray_Right");
        h.target = null;
        h.key = null;
        Vector3 o = anchor.position, d = anchor.forward;
        float end = 0.6f;
        RaycastHit best = default;
        float bestDist = float.MaxValue;
        float keyDist = float.MaxValue;
        foreach (var hit in Physics.SphereCastAll(o, 0.02f, d, RayLength, ~0, QueryTriggerInteraction.Collide))
        {
            var k = hit.collider.GetComponentInParent<AtmKey>();
            if (k != null && hit.distance < keyDist) { keyDist = hit.distance; h.key = k; }
            var rb = hit.rigidbody;
            if (rb == null || heldBodies.Contains(rb)) continue;
            if (rb.GetComponentInParent<Grabbable>() == null && rb.GetComponentInChildren<Grabbable>() == null) continue;
            if (hit.distance < bestDist) { bestDist = hit.distance; best = hit; }
        }
        if (bestDist < float.MaxValue) { h.target = best.rigidbody; end = Mathf.Max(bestDist, 0.05f); }
        if (h.key != null && keyDist < bestDist) { h.target = null; end = Mathf.Max(keyDist, 0.05f); }
        h.line.enabled = true;
        h.line.SetPosition(0, o);
        h.line.SetPosition(1, o + d * end);
        bool on = h.target != null || h.key != null;
        Color c = h.key != null && h.target == null ? new Color(0.3f, 1f, 0.4f, 1f)      // green: an ATM key (press GRIP)
                : on ? new Color(1f, 0.85f, 0.1f, 1f) : new Color(1f, 1f, 1f, 0.35f);    // yellow: grab with TRIGGER
        h.line.startColor = c; h.line.endColor = c;
        h.line.widthMultiplier = on ? 0.006f : 0.003f;
    }

    private static Material lineMat;
    private LineRenderer MakeLine(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        if (lineMat == null)
        {
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh != null) lineMat = new Material(sh) { color = Color.white };
        }
        if (lineMat != null) lr.sharedMaterial = lineMat;
        return lr;
    }

    private void Release(Hand h)
    {
        var rb = h.held;
        h.held = null;
        heldBodies.Remove(rb);
        if (rb != null) aimOf.Remove(rb);
        if (rb == null) return;
        // laid down, not thrown: upright and without speed
        rb.rotation = Quaternion.Euler(0f, rb.rotation.eulerAngles.y, 0f);
        rb.isKinematic = h.heldWasKinematic;
        if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
    }
}
