using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;
using UnityEngine.SceneManagement;

// Grabbing with the controllers that always works: put the controller on an object (chip, glass, VIP chip...)
// and hold the GRIP (side button) or the TRIGGER (index button). Release to put it down: it is laid down gently,
// not thrown. Works on every object that has a Meta Grabbable, in addition to Meta's own grab.
// The games ask SimpleGrab.IsHeld(rigidbody) to know if a chip is in the player's hand.
public class SimpleGrab : MonoBehaviour
{
    private const float Reach = 0.09f;   // distance controller <-> object to catch it

    private class Hand
    {
        public UnityEngine.XR.XRNode node;
        public bool was;
        public Rigidbody held;
        public bool heldWasKinematic;
        public Vector3 localPos;
        public Quaternion localRot;
    }

    private static readonly HashSet<Rigidbody> heldBodies = new HashSet<Rigidbody>();
    public static bool IsHeld(Rigidbody rb) => rb != null && heldBodies.Contains(rb);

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
        bool down = grip || trig;

        if (down && !h.was && h.held == null) TryCatch(h, anchor);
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
        if (best == null) return;
        h.held = best;
        h.heldWasKinematic = best.isKinematic;
        best.isKinematic = true;
        h.localPos = anchor.InverseTransformPoint(best.position);
        h.localRot = Quaternion.Inverse(anchor.rotation) * best.rotation;
        heldBodies.Add(best);
    }

    private void Release(Hand h)
    {
        var rb = h.held;
        h.held = null;
        heldBodies.Remove(rb);
        if (rb == null) return;
        // laid down, not thrown: upright and without speed
        rb.rotation = Quaternion.Euler(0f, rb.rotation.eulerAngles.y, 0f);
        rb.isKinematic = h.heldWasKinematic;
        if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
    }
}
